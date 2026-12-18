using SanfBox.Application.Ports;
using SanfBox.Domain.Catalogue;
using SanfBox.Domain.Posts;

namespace SanfBox.Application.Building;

/// <summary>What a vision run produced: the rows, the pictures they show, and what it cost in requests.</summary>
public sealed record VisionPack(
    IReadOnlyList<ProductEntry> Entries,
    IReadOnlyDictionary<string, byte[]> Pictures,
    int Requests,
    int PictureFailures,
    int ModelFailures)
{
    /// <summary>The model that read these posts, so the pack can say which one produced it.</summary>
    public string Reader { get; init; } = "vision";

    /// <summary>The first thing the model refused with, when it refused: a key that does not work says so.</summary>
    public string? ReaderFailure { get; init; }

    /// <summary>
    /// Pictures the request cap left out. A request costs money, so a group is one request with a bounded number of
    /// pictures; the ones past that bound are counted here rather than dropped in silence, and the pack says so.
    /// </summary>
    public int PicturesNotRead { get; init; }
}

/// <summary>
/// Builds the rows from a vision model instead of from the caption alone. Posts are grouped first, so a
/// run of picture-only posts belongs to the post that describes it, and one request carries a whole
/// group: the quota is spent per group, not per picture. A product the model is not sure of is marked
/// for review rather than trusted, and a group the model could not read becomes one row for a person.
/// </summary>
public sealed class VisionPackBuilder
{
    private readonly IProductVisionReader _vision;
    private readonly IImageFetcher _fetcher;
    private readonly VisionOptions _options;
    private readonly SanfBox.Application.Catalogue.IProductPictures? _kept;
    private readonly TimeProvider _clock;

    public VisionPackBuilder(
        IProductVisionReader vision,
        IImageFetcher fetcher,
        VisionOptions options,
        SanfBox.Application.Catalogue.IProductPictures? kept = null,
        TimeProvider? clock = null)
    {
        _vision = vision;
        _fetcher = fetcher;
        _options = options;
        _kept = kept;
        _clock = clock ?? TimeProvider.System;
    }

    public async Task<VisionPack> BuildAsync(
        IReadOnlyList<ChannelPost> posts,
        string currency,
        CancellationToken cancellationToken,
        string? accountId = null)
    {
        ArgumentNullException.ThrowIfNull(posts);

        // The model path downloads the same pictures the local path does, so it asks what the account keeps before it asks the
        // provider: an unchanged picture costs nothing here either.
        var fetch = new PictureFetch(_fetcher, _kept, accountId);

        var ordered = posts.OrderBy(post => post.PublishedAt).ThenBy(post => post.Id).ToList();
        // The run's read time, taken once: every row this build sees was seen now, and a clock call per row would print two
        // different days at a midnight boundary for one read.
        var readAt = _clock.GetUtcNow();

        var groups = PostRunGrouper.Group(ordered);
        var entries = new List<ProductEntry>(groups.Count);
        var pictures = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        var requests = 0;
        string? firstFailure = null;
        var pictureFailures = 0;
        var modelFailures = 0;
        var skipped = 0;
        var position = 0;

        foreach (var group in groups)
        {
            var photos = group.Photos.Take(_options.MaxPicturesPerRequest).ToList();
            var images = new List<VisionImage>(photos.Count);

            foreach (var photo in photos)
            {
                // A picture posted in two places is one picture: the bytes are fetched once and reused, so a supplier
                // who reposts the same photo does not pay for the same download twice.
                var bytes = pictures.TryGetValue(photo.Url, out var already)
                    ? already
                    : await fetch.GetAsync(photo.Url, cancellationToken).ConfigureAwait(false);
                if (bytes is null)
                {
                    pictureFailures++;
                    continue;
                }

                pictures[photo.Url] = bytes;
                images.Add(VisionImage.Jpeg(bytes));
            }

            if (images.Count == 0)
            {
                continue;
            }

            requests++;
            var reading = await _vision.ReadAsync(images, group.Text, cancellationToken).ConfigureAwait(false);

            if (reading.Failure is not null || reading.Products.Count == 0)
            {
                if (reading.Failure is not null)
                {
                    modelFailures++;
                    firstFailure ??= reading.Model + ": " + reading.Failure;
                }

                // The model found no product, and the caption is a greeting or a bare offer: there is
                // nothing here for a reviewer to name, so the group gets no row.
                if (SanfBox.Domain.Extraction.PostKindClassifier.Classify(group.Text) != SanfBox.Domain.Extraction.PostKind.Product)
                {
                    skipped++;
                    continue;
                }

                position++;
                entries.Add(Row(group, position, null, currency, DataStatus.NeedsReview, _options.ReviewFloor));
                continue;
            }

            foreach (var product in reading.Products)
            {
                position++;
                var status = product.Confidence >= _options.ReviewFloor && product.Name is { Length: > 0 }
                    ? DataStatus.Text
                    : DataStatus.NeedsReview;

                entries.Add(Row(group, position, product, currency, status, _options.ReviewFloor));
            }
        }

        // A row the vision path built carries the read time of this run, the same way the store and channel paths stamp theirs.
        for (var index = 0; index < entries.Count; index++)
        {
            entries[index] = entries[index] with { ObservedAt = readAt };
        }

        return new VisionPack(entries, pictures, requests, pictureFailures, modelFailures)
        {
            Reader = _vision.Name,
            ReaderFailure = firstFailure,

            PicturesNotRead = PictureCoverage.NotRead(posts, pictures.Keys),
        };
    }

    private static ProductEntry Row(
        PostGroup group,
        int position,
        VisionProduct? product,
        string currency,
        DataStatus status,
        double reviewFloor)
    {
        var anchor = group.Anchor;
        var image = product?.ImageIndexes.Count > 0 && product.ImageIndexes[0] - 1 < group.Photos.Count
            ? group.Photos[product.ImageIndexes[0] - 1].Url
            : group.Photos.FirstOrDefault()?.Url;

        // Each field stands or falls on its own confidence: a model that reads a name plainly and guesses at a price
        // says so per field, and a single number for the entry cannot carry that. A field below the floor is left out
        // and the row goes to a person, rather than being trusted with the rest or thrown away with it.
        var nameDropped = product?.Name is not null && product.ConfidenceOf(SanfBox.Application.Ports.VisionField.Name) < reviewFloor;
        var skuDropped = product?.Sku is not null && product.ConfidenceOf(SanfBox.Application.Ports.VisionField.Sku) < reviewFloor;
        var quantityDropped = product?.Quantity is not null && product.ConfidenceOf(SanfBox.Application.Ports.VisionField.Quantity) < reviewFloor;
        var picturePrice = product?.Price is { } rawPrice
            && product.ConfidenceOf(SanfBox.Application.Ports.VisionField.Price) >= reviewFloor
                ? rawPrice
                : (decimal?)null;
        var priceDropped = product?.Price is not null && picturePrice is null;

        var name = nameDropped ? null : product?.Name;
        var sku = skuDropped ? null : product?.Sku;
        var quantity = quantityDropped ? null : product?.Quantity;

        // A price printed on the picture is evidence, not a guess: the caption wins, a model that says it is unsure
        // is not believed, and digits that are the product's own code are the code. When the price was refused the
        // row goes to a person rather than carrying no price as if there were none to find.
        var caption = SanfBox.Domain.Extraction.PostTextParser.Parse(group.Text);
        var price = SanfBox.Domain.Extraction.PicturePrice.Decide(
            picturePrice,
            product?.ConfidenceOf(SanfBox.Application.Ports.VisionField.Price) ?? 0d,
            reviewFloor,
            caption.UnitPrice?.Amount.Amount,
            sku);

        if (price.NeedsReview || nameDropped || skuDropped || quantityDropped || priceDropped)
        {
            status = DataStatus.NeedsReview;
        }

        Money? unitPrice = price.Verdict switch
        {
            SanfBox.Domain.Extraction.PicturePriceVerdict.CaptionHasOne => caption.UnitPrice!.Amount,
            SanfBox.Domain.Extraction.PicturePriceVerdict.Use => new Money(price.Amount!.Value, currency),
            _ => null,
        };

        return new ProductEntry
        {
            Position = position,
            Post = anchor,
            Name = name,
            NameSource = name is null ? FieldSource.None : FieldSource.Image,
            Sku = sku,
            Quantity = quantity,
            Variants = product?.Variants ?? [],
            UnitPrice = unitPrice,
            ImageUrl = image,
            Status = status,
            RepostCount = Math.Max(1, group.PicturePosts.Count + (group.HasDetails ? 1 : 0)),
            SourcePostIds = [.. group.PicturePosts.Select(post => post.Id).Concat(group.Details is { } details ? [details.Id] : Array.Empty<long>())],
        };
    }
}
