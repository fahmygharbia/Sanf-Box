using System.Globalization;
using SanfBox.Application.Catalogue;
using SanfBox.Application.Ports;
using SanfBox.Application.Sources;
using SanfBox.Domain.Catalogue;
using SanfBox.Domain.Channels;
using SanfBox.Domain.Posts;
using SanfBox.Domain.Sources;

namespace SanfBox.Application.Building;

/// <summary>What to read from a shop: its address, and whether the pictures come along.</summary>
public sealed record StorePackRequest(StoreAddress Address, bool ReadPictures);

/// <summary>
/// Turns a shop's link into the same pack a channel produces. The products arrive already structured,
/// so nothing here parses text or reads pictures: it maps, counts and hands the pack on.
/// </summary>
public sealed class BuildStorePackHandler
{
    private readonly StoreSourceOrchestrator _orchestrator;
    private readonly IImageFetcher _fetcher;
    private readonly IPicturePreparer _pictures;
    private readonly TimeProvider _clock;
    private readonly IOfferFieldFreshness? _freshness;

    public BuildStorePackHandler(
        StoreSourceOrchestrator orchestrator,
        IImageFetcher fetcher,
        IPicturePreparer pictures,
        TimeProvider clock,
        IOfferFieldFreshness? freshness = null)
    {
        _orchestrator = orchestrator;
        _fetcher = fetcher;
        _pictures = pictures;
        _clock = clock;
        _freshness = freshness;
    }

    public async Task<BuildPackResult> HandleAsync(
        StorePackRequest request,
        IProgress<PackProgress>? progress,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        progress?.Report(new PackProgress(PackStage.Resolving, 0, 1, "Reading the shop"));

        var catalogue = await _orchestrator.ReadAsync(request.Address, cancellationToken).ConfigureAwait(false);

        progress?.Report(new PackProgress(
            PackStage.ReadingPosts,
            catalogue.Products.Count,
            catalogue.Products.Count,
            "Read " + catalogue.PagesRead.ToString(CultureInfo.InvariantCulture) + " pages"));

        // Every field this read actually established is recorded with the moment it was observed, and every field it did not
        // is recorded as checked with no observation - so the next screen can say which fields are fresh, which are old and
        // which were never read, instead of one date standing for all of them.
        if (_freshness is not null)
        {
            var checkedAt = _clock.GetUtcNow();

            foreach (var product in catalogue.Products)
            {
                var offerId = product.ExternalId;

                await _freshness.RecordAsync(
                    new OfferFieldFreshness(offerId, "price", checkedAt, product.Price is null ? null : checkedAt, FreshnessState.Unknown),
                    cancellationToken).ConfigureAwait(false);

                await _freshness.RecordAsync(
                    new OfferFieldFreshness(offerId, "availability", checkedAt, product.Availability is null ? null : checkedAt, FreshnessState.Unknown),
                    cancellationToken).ConfigureAwait(false);
            }
        }

        var handle = ChannelHandle.ForWebsite(catalogue.Address.Host);
        var identity = new SupplierIdentity(
            handle,
            catalogue.Title,
            catalogue.AgentDirectedNote ?? string.Empty,
            [new SupplierContact(ContactKind.Website, catalogue.Address.Host)],
            null,
            null)
        {
            Website = catalogue.Address.Origin,
            Platform = catalogue.Platform,
            AgentDirectedNote = catalogue.AgentDirectedNote,
        };

        var pictures = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        var pictureAttempts = 0;
        var pictureFailures = 0;

        // A shop can publish hundreds of pictures, so they come down a few at a time instead of one
        // after another. The pack itself is still built in the shop's own order.
        if (request.ReadPictures)
        {
            var urls = catalogue.Products
                .Select(product => product.ImageUrl)
                .Where(url => url is not null)
                .Select(url => url!)
                .Distinct(StringComparer.Ordinal)
                .ToList();

            pictureAttempts = urls.Count;
            using var gate = new SemaphoreSlim(8);
            var downloads = new System.Collections.Concurrent.ConcurrentDictionary<string, byte[]>(StringComparer.Ordinal);
            var failures = 0;

            await Task.WhenAll(urls.Select(async url =>
            {
                await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
                try
                {
                    var bytes = await _fetcher.FetchAsync(url, cancellationToken).ConfigureAwait(false);
                    if (bytes is null)
                    {
                        Interlocked.Increment(ref failures);
                    }
                    else
                    {
                        downloads[url] = _pictures.Prepare(bytes);
                    }
                }
                finally
                {
                    gate.Release();
                }
            })).ConfigureAwait(false);

            pictureFailures = failures;
            foreach (var (url, bytes) in downloads)
            {
                pictures[url] = bytes;
            }
        }

        var entries = new List<ProductEntry>(catalogue.Products.Count);
        var position = 0;

        foreach (var product in catalogue.Products)
        {
            position++;
            var post = new ChannelPost(
                handle,
                position,
                product.UpdatedAt ?? _clock.GetUtcNow(),
                product.Name,
                product.ImageUrl is { } image ? [new PostMedia(MediaKind.Photo, image, 0)] : []);

            entries.Add(new ProductEntry
            {
                Position = position,
                Post = post,
                Name = product.Name,
                NameSource = product.Name is null ? FieldSource.None : FieldSource.Text,
                Sku = product.Sku,
                Quantity = product.Quantity,
                UnitPrice = product.Price,
                ImageUrl = product.ImageUrl,
                Status = product.Name is null ? DataStatus.NeedsReview : DataStatus.Text,
                Category = product.Category,
                AvailabilityText = product.Availability ?? "—",
                SourceLabel = catalogue.Platform.InArabic(),
                PermalinkOverride = product.Url,
                RepostCount = 1,
                SourcePostIds = [position],
            });
        }

        var stats = new PackStats
        {
            PostsRead = catalogue.Products.Count,
            PostsWithText = catalogue.Products.Count(product => product.Name is not null),
            PostsWithoutText = catalogue.Products.Count(product => product.Name is null),
            Products = entries.Count,
            PicturesRead = pictureAttempts - pictureFailures,
            PictureReadFailures = pictureFailures,
            ProductsWithoutPrice = entries.Count(entry => entry.UnitPrice is null),
            ProductsWithoutUnitsPerCarton = entries.Count,
        };

        var document = new SanfBoxDocument(
            identity,
            entries,
            stats,
            ChannelPostWindow.LastYear(_clock.GetUtcNow()),
            _clock.GetUtcNow(),
            entries.Select(entry => entry.UnitPrice?.Currency).FirstOrDefault(code => !string.IsNullOrEmpty(code)) ?? string.Empty)
        {
            // A shop read that stopped at a ceiling or lost a page says so on the pack, the same way a channel read does.
            Coverage = catalogue.Notice,
        };

        progress?.Report(new PackProgress(PackStage.Assembling, entries.Count, entries.Count, "Assembling the pack"));
        return new BuildPackResult(document, pictures);
    }
}
