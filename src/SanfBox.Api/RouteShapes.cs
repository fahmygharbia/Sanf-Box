namespace SanfBox.Api;

/// <summary>
/// The answers the routes send, in one place, as named methods rather than object literals inside a route lambda.
///
/// They are here for one reason: a capture of a screen is only worth what the stub behind it is worth, and a stub that drifts from the
/// route photographs a screen nobody will see. Two of those drifted and both were found by eye. A test cannot reflect over an anonymous
/// object built inside a lambda, but it can call a method and serialise what it returns - so the shapes live here, and
/// <c>RouteShapeTests</c> compares each one's property names against the fixtures the capture stub reads. A stub that changes without the
/// route changing, or a route that gains a field without the fixture, fails the unit suite.
///
/// Each method keeps the exact property names the routes have always sent; this is a move, not a rename.
/// </summary>
internal static class RouteShapes
{
    /// <summary>
    /// The imports the import screen reads: which file, where from, what came of it and how many rows and faults it carried. The account id
    /// and the stored path are not here - a screen has no use for either, and a path is a thing to leak rather than to draw.
    /// </summary>
    internal static object ImportRuns(IEnumerable<SanfBox.Domain.Importing.ImportRun> runs) => runs.Select(run => new
    {
        id = run.Id,
        source = run.Source.ToString(),
        fileName = run.FileName,
        state = run.State.ToString(),
        rows = run.RowCount,
        faults = run.FaultCount,
        committed = run.CommittedCount,
        createdAt = run.CreatedAt,
        committedAt = run.CommittedAt,
    }).ToList();

    /// <summary>
    /// The sending providers the email screen reads. The secret is not here: the screen is told whether one is stored and its last four
    /// characters, which is what a person needs to recognise it, and nothing that could send mail as him.
    /// </summary>
    internal static object EmailProviders(IEnumerable<SanfBox.Application.Email.EmailSettings> rows) => rows.Select(row => new
    {
        id = row.Id,
        kind = row.Kind == SanfBox.Application.Email.EmailProviderKind.Smtp ? "smtp" : "token",
        name = row.Name,
        host = row.Host,
        port = row.Port,
        userName = row.UserName,
        fromAddress = row.FromAddress,
        hasSecret = row.HasSecret,
        maskedTail = row.MaskedTail,
        isActive = row.IsActive,
        updatedAt = row.UpdatedAt,
    }).ToList();

    /// <summary>The last message that left the system, or null when none has. Three fields, because that is the whole sentence the screen prints.</summary>
    internal static object? EmailLastSent(SanfBox.Application.Email.OutboundEmail? last) =>
        last is null ? null : new { recipient = last.Recipient, subject = last.Subject, sentAt = last.SentAt };

    /// <summary>
    /// The accounts as the access screen reads them: who, which role, what is left of the allowance, whether they can sign in, and when they
    /// last did. The password hash is not here and never leaves the store - the screen is told whether one exists, which is all it asks.
    /// </summary>
    internal static object Accounts(IEnumerable<SanfBox.Application.Accounts.AccountRecord> rows) => rows.Select(row => new
    {
        id = row.Id,
        email = row.Email,
        role = row.Role.ToString(),
        allowance = row.Allowance,
        used = row.Used,
        remaining = row.Remaining,
        hasPassword = !string.IsNullOrEmpty(row.PasswordHash),
        isActive = row.IsActive,
        lastSignInAt = row.LastSignInAt,
        createdAt = row.CreatedAt,
    }).ToList();

    /// <summary>
    /// The cached packs as the cache screen reads them: what each one is, when it was built, by which reader, and how big - the two file
    /// sizes and their sum, because the screen shows the sum and a person should not have to add it up from a picture.
    /// </summary>
    internal static object Cache(IEnumerable<SanfBox.Application.Suppliers.PackCacheSummary> entries) => entries.Select(entry => new
    {
        id = entry.Id,
        kind = entry.Kind.ToString(),
        source = entry.Value,
        builtAt = entry.BuiltAt,
        products = entry.ProductCount,
        reader = entry.Reader,
        docxBytes = entry.DocxBytes,
        pdfBytes = entry.PdfBytes,
        bytes = entry.DocxBytes + entry.PdfBytes,
    }).ToList();

    /// <summary>
    /// The settings a screen reads: what is set, what the deployment's default is, and what is in force - three numbers, because "which
    /// one is running" is the question a person actually has - beside the finite limits and the range each accepts.
    /// </summary>
    internal static object Settings(
        SanfBox.Application.Settings.AppSettings current,
        int supplierCacheHoursDefault,
        SanfBox.Application.Settings.AccountQuotas quotas,
        int? exportsUsedThisHour) => new
        {
            tableSampleSize = current.TableSampleSize,
            countEmptySearches = current.CountEmptySearches,
            localOnly = current.LocalOnly,
            geminiEnabled = current.GeminiEnabled,
            cloudflareEnabled = current.CloudflareEnabled,
            quotas = new
            {
                exportsUsedThisHour,
                sources = quotas.Sources,
                rows = quotas.Rows,
                images = quotas.Images,
                exportsPerHour = quotas.ExportsPerHour,
                parallelBuilds = quotas.ParallelBuilds,
                areDefaults = quotas.AreDefaults,
                ranges = new
                {
                    sources = Range(SanfBox.Application.Settings.AccountQuotas.MinSources, SanfBox.Application.Settings.AccountQuotas.MaxSources),
                    rows = Range(SanfBox.Application.Settings.AccountQuotas.MinRows, SanfBox.Application.Settings.AccountQuotas.MaxRows),
                    images = Range(SanfBox.Application.Settings.AccountQuotas.MinImages, SanfBox.Application.Settings.AccountQuotas.MaxImages),
                    exportsPerHour = Range(SanfBox.Application.Settings.AccountQuotas.MinExportsPerHour, SanfBox.Application.Settings.AccountQuotas.MaxExportsPerHour),
                    parallelBuilds = Range(SanfBox.Application.Settings.AccountQuotas.MinParallelBuilds, SanfBox.Application.Settings.AccountQuotas.MaxParallelBuilds),
                },
            },
            supplierCacheHours = current.SupplierCacheHours,
            supplierCacheHoursDefault = supplierCacheHoursDefault,
            supplierCacheHoursInForce = current.CacheHoursInForce(supplierCacheHoursDefault),
            cacheHoursRange = Range(SanfBox.Application.Settings.AppSettings.MinCacheHours, SanfBox.Application.Settings.AppSettings.MaxCacheHours),
            sampleSizeRange = Range(SanfBox.Application.Settings.AppSettings.MinSampleSize, SanfBox.Application.Settings.AppSettings.MaxSampleSize),
        };

    /// <summary>What a limit may be set to. One shape for every range, so no screen has to guess which one carries min and max.</summary>
    private static object Range(int min, int max) => new { min, max };

    /// <summary>
    /// The queue as the jobs screen reads it: how many there are, and every field of each one - including the failure text in full, because
    /// a job that stopped is only useful if the reason is on the screen rather than in a log somebody has to go and find.
    /// </summary>
    internal static object Jobs(IReadOnlyList<SanfBox.Application.Jobs.JobRecord> jobs) => new
    {
        count = jobs.Count,
        jobs = jobs.Select(job => new
        {
            id = job.Id,
            kind = job.Kind,
            source = job.Source,
            status = job.Status,
            leaseOwner = job.LeaseOwner,
            leaseExpiresAt = job.LeaseExpiresAt,
            attempts = job.Attempts,
            progress = job.Progress,
            lastError = job.LastError,
        }),
    };

    /// <summary>One supplier as the admin directory lists it: the kind in the screen's own words, and the value as stored.</summary>
    internal static object Supplier(SanfBox.Application.Suppliers.SupplierRecord row) => new
    {
        id = row.Id,
        kind = row.Kind == SanfBox.Application.Suppliers.SupplierKind.TelegramChannel ? "telegram" : "website",
        value = row.Value,
        title = row.Title,
        tags = row.Tags,
        createdAt = row.CreatedAt,
    };

    /// <summary>Who is signed in, and what is left of the account's allowance. The screen shows the numbers, not an id or a name.</summary>
    internal static object AuthMe(string? email, string? role, int? allowance, int? used, int? remaining) => new
    {
        email,
        role,
        allowance,
        used,
        remaining,
    };

    /// <summary>
    /// A supplier's business contacts, with the state that separates "never read" from "read and it publishes none" from
    /// "has contacts", and the sentence a person can send without writing it themselves.
    /// </summary>
    internal static object Contacts(
        string supplierId,
        string state,
        DateTimeOffset? readAt,
        string? source,
        IReadOnlyList<object> contacts) => new
        {
            supplierId,
            state,
            readAt,
            source,
            contacts,
        };

    /// <summary>
    /// One offer row. The search and the comparison both answer with it, from here, so a compared price cannot arrive carrying a
    /// different set of facts from a searched one.
    /// </summary>
    internal static object ResultRow(SanfBox.Application.Catalogue.OfferSearchRow row) => new
    {
        offerId = row.OfferId,
        supplierId = row.SupplierId,

        // The name the merchant reads. The id stays beside it for the screen's fallback, not for display.
        supplier = row.SupplierTitle,
        productId = row.ProductId,
        title = row.Title,
        category = row.Category,
        sku = row.SourceSku,
        variant = row.VariantName,
        unit = row.SaleUnit,
        price = row.Price,
        currency = row.Currency,
        stock = row.Stock.ToString(),
        stockQuantity = row.StockQuantity,

        // The two facts the row may never lose: where the numbers came from, and when that reading was taken.
        readAt = row.ReadAt,
        source = row.SourceReference,
    };

    /// <summary>The results page: the cap in force, whether there is more, how many offers carry no product, and the rows.</summary>
    internal static object Results(SanfBox.Application.Catalogue.OfferSearchResult found) => new
    {
        cap = found.Cap,
        more = found.More,
        unlinked = found.Unlinked,
        rows = found.Rows.Select(ResultRow),
    };

    /// <summary>The builds this account made, as the cache remembers them.</summary>
    internal static object RecentPacks(IEnumerable<SanfBox.Application.Suppliers.PackCacheSummary> packs) => new
    {
        packs = packs.Select(pack => new
        {
            id = pack.Id,
            kind = pack.Kind.ToString(),
            value = pack.Value,
            builtAt = pack.BuiltAt,
            productCount = pack.ProductCount,
            docxBytes = pack.DocxBytes,
            pdfBytes = pack.PdfBytes,
        }).ToList(),
    };

    /// <summary>
    /// The buyer's page: the order's reference and state, what it cost, the one file and the window on it, and the two answers the owner
    /// configured - where the money goes and who to ask. Every value is the server's; the page computes none of them, which is why the
    /// projection is here where a test can read it rather than inline in the route.
    /// </summary>
    internal static object OrderPage(
        string reference,
        string state,
        decimal amount,
        string currency,
        string? fileName,
        bool ready,
        bool canDownload,
        DateTimeOffset? downloadUsedAt,
        DateTimeOffset? downloadExpiresAt,
        string? moneyDestination,
        string? supportAddress) => new
        {
            reference,
            state,
            amount,
            currency,
            fileName,
            ready,
            canDownload,
            downloadUsedAt,
            downloadExpiresAt,
            moneyDestination,
            supportAddress,
        };

    /// <summary>
    /// One supplier in the directory: who it is, how visible, and every source it has with the state an admin set. Hiding a supplier or
    /// denying a source changes what a build may read, so this is the answer the directory screen acts on, not a summary of it.
    /// </summary>
    internal static object Directory(SanfBox.Application.Suppliers.DirectoryEntry entry, DateTimeOffset now) => new
    {
        id = entry.SupplierId,
        title = entry.Title,
        visibility = entry.Visibility.ToString(),
        category = entry.Category,
        geography = entry.Geography,
        tags = entry.Tags,
        sources = entry.Sources.Select(source => new
        {
            kind = source.Kind.ToString(),
            value = source.Value,

            // What the row records, and what it means right now: a qualified source whose end date has passed reads as
            // Expired here without anybody having written that down, which is the same answer the build gets.
            status = source.Status.ToString(),
            state = source.StateAt(now).ToString(),
            expiresAt = source.ExpiresAt,
            identityKey = source.IdentityKey,
            proposedBy = source.ProposedBy,
            qualifiedAt = source.QualifiedAt,
        }),
    };

    /// <summary>
    /// The reset email as the store holds it, with the placeholders the template understands spelled the way the API spells them - the
    /// screen prints them verbatim as the words a merchant may type, so a renamed placeholder has to fail a test rather than a send.
    /// </summary>
    internal static object ResetTemplate(SanfBox.Application.Email.EmailTemplate template) => new
    {
        subject = template.Subject,
        body = template.Body,
        buttonLabel = template.ButtonLabel,
        placeholders = SanfBox.Application.Email.EmailTemplate.Placeholders,
    };

    /// <summary>One package draft: what it will contain, at which version, and the price an operator approved for it.</summary>
    internal static object PackageDraft(SanfBox.Domain.Packaging.PackageDraft draft) => new
    {
        id = draft.Id,
        supplierId = draft.SupplierId,
        formats = draft.Formats,
        rowCap = draft.RowCap,
        version = draft.Version,
        createdAt = draft.CreatedAt,
        approvedPrice = draft.ApprovedPrice,
        approvedPriceCurrency = draft.ApprovedPriceCurrency,
        hasApprovedPrice = draft.HasApprovedPrice,
    };
}
