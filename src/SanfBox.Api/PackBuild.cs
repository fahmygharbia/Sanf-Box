using System.Security.Claims;

using SanfBox.Application.Accounts;
using SanfBox.Application.Building;
using SanfBox.Application.Ports;
using SanfBox.Application.Suppliers;
using SanfBox.Domain.Channels;
using SanfBox.Domain.Posts;
using SanfBox.Domain.Sources;

namespace SanfBox.Api;

/// <summary>What one build produced, or the reason it produced nothing and the status to answer with.</summary>
internal sealed record PackBuildOutcome(object? Summary, string? Error, int Status, string? Reason = null);

/// <summary>
/// The body of a refusal. It is built here, once, so the shape the screen depends on cannot drift: the
/// private-channel panel only appears when the body carries the reason, and a body without it silently
/// falls back to a bare line of text.
/// </summary>
internal static class PackBuildResponse
{
    public static object Refusal(PackBuildOutcome outcome)
    {
        ArgumentNullException.ThrowIfNull(outcome);
        return new { error = outcome.Error, reason = outcome.Reason };
    }
}

/// <summary>
/// The one place a pack is built, whichever door it came through: the build screen with a channel or a
/// shop's link, or a supplier's download action. The counter, the cache and the no-charge rule live here
/// once, so the two doors cannot drift apart.
/// </summary>
internal static class PackBuild
{
    public static async Task<PackBuildOutcome> RunAsync(
        string? channel,
        string? storeAddress,
        int days,
        int maxPosts,
        bool readPictures,
        bool force,
        string? buildId,
        BuildSanfBoxHandler channelHandler,
        BuildStorePackHandler storeHandler,
        PackStore store,
        IServiceProvider services,
        HttpContext http,
        IAccountStore? accounts,
        CancellationToken cancellationToken)
    {
        // The account is read first, because the rule about when a try is spent is the same for both
        // kinds of input and has to be decided before either of them runs.
        var accountId = http.User.FindFirstValue(ClaimTypes.NameIdentifier);
        var account = accounts is null || accountId is null
            ? null
            : await accounts.FindByIdAsync(accountId, cancellationToken).ConfigureAwait(false);

        // The counting rule is the admin's, not a constant: read once per run, used at every door.
        var appSettings = services.GetService<SanfBox.Application.Settings.IAppSettingsStore>() is { } settingsStore
            ? await settingsStore.ReadAsync(cancellationToken).ConfigureAwait(false)
            : SanfBox.Application.Settings.AppSettings.Default;

        if (account is not null && !account.CanBuild)
        {
            return new PackBuildOutcome(
                null,
                "خلاص استهلكت كل المحاولات المسموح بيها (" + account.Allowance.ToString(System.Globalization.CultureInfo.InvariantCulture) + "). اطلب من الأدمن يزودها.",
                StatusCodes.Status403Forbidden);
        }

        // One path for both kinds of input: a shop's link goes to the store handler, which routes it to
        // the right platform adapter; anything else is read as a Telegram channel.
        if (!string.IsNullOrWhiteSpace(storeAddress))
        {
            if (!StoreAddress.TryCreate(storeAddress, out var address, out var storeReason))
            {
                return new PackBuildOutcome(null, storeReason, StatusCodes.Status400BadRequest);
            }

            try
            {
                var fromStore = await storeHandler
                    .HandleAsync(new StorePackRequest(address, ReadPictures: readPictures), null, cancellationToken)
                    .ConfigureAwait(false);
                if (account is not null && TrialCounter.ShouldCharge(fromStore.Document.Products.Count, appSettings.CountEmptySearches))
                {
                    await accounts!.CountBuildAsync(account.Id, cancellationToken).ConfigureAwait(false);
                }

                var storeId = store.Save(fromStore);
                return new PackBuildOutcome(store.Summary(storeId, fromStore), null, StatusCodes.Status200OK);
            }
            catch (StoreSourceException error)
            {
                return new PackBuildOutcome(null, error.Message, StatusCodes.Status400BadRequest);
            }
        }

        if (!ChannelHandle.TryCreate(channel, out var handle, out var reason))
        {
            return new PackBuildOutcome(null, reason, StatusCodes.Status400BadRequest);
        }

        var now = DateTimeOffset.UtcNow;
        var window = ChannelPostWindow.LastDays(now, days, maxPosts);

        var cache = services.GetService<IPackCacheStore>();
        var probe = services.GetService<ISupplierSignalProbe>();
        var settings = services.GetRequiredService<AccountsOptions>();

        // Which path this build will take is decided before the cache is consulted, because the answer is
        // part of what makes a cached pack the same pack: switching the reader on must not serve the old one.
        var plan = await PackPlan.ResolveAsync(services, cancellationToken).ConfigureAwait(false);
        var recipe = string.Join(
            '|',
            plan.Mode == SanfBox.Domain.Catalogue.PackMode.Vision ? "vision" : "ocr",
            plan.Provider ?? "-",
            plan.Model ?? "-",
            readPictures ? "pictures" : "text",
            days.ToString(System.Globalization.CultureInfo.InvariantCulture),
            maxPosts.ToString(System.Globalization.CultureInfo.InvariantCulture));

        // A channel that has published nothing since the last pull is served from the cache: no pull, no
        // model call, and the files are already made. The signal is the newest post id, one preview page.
        // It still spends one try, because the try is for the person's use of the product.
        if (!force && cache is not null && probe is not null)
        {
            var signal = await probe.ForChannelAsync(handle, cancellationToken).ConfigureAwait(false);
            signal = signal is null ? null : signal + "#" + recipe;
            var cached = await cache.FindAsync(SupplierKind.TelegramChannel, handle.Value, cancellationToken).ConfigureAwait(false);

            if (cached is not null
                && signal is not null
                && string.Equals(cached.Signal, signal, StringComparison.Ordinal)
                && cached.BuiltAt.AddHours(settings.SupplierCacheHours) > DateTimeOffset.UtcNow)
            {
                var cachedTitle = System.Text.Json.Nodes.JsonNode.Parse(cached.SummaryJson)?["supplier"]?["title"]?.GetValue<string>();
                var cachedId = store.SaveCached(cached.Docx, cached.Pdf, cachedTitle);
                if (account is not null && TrialCounter.ShouldCharge(cached.ProductCount, appSettings.CountEmptySearches))
                {
                    await accounts!.CountBuildAsync(account.Id, cancellationToken).ConfigureAwait(false);
                }

                return new PackBuildOutcome(CachedSummary(cached.SummaryJson, cachedId, cached.BuiltAt), null, StatusCodes.Status200OK);
            }
        }

        // The plan resolved above decides the path; which one it was is recorded on the pack.

        BuildPackResult built;
        var registry = services.GetService<BuildProgressRegistry>();
        if (buildId is { Length: > 0 } && registry is not null)
        {
            registry.Start(buildId);
        }

        var sink = buildId is { Length: > 0 } && registry is not null
            ? new Progress<PackProgress>(progress => registry.Report(buildId, progress))
            : null;

        var stage = BuildStage.Reading;
        try
        {
            var handler = plan.Mode == SanfBox.Domain.Catalogue.PackMode.Vision
                ? PackPlan.VisionHandler(services, plan)
                : channelHandler;

            built = await handler
                .HandleAsync(new BuildPackRequest(handle, window, ReadPictures: readPictures) { Mode = plan.Mode }, sink, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (PackBuildException error)
        {
            // The reason the channel could not be read is the whole answer: an empty 500 threw it away
            // and the screen could only say that something went wrong. A private channel is named
            // separately so the screen can show it as its own panel rather than a line of red text.
            var failureReason = error.Status == ChannelLookupStatus.Private ? "channel-private" : null;
            Finish(buildId, registry, error.Message);
            return new PackBuildOutcome(null, error.Message, StatusCodes.Status400BadRequest, failureReason);
        }
        catch (ChannelSourceException error)
        {
            Finish(buildId, registry, error.Message);
            return new PackBuildOutcome(null, error.Message, StatusCodes.Status400BadRequest);
        }
        catch (OperationCanceledException)
        {
            return new PackBuildOutcome(null, "البناء اتلغى قبل ما يخلص. جرّب تاني.", StatusCodes.Status400BadRequest);
        }
        catch (Exception error)
        {
            // Nothing about a supplier's data may end in a 500 with no body: the screen would show a blank
            // nothing and the person would have no way to tell a broken build from a hung one.
            return new PackBuildOutcome(
                null,
                "البناء وقف في مرحلة «" + Stage(stage) + "»: " + error.GetType().Name + " — " + error.Message,
                StatusCodes.Status500InternalServerError);
        }

        if (buildId is { Length: > 0 } && registry is not null)
        {
            if (built.Posts.Count >= maxPosts)
            {
                registry.Warn(buildId, "وقفت عند " + maxPosts + " بوست لأن ده حد البناء الواحد");
            }

            if (built.Document.Stats.PictureReadFailures > 0)
            {
                registry.Warn(buildId, built.Document.Stats.PictureReadFailures + " صورة مانزلتش، الصفوف بتاعتها ناقصة صورة");
            }

            if (built.ReaderNote is { Length: > 0 } note && built.Mode == SanfBox.Domain.Catalogue.PackMode.Vision)
            {
                registry.Warn(buildId, "الموديل مردش على بعض البوستات: " + note);
            }
        }

        if (plan.Mode == SanfBox.Domain.Catalogue.PackMode.Ocr)
        {
            // The local reader is the one that ran, and the reason it ran is part of the answer: a build
            // that silently went local is what leaves a person unable to tell a broken key from a good one.
            built = built with { ReaderNote = plan.Reason };
        }

        try
        {
            if (cache is not null && probe is not null && built.Document.Products.Count > 0)
            {
                var signal = await probe.ForChannelAsync(handle, cancellationToken).ConfigureAwait(false);
                signal = signal is null ? null : signal + "#" + recipe;
                stage = BuildStage.Caching;
                await cache.SaveAsync(
                    new PackCacheEntry(
                        string.Empty,
                        SupplierKind.TelegramChannel,
                        handle.Value,
                        signal,
                        built.Document.Products.Count,
                        System.Text.Json.JsonSerializer.Serialize(store.Summary(string.Empty, built)),
                        store.Bytes(built, SanfBox.Application.Ports.PackFormat.Docx),
                        store.Bytes(built, SanfBox.Application.Ports.PackFormat.Pdf),
                        DateTimeOffset.UtcNow),
                    cancellationToken).ConfigureAwait(false);
            }

            if (account is not null && TrialCounter.ShouldCharge(built.Document.Products.Count, appSettings.CountEmptySearches))
            {
                await accounts!.CountBuildAsync(account.Id, cancellationToken).ConfigureAwait(false);
            }

            stage = BuildStage.Writing;
            var id = store.Save(built);
            Finish(buildId, registry, null);
            return new PackBuildOutcome(store.Summary(id, built), null, StatusCodes.Status200OK);
        }
        catch (OperationCanceledException)
        {
            Finish(buildId, registry, "اتلغى");
            return new PackBuildOutcome(null, "البناء اتلغى قبل ما يخلص. جرّب تاني.", StatusCodes.Status400BadRequest);
        }
        catch (Exception error)
        {
            // A finished channel that dies while its files are being written must still say so: this is the
            // step that used to throw away twenty minutes of reading and answer with nothing at all.
            var sentence = "البناء وقف في مرحلة «" + Stage(stage) + "»: " + error.GetType().Name + " — " + error.Message;
            Finish(buildId, registry, sentence);
            return new PackBuildOutcome(null, sentence, StatusCodes.Status500InternalServerError);
        }
    }

    /// <summary>Closes the progress entry, so the screen stops waiting the moment the build is over.</summary>
    private static void Finish(string? buildId, BuildProgressRegistry? registry, string? error)
    {
        if (buildId is { Length: > 0 } && registry is not null)
        {
            registry.Finish(buildId, error);
        }
    }

    /// <summary>The stage names the person reads when a build stops early.</summary>
    private static string Stage(BuildStage stage) => stage switch
    {
        BuildStage.Reading => "قراءة البوستات",
        BuildStage.Caching => "حفظ الكاش",
        _ => "كتابة الملفات",
    };

    private enum BuildStage
    {
        Reading,
        Caching,
        Writing,
    }

    /// <summary>A cached summary is the same shape, with the id of this session's copy and the cache flag.</summary>
    private static System.Text.Json.Nodes.JsonNode CachedSummary(string summaryJson, string id, DateTimeOffset builtAt)
    {
        var node = System.Text.Json.Nodes.JsonNode.Parse(summaryJson)!.AsObject();
        node["id"] = id;
        node["cached"] = true;
        node["builtAt"] = builtAt;
        return node;
    }
}
