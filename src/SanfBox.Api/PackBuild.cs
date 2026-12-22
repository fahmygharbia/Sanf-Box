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
        string? accountId,
        IAccountStore? accounts,
        CancellationToken cancellationToken)
    {
        var logger = services.GetService<ILoggerFactory>()?.CreateLogger("SanfBox.PackBuild");

        // The account is read first, because the rule about when a try is spent is the same for both
        // kinds of input and has to be decided before either of them runs.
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

            // A platform this milestone declines to read is answered here, before any request leaves, with the
            // sentence that says what does work. Its own reason, so the screen can say it as its own thing.
            if (SanfBox.Domain.Sources.UnsupportedPlatform.For(address) is { } platform)
            {
                return new PackBuildOutcome(
                    null,
                    SanfBox.Domain.Sources.UnsupportedPlatform.Sentence(platform),
                    StatusCodes.Status400BadRequest,
                    "source-unsupported");
            }

            try
            {
                var fromStore = await storeHandler
                    .HandleAsync(new StorePackRequest(address, ReadPictures: readPictures) { AccountId = accountId }, null, cancellationToken)
                    .ConfigureAwait(false);
                if (account is not null && TrialCounter.ShouldCharge(fromStore.Document.Products.Count, appSettings.CountEmptySearches))
                {
                    await Bounded(
                        logger,
                        buildId,
                        "counter-update",
                        token => accounts!.CountBuildAsync(account.Id, token),
                        cancellationToken).ConfigureAwait(false);
                }

                var storeId = store.Save(fromStore, accountId, address.Origin);

                if (SanfBox.Domain.Suppliers.SourceIdentity.TryWebsiteKey(address.Origin, out var storeSourceKey, out _))
                {
                    await KeepPicturesAsync(services, logger, accountId, fromStore, storeSourceKey, cancellationToken)
                        .ConfigureAwait(false);
                }

                // The shop's own page is the reading that produced these contacts, so they are stored against the supplier
                // that owns this address - when the directory knows it.
                if (SanfBox.Domain.Suppliers.SourceIdentity.TryWebsiteKey(address.Origin, out var websiteKey, out _))
                {
                    await RecordContactsAsync(
                        services,
                        logger,
                        websiteKey,
                        fromStore.Document.Supplier,
                        address.Origin,
                        buildId ?? "-",
                        cancellationToken).ConfigureAwait(false);
                }

                return new PackBuildOutcome(store.Summary(storeId, fromStore), null, StatusCodes.Status200OK);
            }
            catch (StoreSourceException error)
            {
                return new PackBuildOutcome(null, error.Message, StatusCodes.Status400BadRequest);
            }
        }

        // A platform this milestone declines, pasted into the channel field: the same answer as on the store path,
        // rather than the handle rule's shorter sentence about a name that looks wrong.
        if (SanfBox.Domain.Sources.UnsupportedPlatform.ForInput(channel) is { } declinedChannel)
        {
            return new PackBuildOutcome(
                null,
                SanfBox.Domain.Sources.UnsupportedPlatform.Sentence(declinedChannel),
                StatusCodes.Status400BadRequest,
                "source-unsupported");
        }

        if (!ChannelHandle.TryCreate(channel, out var handle, out var reason))
        {
            return new PackBuildOutcome(null, reason, StatusCodes.Status400BadRequest);
        }

        var now = DateTimeOffset.UtcNow;
        var window = ChannelPostWindow.LastDays(now, days, maxPosts);

        logger?.LogInformation(
            "Build {BuildId} started: channel={Channel} days={Days} maxPosts={MaxPosts} pictures={Pictures} force={Force}",
            LogValue.Escape(buildId ?? "-"),
            LogValue.Escape(handle.Value),
            days,
            maxPosts,
            readPictures,
            force);

        var cache = services.GetService<IPackCacheStore>();
        var probe = services.GetService<ISupplierSignalProbe>();
        var settings = services.GetRequiredService<AccountsOptions>();

        // Which path this build will take is decided before the cache is consulted, because the answer is
        // part of what makes a cached pack the same pack: switching the reader on must not serve the old one.
        // Resolving it touches the database (settings, saved keys), so a failure there must not end the build:
        // it falls back to the local reader and says why, in the log and on the pack.
        PackPlanDecision plan;
        string? planFailure = null;
        try
        {
            plan = await PackPlan.ResolveAsync(services, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            planFailure = error.GetType().Name + " — " + error.Message;
            logger?.LogError(error, "Build {BuildId} could not resolve its plan; falling back to the local reader", LogValue.Escape(buildId ?? "-"));
            plan = new PackPlanDecision(SanfBox.Domain.Catalogue.PackMode.Ocr, null, null) { Reason = "plan-failed" };
        }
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
            var cached = await Bounded(
                logger,
                buildId,
                "cache-read",
                token => cache.FindAsync(SupplierKind.TelegramChannel, handle.Value, accountId, token),
                cancellationToken).ConfigureAwait(false);

            if (cached is not null
                && signal is not null
                && string.Equals(cached.Signal, signal, StringComparison.Ordinal)
                && SanfBox.Domain.Catalogue.PackCacheFreshness.IsFresh(
                    cached.BuiltAt,
                    appSettings.CacheHoursInForce(settings.SupplierCacheHours),
                    DateTimeOffset.UtcNow))
            {
                var cachedTitle = System.Text.Json.Nodes.JsonNode.Parse(cached.SummaryJson)?["supplier"]?["title"]?.GetValue<string>();
                // The files are addressed by the pack id the row was written with, so the download route finds
                // them on disk. Nothing is copied into memory: a cache hit must not read megabytes it may not need.
                var cachedId = cached.Id;
                if (account is not null && TrialCounter.ShouldCharge(cached.ProductCount, appSettings.CountEmptySearches))
                {
                    await Bounded(
                        logger,
                        buildId,
                        "counter-update",
                        token => accounts!.CountBuildAsync(account.Id, token),
                        cancellationToken).ConfigureAwait(false);
                }

                return new PackBuildOutcome(store.CachedSummary(cached.SummaryJson, cachedId, cachedTitle, cached.BuiltAt), null, StatusCodes.Status200OK);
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
                .HandleAsync(new BuildPackRequest(handle, window, ReadPictures: readPictures) { Mode = plan.Mode, AccountId = accountId }, sink, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (PackBuildException error)
        {
            // The reason the channel could not be read is the whole answer: an empty 500 threw it away
            // and the screen could only say that something went wrong. Each refusal carries its own token,
            // so a channel that is closed, one that does not exist and one that could not be reached are
            // told apart on the screen instead of arriving as the same line of red text.
            var failureReason = ChannelFailureReason.For(error.Status);
            logger?.LogWarning(
                "Build {BuildId} stopped reading {Channel}: {Reason}",
                LogValue.Escape(buildId ?? "-"),
                LogValue.Escape(handle.Value),
                LogValue.Escape(error.Message));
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
            if (planFailure is not null)
            {
                registry.Warn(buildId, "معرفناش نقرا إعدادات المزود فبنقرا محلي: " + planFailure);
            }

            if (built.Posts.Count >= maxPosts)
            {
                registry.Warn(buildId, "وقفت عند " + maxPosts + " بوست لأن ده حد البناء الواحد");
            }

            if (built.Document.Stats.PictureReadFailures > 0)
            {
                registry.Warn(buildId, built.Document.Stats.PictureReadFailures + " صورة مانزلتش، الصفوف بتاعتها ناقصة صورة");
            }

            // The provider's own words go to the log, with the model name and the status in them. The screen
            // gets one short sentence a merchant can act on, or nothing at all.
            if (built.ReaderDiagnostics is { Length: > 0 } diagnostics)
            {
                logger?.LogWarning(
                    "Build {BuildId}: the vision reader failed - {Diagnostics}",
                    LogValue.Escape(buildId ?? "-"),
                    LogValue.Escape(diagnostics));

                // The admin sees this where the provider is configured, because a wrong model name is theirs
                // to fix. Only the reader, the status and the time are kept; the words stay in this log line.
                services.GetService<ProviderProblems>()?.Record(built.Reader, diagnostics, DateTimeOffset.UtcNow);
            }
            else if (built.Mode == SanfBox.Domain.Catalogue.PackMode.Vision)
            {
                // A vision read that came back clean is the proof that the configuration is right now, so the
                // old line goes without anyone having to re-save a key first.
                services.GetService<ProviderProblems>()?.Clear();
            }

            if (built.ReaderNote is { Length: > 0 } note)
            {
                var sentence = note switch
                {
                    "vision-failed" => "قراءة الصور بالموديل مش شغالة دلوقتي، فالملف ده اتعمل من نص البوستات.",
                    "vision-some-posts-failed" => "الموديل مردش على بعض البوستات، فالصفوف دي جاية من نص البوست.",
                    _ => string.Empty,
                };

                if (sentence.Length > 0)
                {
                    registry.Warn(buildId ?? string.Empty, sentence);
                }
            }
        }

        if (plan.Mode == SanfBox.Domain.Catalogue.PackMode.Ocr)
        {
            // The local reader is the one that ran, and the reason it ran is part of the answer: a build
            // that silently went local is what leaves a person unable to tell a broken key from a good one.
            built = built with { ReaderNote = planFailure is null ? plan.Reason : "plan-failed" };
        }

        // Before anything is written: which of the rows the previous reading carried this one no longer has. That is the one
        // input `OfferValidation` has taken since it was written and never received, and without it a post the supplier
        // deleted kept its price in the next pack. The comparison itself refuses to answer across a different window, a
        // partial read, or a summary too old to know when its rows were published - see WithdrawnRows.
        if (cache is not null && probe is not null && accountId is not null)
        {
            try
            {
                var previous = await Bounded(
                    logger,
                    buildId,
                    "cache-read",
                    token => cache.FindAsync(SupplierKind.TelegramChannel, handle.Value, accountId, token),
                    cancellationToken).ConfigureAwait(false);

                var withdrawn = SanfBox.Application.Building.WithdrawnRows.Between(previous?.SummaryJson, built.Document);
                if (withdrawn.Count > 0)
                {
                    built = built with { Withdrawn = withdrawn };
                    registry?.Warn(buildId ?? string.Empty, withdrawn.Count + " صف اتسحب من المصدر ومش هينزل في الباقة");
                }
            }
            catch (Exception error) when (error is not OperationCanceledException)
            {
                // The comparison is an improvement on the pack, not a condition for building one: a cache that cannot be read
                // leaves the pack as it was before this rule existed, and says so in the log rather than failing the build.
                logger?.LogError(error, "Build {BuildId}: the previous reading could not be read, so no row was compared for withdrawal", LogValue.Escape(buildId ?? "-"));
            }
        }

        try
        {
            // The pack is stored first, so its id exists for the cached copy: a download can then be answered
            // by that id even after the process that built it has restarted.
            stage = BuildStage.Writing;
            var packId = store.Save(built, accountId, handle.Value);

            // The channel's bio is the reading: its contacts are stored against the supplier that owns this handle.
            if (SanfBox.Domain.Suppliers.SourceIdentity.TryChannelKey(handle.Value, out var channelKey, out _))
            {
                await KeepPicturesAsync(services, logger, accountId, built, channelKey, cancellationToken)
                    .ConfigureAwait(false);

                await RecordContactsAsync(
                    services,
                    logger,
                    channelKey,
                    built.Document.Supplier,
                    handle.Value,
                    buildId ?? "-",
                    cancellationToken).ConfigureAwait(false);
            }


            if (cache is not null && probe is not null && built.Document.Products.Count > 0)
            {
                var signal = await probe.ForChannelAsync(handle, cancellationToken).ConfigureAwait(false);
                signal = signal is null ? null : signal + "#" + recipe;
                stage = BuildStage.Caching;

                // The files go to disk first, because they are what the person downloads; the row is then a small
                // piece of metadata pointing at them. A row write that fails leaves the files where they are, so a
                // build that took minutes still hands over what it made.
                var files = services.GetService<SanfBox.Infrastructure.Storage.PackFileStore>();
                var docxPath = files?.Save(store.Bytes(built, SanfBox.Application.Ports.PackFormat.Docx), "docx");
                var pdfPath = files?.Save(store.Bytes(built, SanfBox.Application.Ports.PackFormat.Pdf), "pdf");
                var xlsxPath = files?.Save(store.Bytes(built, SanfBox.Application.Ports.PackFormat.Xlsx), "xlsx");

                try
                {
                    await Bounded(
                        logger,
                        buildId,
                        "cache-write",
                        token => cache.SaveAsync(
                            new PackCacheEntry(
                                packId,
                                accountId,
                                SupplierKind.TelegramChannel,
                                handle.Value,
                                signal,
                                built.Document.Products.Count,
                                built.Document.Products.Count(product => !string.IsNullOrWhiteSpace(product.ImageUrl)),
                                System.Text.Json.JsonSerializer.Serialize(store.Summary(packId, built)),
                                [],
                                [],
                                DateTimeOffset.UtcNow,
                                docxPath,
                                pdfPath,
                                xlsxPath),
                            token),
                        cancellationToken).ConfigureAwait(false);
                }
                catch (Exception error) when (error is not OperationCanceledException)
                {
                    // The cache is a convenience. Losing it must not lose the pack the person waited for.
                    logger?.LogError(error, "Build {BuildId}: the cache row was not written; the files are on disk at {Docx} and {Pdf}", LogValue.Escape(buildId ?? "-"), LogValue.Escape(docxPath), LogValue.Escape(pdfPath));
                    registry?.Warn(buildId ?? string.Empty, "الكاش ماتحفظش، بس الملفين اتعملوا وجاهزين للتحميل");
                }
            }

            if (account is not null && TrialCounter.ShouldCharge(built.Document.Products.Count, appSettings.CountEmptySearches))
            {
                await Bounded(
                    logger,
                    buildId,
                    "counter-update",
                    token => accounts!.CountBuildAsync(account.Id, token),
                    cancellationToken).ConfigureAwait(false);
            }

            // The entry is closed by whoever stores the summary (the job), not here: a poll that lands between
            // "finished" and "summary stored" would otherwise read a finished build with no pack in it.
            return new PackBuildOutcome(store.Summary(packId, built), null, StatusCodes.Status200OK);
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
            logger?.LogError(
                error,
                "Build {BuildId} failed at stage {Stage}: channel={Channel} days={Days}",
                LogValue.Escape(buildId ?? "-"),
                Stage(stage),
                LogValue.Escape(handle.Value),
                days);
            Finish(buildId, registry, sentence);
            return new PackBuildOutcome(null, sentence, StatusCodes.Status500InternalServerError);
        }
    }

    /// <summary>How long a database step may take before it is treated as a failure rather than a wait.</summary>
    private static readonly TimeSpan DatabaseBudget = TimeSpan.FromSeconds(25);

    /// <summary>
    /// Runs one database step under a time budget and a name. A lock that never clears becomes a sentence the
    /// screen can show and a line in the terminal, instead of a build that sits there printing SQL for ever.
    /// </summary>
    private static async Task<T> Bounded<T>(
        ILogger? logger,
        string? buildId,
        string step,
        Func<CancellationToken, Task<T>> work,
        CancellationToken cancellationToken)
    {
        using var budget = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        budget.CancelAfter(DatabaseBudget);

        try
        {
            return await work(budget.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException error) when (!cancellationToken.IsCancellationRequested)
        {
            logger?.LogError(error, "Build {BuildId}: the {Step} database step did not finish within {Seconds}s", LogValue.Escape(buildId ?? "-"), step, DatabaseBudget.TotalSeconds);
            throw new TimeoutException("خطوة «" + step + "» في قاعدة البيانات خدت أكتر من " + DatabaseBudget.TotalSeconds + " ثانية. شوف لو في استعلام قافل الجدول.", error);
        }
    }

    private static async Task Bounded(
        ILogger? logger,
        string? buildId,
        string step,
        Func<CancellationToken, Task> work,
        CancellationToken cancellationToken)
    {
        await Bounded<bool>(logger, buildId, step, async token =>
        {
            await work(token).ConfigureAwait(false);
            return true;
        }, cancellationToken).ConfigureAwait(false);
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

    /// <summary>
    /// Stores the contacts the page just published against the supplier that owns this source, when the directory knows it.
    /// This is the only place contacts are written, and it runs on the reading that produced them: a stored contact that no
    /// reading produced cannot exist, and a contact on a screen can always be traced back to the reading that found it.
    ///
    /// It never fails a build. The pack is already stored by the time this runs, and a contact that could not be recorded is
    /// worth a log line, not the loss of the person's result.
    /// </summary>
    /// <summary>
    /// Keeps what the build ended up with, through the one class that owns those rules, so the host only decides when.
    /// </summary>
    private static async Task KeepPicturesAsync(
        IServiceProvider services,
        ILogger? logger,
        string? accountId,
        BuildPackResult built,
        string sourceIdentityKey,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(accountId)
            || services.GetService<SanfBox.Application.Catalogue.IProductPictures>() is not { } pictures
            || services.GetService<SanfBox.Application.Suppliers.ISupplierDirectory>() is not { } directory)
        {
            return;
        }

        try
        {
            var kept = await new SanfBox.Application.Building.KeepProductPictures(pictures, directory)
                .RunAsync(accountId, built, sourceIdentityKey, cancellationToken)
                .ConfigureAwait(false);

            if (kept > 0)
            {
                logger?.LogInformation("Build {BuildId}: kept {Kept} pictures so the next build does not fetch them again", LogValue.Escape(sourceIdentityKey), kept);
            }
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            // A picture that could not be kept must not fail a build that produced its documents: the pack is the deliverable,
            // the picture is what saves the next fetch. It is logged rather than swallowed silently.
            logger?.LogWarning("Build {BuildId}: pictures were not kept - {Reason}", LogValue.Escape(sourceIdentityKey), LogValue.Escape(error.Message));
        }
    }

    private static async Task RecordContactsAsync(
        IServiceProvider services,
        ILogger? logger,
        string? identityKey,
        SanfBox.Domain.Channels.SupplierIdentity? identity,
        string? sourceReference,
        string buildId,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(identityKey) || identity is null)
        {
            return;
        }

        var contacts = services.GetService<SanfBox.Application.Suppliers.ISupplierContactStore>();
        var directory = services.GetService<SanfBox.Application.Suppliers.ISupplierDirectory>();
        if (contacts is null || directory is null)
        {
            return;
        }

        try
        {
            var entry = await directory.FindBySourceAsync(identityKey, cancellationToken).ConfigureAwait(false);
            if (entry is null)
            {
                // A source the directory does not know has no supplier to attach a contact to, and inventing one would be
                // worse than not storing it.
                return;
            }

            await contacts
                .SaveReadingAsync(entry.SupplierId, identity.Contacts, DateTimeOffset.UtcNow, sourceReference, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            logger?.LogWarning(error, "Build {BuildId} could not record the contacts it read from {Source}", LogValue.Escape(buildId), LogValue.Escape(sourceReference));
        }
    }
}
