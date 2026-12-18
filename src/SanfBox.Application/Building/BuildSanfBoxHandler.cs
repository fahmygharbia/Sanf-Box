using System.Globalization;
using SanfBox.Application.Ports;
using SanfBox.Domain.Catalogue;
using SanfBox.Domain.Channels;
using SanfBox.Domain.Deduplication;
using SanfBox.Domain.Extraction;
using SanfBox.Domain.Posts;

namespace SanfBox.Application.Building;

/// <summary>Turns a channel name into a pack. The whole flow, in the order it happens.</summary>
public sealed class BuildSanfBoxHandler
{
    private readonly IChannelSource _source;
    private readonly IImageFetcher _fetcher;
    private readonly IProductImageReader _reader;
    private readonly TimeProvider _clock;
    private readonly VisionPackBuilder? _vision;
    private readonly SanfBox.Application.Catalogue.IProductPictures? _kept;

    public BuildSanfBoxHandler(
        IChannelSource source,
        IImageFetcher fetcher,
        IProductImageReader reader,
        TimeProvider clock,
        VisionPackBuilder? vision = null,
        SanfBox.Application.Catalogue.IProductPictures? kept = null)
    {
        _source = source;
        _fetcher = fetcher;
        _reader = reader;
        _clock = clock;
        _vision = vision;
        _kept = kept;
    }

    public async Task<BuildPackResult> HandleAsync(
        BuildPackRequest request,
        IProgress<PackProgress>? progress,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        // What the account already keeps comes first: a picture whose address has not changed costs nothing to fetch.
        var fetch = new PictureFetch(_fetcher, _kept, request.AccountId);

        progress?.Report(new PackProgress(PackStage.Resolving, 0, 1, "Reading the channel"));

        var lookup = await _source.ResolveAsync(request.Channel, cancellationToken).ConfigureAwait(false);
        if (lookup.Status != ChannelLookupStatus.Found || lookup.Identity is null)
        {
            throw new PackBuildException(lookup.Status, lookup.Detail);
        }

        var posts = new List<ChannelPost>();
        progress?.Report(new PackProgress(PackStage.ReadingPosts, 0, 0, "Reading posts"));

        var readState = new SanfBox.Domain.Sources.ChannelReadState();

        try
        {
            await foreach (var post in _source.ReadPostsAsync(request.Channel, request.Window, readState, cancellationToken).ConfigureAwait(false))
            {
                posts.Add(post);
                if (posts.Count % 50 == 0)
                {
                    progress?.Report(new PackProgress(PackStage.ReadingPosts, posts.Count, 0, "Reading posts"));
                }
            }
        }
        catch (ChannelSourceException) when (posts.Count > 0
            && readState.Notice is { Completeness: SanfBox.Domain.Sources.SourceCompleteness.Partial })
        {
            // Pages already read are kept: the pack is built from them and prints that the read was partial, naming the
            // page that failed. A read that got nothing at all is a refusal, and it is rethrown below.
        }

        if (posts.Count == 0)
        {
            // The channel exists and answered, and there is nothing in the window that was asked for.
            // An empty pack with no sentence looked like the tool had broken; say what happened and
            // what the person can change.
            throw new PackBuildException(
                ChannelLookupStatus.Found,
                "القناة موجودة، بس مفيش بوستات في المدة اللي طلبتها. كبّر عدد الأيام وجرب تاني.");
        }

        // The mode is what the run can actually do, not what was asked for: a vision request with no
        // model wired falls back to OCR, and the pack says OCR.
        var mode = request.Mode == PackMode.Vision && _vision is not null ? PackMode.Vision : PackMode.Ocr;

        // Set when the models read nothing at all, so the local reader takes over below: a pack with no rows is
        // not a pack, and the person waiting for one does not care whose key ran out.
        string? visionFailure = null;
        var visionReader = string.Empty;

        if (mode == PackMode.Vision && _vision is not null)
        {
            progress?.Report(new PackProgress(PackStage.ReadingPictures, 0, posts.Count, "Reading the posts as groups"));
            var vision = await _vision.BuildAsync(posts, "EGP", cancellationToken, request.AccountId).ConfigureAwait(false);
            var visionStats = new PackStats
            {
                PostsRead = posts.Count,
                PostsWithText = posts.Count(post => post.HasText),
                PostsWithoutText = posts.Count(post => !post.HasText),
                Products = vision.Entries.Count,
                DuplicatesCollapsed = 0,
                PicturesRead = vision.Pictures.Count,
                PictureReadFailures = vision.PictureFailures,
                ProductsWithoutPrice = vision.Entries.Count(entry => entry.UnitPrice is null),
                ProductsWithoutUnitsPerCarton = vision.Entries.Count(entry => entry.UnitsPerCarton is null),
            };

            var visionDocument = new SanfBoxDocument(
                lookup.Identity,
                vision.Entries,
                visionStats,
                request.Window,
                _clock.GetUtcNow(),
                "EGP")
            {
                Coverage = readState.Notice,
                Mode = PackMode.Vision,
                PicturesNotRead = vision.PicturesNotRead,
            };

            if (vision.Entries.Count > 0 || vision.ReaderFailure is null)
            {
                progress?.Report(new PackProgress(PackStage.Assembling, vision.Entries.Count, vision.Entries.Count, "Assembling the pack"));
                return new BuildPackResult(visionDocument, vision.Pictures)
                {
                    Posts = posts,
                    Mode = PackMode.Vision,
                    Reader = vision.Reader,
                    ReaderNote = vision.ReaderFailure is null ? null : "vision-some-posts-failed",
                    ReaderDiagnostics = vision.ReaderFailure,
                };
            }

            // Nothing came back from either model. The post text is still there and the local reader reads it,
            // so the build continues below as an OCR run instead of handing over an empty file.
            visionFailure = vision.ReaderFailure;
            visionReader = vision.Reader;
        }

        var candidates = new List<ProductCandidate>(posts.Count);
        var pictures = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        var pictureAttempts = 0;
        var pictureFailures = 0;


        var skipped = 0;

        foreach (var post in posts)
        {
            // A greeting or a bare offer is not a product: it has no name, no code and nothing to show,
            // so it gets no row at all instead of a row with three dashes and a picture nobody asked for.
            if (PostKindClassifier.Classify(post.Text) != PostKind.Product)
            {
                skipped++;
                continue;
            }

            var parsed = PostTextParser.Parse(post.Text);
            var candidate = new ProductCandidate
            {
                Post = post,
                Name = parsed.Name,
                NameSource = parsed.Name is null ? FieldSource.None : FieldSource.Text,
                Sku = parsed.Sku,
                SkuSource = parsed.Sku is null ? FieldSource.None : FieldSource.Text,
                Quantity = parsed.Quantity,
                UnitPrice = parsed.UnitPrice?.Amount,
                CartonPrice = parsed.CartonPrice?.Amount,
                UnitsPerCarton = parsed.UnitsPerCarton,
                UnitsPerCartonSource = parsed.UnitsPerCarton is null ? FieldSource.None : FieldSource.Text,
                ImageUrl = post.Photos.Count > 0 ? post.Photos[0].Url : null,
                ImageUrls = [.. post.Photos.Select(photo => photo.Url)],
                TextNameRejection = parsed.NameRejection,
                TextNameRejectedSample = parsed.RejectedNameSample,
            };

            if (request.ReadPictures && candidate.ImageUrl is { } imageUrl)
            {
                pictureAttempts++;
                var bytes = await fetch.GetAsync(imageUrl, cancellationToken).ConfigureAwait(false);
                if (bytes is null)
                {
                    pictureFailures++;
                }
                else
                {
                    pictures[imageUrl] = bytes;
                    var reading = await _reader.ReadAsync(bytes, post.Text, parsed.UnitsPerCarton, cancellationToken).ConfigureAwait(false);
                    candidate = Apply(candidate, reading);
                }

                if (pictureAttempts % 25 == 0)
                {
                    progress?.Report(new PackProgress(PackStage.ReadingPictures, pictureAttempts, posts.Count, "Reading pictures"));
                }
            }

            candidates.Add(candidate);
        }

        progress?.Report(new PackProgress(PackStage.CollapsingDuplicates, 0, candidates.Count, "Collapsing duplicates"));

        // A source with no handle has no identity to attribute a picture to, and an empty one would become a shared key
        // that merges every supplier into one. The rest of this handler refuses a source it cannot name, and so does this.
        var supplierKey = lookup.Identity.Handle.Value;
        if (string.IsNullOrWhiteSpace(supplierKey))
        {
            throw new PackBuildException(lookup.Status, "المصدر ده مفيهوش هوية، فمش ممكن ننسب له منتجات. جرّب تبعت اللينك تاني.");
        }

        var entries = Collapse(candidates, request.ReadPictures, supplierKey, _clock.GetUtcNow());
        var stats = new PackStats
        {
            PostsRead = posts.Count,
            PostsWithText = posts.Count(post => post.HasText),
            PostsWithoutText = posts.Count(post => !post.HasText),
            Products = entries.Count,
            DuplicatesCollapsed = candidates.Count - entries.Count,
            LargestDuplicateGroup = entries.Count == 0 ? 0 : entries.Max(entry => entry.RepostCount),
            PicturesRead = pictureAttempts - pictureFailures,
            PictureReadFailures = pictureFailures,
            ProductsWithoutPrice = entries.Count(entry => entry.UnitPrice is null && entry.CartonPrice is null),
            ProductsWithoutUnitsPerCarton = entries.Count(entry => entry.UnitsPerCarton is null),
            PostsSkipped = skipped,
        };

        var document = new SanfBoxDocument(
            lookup.Identity,
            entries,
            stats,
            request.Window,
            _clock.GetUtcNow(),
            "EGP")
        {
            Coverage = readState.Notice,
            Mode = PackMode.Ocr,

            // The same count the model path uses, from the same function: what the posts offered that this path did not
            // fetch and hand on. A pack built without reading pictures at all says nothing, since that is a different
            // answer ("no pictures were read") and its own statistic already carries it.
            PicturesNotRead = request.ReadPictures ? PictureCoverage.NotRead(posts, pictures.Keys) : 0,
        };

        progress?.Report(new PackProgress(PackStage.Assembling, entries.Count, entries.Count, "Assembling the pack"));
        return new BuildPackResult(document, pictures)
        {
            Posts = posts,
            Mode = PackMode.Ocr,
            Reader = "local",

            // One short sentence, or nothing. The provider's own words are in ReaderDiagnostics and go to the
            // log: a merchant cannot act on a status code and should not have to read one.
            ReaderNote = visionFailure is null ? null : "vision-failed",
            ReaderDiagnostics = visionFailure is null ? null : visionReader + ": " + visionFailure,
        };
    }

    private static ProductCandidate Apply(ProductCandidate candidate, ProductImageReading reading)
    {
        var name = candidate.Name;
        var nameSource = candidate.NameSource;
        if (name is null && reading.Name is { Length: > 0 } read)
        {
            name = read;
            nameSource = FieldSource.Image;
        }

        var sku = candidate.Sku ?? reading.Sku;

        var units = candidate.UnitsPerCarton;
        var unitsSource = candidate.UnitsPerCartonSource;
        if (units is null && reading.Verdict == CornerNumberVerdict.UnitsPerCarton && reading.UnitsPerCarton is { } readUnits)
        {
            units = readUnits;
            unitsSource = FieldSource.Image;
        }

        return candidate with
        {
            Name = name,
            NameSource = nameSource,
            Sku = sku,
            UnitsPerCarton = units,
            UnitsPerCartonSource = unitsSource,
            PictureNameRejected = reading.NameRejected && name is null,
            ImageContentHash = reading.ContentHash,
            PerceptualHash = reading.PerceptualHash,
            ImageText = reading.Text,
        };
    }

    private static IReadOnlyList<ProductEntry> Collapse(
        IReadOnlyList<ProductCandidate> candidates,
        bool picturesRead,
        string supplier,
        DateTimeOffset readAt)
    {
        var byPost = candidates.ToDictionary(candidate => candidate.PostId);
        var images = candidates
            .Where(candidate => candidate.ImageContentHash is not null || candidate.PerceptualHash is not null)
            .Select(candidate => new ImageIdentity(
                candidate.PostId,
                candidate.ImageContentHash,
                candidate.PerceptualHash is { } hash ? new PerceptualHash(hash) : null)
            {
                Supplier = supplier,
            })
            .ToList();

        var groups = picturesRead && images.Count > 0
            ? DuplicateClusterer.Cluster(images)
            : candidates.Select(candidate => (IReadOnlyList<long>)new[] { candidate.PostId }).ToList();

        var clustered = groups.Select(group => group.Select(id => byPost[id]).ToList()).ToList();

        var singles = candidates
            .Where(candidate => groups.All(group => !group.Contains(candidate.PostId)))
            .Select(candidate => (IReadOnlyList<ProductCandidate>)new[] { candidate });

        var all = clustered.Concat(singles)
            .OrderByDescending(group => group.Max(member => member.PostId))
            .ToList();

        var entries = new List<ProductEntry>(all.Count);

        // Every row this run produced was seen when this build read the source: a row's date is when Sanf Box saw it, which is
        // neither the post's own publication date nor the day the file was written.
        for (var index = 0; index < all.Count; index++)
        {
            entries.Add(ProductMerger.Merge(all[index], index + 1) with { ObservedAt = readAt });
        }

        return entries;
    }
}
