using System.Globalization;
using Microsoft.EntityFrameworkCore;
using SanfBox.Application.Catalogue;
using SanfBox.Domain.Catalogue;
using SanfBox.Domain.Suppliers;

namespace SanfBox.Infrastructure.Persistence;

/// <summary>
/// The catalogue on the tool's own database. Every read starts from the account asking: the offer carries it, the
/// revision reaches it through its offer, and the tier reaches it through the revision and its offer. Nothing here
/// takes a child id on its own, because a child id is not a permission.
/// </summary>
public sealed class EfOfferStore : IOfferStore
{
    private readonly Func<SanfBoxDbContext> _contexts;
    private readonly TimeProvider _clock;
    private readonly IOfferFieldFreshness _freshness;

    /// <summary>
    /// The freshness writer is a required argument, not an optional one: when it defaulted to null the composition root
    /// silently built a store that recorded nothing, and every offer read back an empty field list while every test that
    /// constructed the store by hand passed. A store that cannot be built without its writer cannot be wired wrong.
    /// </summary>
    public EfOfferStore(Func<SanfBoxDbContext> contexts, TimeProvider clock, IOfferFieldFreshness freshness)
    {
        ArgumentNullException.ThrowIfNull(clock);
        _contexts = contexts;
        _clock = clock;
        _freshness = freshness;
    }

    public async Task SaveBatchAsync(string accountId, IReadOnlyList<ProductWithOffer> batch, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(accountId);
        ArgumentNullException.ThrowIfNull(batch);

        await using var context = _contexts();

        // The InMemory provider has no transactions; everywhere else the batch is one.
        var transactional = context.Database.IsRelational();
        await using var transaction = transactional ? await context.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false) : null;

        try
        {
            foreach (var item in batch)
            {
                if (!string.Equals(item.Product.AccountId, accountId, StringComparison.Ordinal)
                    || !string.Equals(item.Offer.AccountId, accountId, StringComparison.Ordinal))
                {
                    throw new InvalidOperationException("this batch carries a row that belongs to another account");
                }

                context.CatalogueProducts.Add(new CatalogueProductRow
                {
                    Id = item.Product.ProductId,
                    AccountId = item.Product.AccountId,
                    IdentityKey = item.Product.IdentityKey,
                    Title = item.Product.Title,
                    TitleInferred = item.Product.TitleInferred,
                    SourceCategory = item.Product.SourceCategory,
                    ApprovedCategory = item.Product.ApprovedCategory,
                    FirstObservedAt = item.Product.FirstObservedAt,
                });

                foreach (var name in item.Product.VariantNames)
                {
                    context.CatalogueVariants.Add(new CatalogueVariantRow { ProductId = item.Product.ProductId, Name = name });
                }

                context.Offers.Add(new OfferRow
                {
                    Id = item.Offer.OfferId,
                    AccountId = item.Offer.AccountId,
                    SupplierId = item.Offer.SupplierId,
                    ProductId = item.Product.ProductId,
                    SourceSku = item.Offer.SourceSku,
                    VariantName = item.Offer.VariantName,
                    SaleUnit = item.Offer.SaleUnit,
                    UnitsPerCarton = item.Offer.UnitsPerCarton,
                    MinimumOrderQuantity = item.Offer.MinimumOrderQuantity,
                    MinimumOrderSource = item.Offer.MinimumOrderSource,
                    StockState = item.Offer.StockState,
                    StockQuantity = item.Offer.StockQuantity,
                    SourceUpdatedAt = item.Offer.SourceUpdatedAt,
                });

                foreach (var revision in item.Offer.Prices)
                {
                    context.OfferPriceRevisions.Add(new OfferPriceRevisionRow
                    {
                        Id = revision.RevisionId,
                        OfferId = item.Offer.OfferId,
                        EffectiveAt = revision.EffectiveAt,
                        ObservedAt = revision.ObservedAt,
                        Source = revision.Source,
                        SourceReference = revision.SourceReference,
                    });

                    foreach (var tier in revision.Tiers)
                    {
                        context.OfferPriceTiers.Add(new OfferPriceTierRow
                        {
                            Id = Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture),
                            RevisionId = revision.RevisionId,
                            Kind = tier.Kind,
                            Amount = tier.Price.Amount,
                            Currency = tier.Price.Currency,
                            MinimumQuantity = tier.MinimumQuantity,
                            MaximumQuantity = tier.MaximumQuantity,
                            Audience = tier.Audience,
                            SaleUnit = tier.SaleUnit,
                            Calculated = tier.Calculated,
                        });
                    }
                }

                foreach (var evidence in item.Evidence)
                {
                    context.FieldEvidence.Add(FieldEvidenceRow.From(
                        Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture),
                        accountId,
                        item.Offer.OfferId,
                        item.Product.ProductId,
                        evidence));
                }
            }

            await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

            if (transaction is not null)
            {
                await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            }
        }
        catch
        {
            if (transaction is not null)
            {
                await transaction.RollbackAsync(CancellationToken.None).ConfigureAwait(false);
            }

            throw;
        }

        // The batch is a second write path - a manual product and a batch of pictures both come through it - and a row with no
        // freshness beside it reads as nothing ever read. Recorded outside the try, after the commit: a batch that rolls back
        // leaves no reading behind, and a recording that throws cannot roll back products that are already saved or turn a
        // saved batch into a reported failure.
        foreach (var item in batch)
        {
            await RecordFreshnessAsync(item.Offer, cancellationToken).ConfigureAwait(false);
        }
    }

    public async Task SaveProductAsync(CatalogueProduct product, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(product);

        await using var context = _contexts();
        var row = await context.CatalogueProducts
            .FirstOrDefaultAsync(existing => existing.Id == product.ProductId, cancellationToken)
            .ConfigureAwait(false);

        if (row is null)
        {
            row = new CatalogueProductRow { Id = product.ProductId, AccountId = product.AccountId, IdentityKey = product.IdentityKey };
            context.CatalogueProducts.Add(row);
        }
        else if (!string.Equals(row.AccountId, product.AccountId, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("this product belongs to another account");
        }

        row.IdentityKey = product.IdentityKey;
        row.Title = product.Title;
        row.TitleInferred = product.TitleInferred;
        row.SourceCategory = product.SourceCategory;
        row.ApprovedCategory = product.ApprovedCategory;
        row.FirstObservedAt = product.FirstObservedAt;

        var stored = await context.CatalogueVariants
            .Where(variant => variant.ProductId == product.ProductId)
            .Select(variant => variant.Name)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        foreach (var name in product.VariantNames.Where(name => !stored.Contains(name)))
        {
            context.CatalogueVariants.Add(new CatalogueVariantRow { ProductId = product.ProductId, Name = name });
        }

        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<CatalogueProduct?> FindProductAsync(string accountId, string productId, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(accountId);

        await using var context = _contexts();
        var row = await context.CatalogueProducts
            .AsNoTracking()
            .FirstOrDefaultAsync(product => product.Id == productId && product.AccountId == accountId, cancellationToken)
            .ConfigureAwait(false);

        if (row is null)
        {
            return null;
        }

        var variants = await context.CatalogueVariants
            .AsNoTracking()
            .Where(variant => variant.ProductId == row.Id)
            .Select(variant => variant.Name)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return ToProduct(row, variants);
    }

    public async Task<IReadOnlyList<CatalogueProduct>> ListProductsAsync(string accountId, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(accountId);

        await using var context = _contexts();
        var rows = await context.CatalogueProducts
            .AsNoTracking()
            .Where(product => product.AccountId == accountId)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var ids = rows.Select(row => row.Id).ToList();
        var variants = await context.CatalogueVariants
            .AsNoTracking()
            .Where(variant => ids.Contains(variant.ProductId))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return [.. rows.Select(row => ToProduct(row, [.. variants.Where(variant => variant.ProductId == row.Id).Select(variant => variant.Name)]))];
    }

    public Task SaveOfferAsync(SupplierOffer offer, CancellationToken cancellationToken) =>
        UpsertAsync(offer, productId: null, cancellationToken);

    /// <summary>
    /// The same upsert, with the product it prices set on the row. A new offer comes through here or through the batch, so no
    /// write in the product can leave an offer with no product behind it.
    /// </summary>
    public Task SaveOfferForProductAsync(string accountId, string productId, SupplierOffer offer, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(accountId);
        ArgumentException.ThrowIfNullOrWhiteSpace(productId);
        ArgumentNullException.ThrowIfNull(offer);

        if (!string.Equals(offer.AccountId, accountId, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("this offer belongs to another account");
        }

        return UpsertAsync(offer, productId, cancellationToken);
    }

    private async Task UpsertAsync(SupplierOffer offer, string? productId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(offer);

        await using var context = _contexts();
        var row = await context.Offers
            .FirstOrDefaultAsync(existing => existing.Id == offer.OfferId, cancellationToken)
            .ConfigureAwait(false);

        if (row is null)
        {
            row = new OfferRow { Id = offer.OfferId, AccountId = offer.AccountId, SupplierId = offer.SupplierId };
            context.Offers.Add(row);
        }
        else if (!string.Equals(row.AccountId, offer.AccountId, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("this offer belongs to another account");
        }

        row.SupplierId = offer.SupplierId;
        row.SourceSku = offer.SourceSku;
        row.VariantName = offer.VariantName;
        row.SaleUnit = offer.SaleUnit;
        row.UnitsPerCarton = offer.UnitsPerCarton;
        row.MinimumOrderQuantity = offer.MinimumOrderQuantity;
        row.MinimumOrderSource = offer.MinimumOrderSource;
        row.StockState = offer.StockState;
        row.StockQuantity = offer.StockQuantity;
        row.SourceUpdatedAt = offer.SourceUpdatedAt;

        // Only set when a product was given: the append-price path re-saves a row and must not clear the link it already has.
        if (productId is not null)
        {
            row.ProductId = productId;
        }

        var stored = await context.OfferPriceRevisions
            .Where(revision => revision.OfferId == offer.OfferId)
            .Select(revision => revision.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        foreach (var revision in offer.Prices.Where(revision => !stored.Contains(revision.RevisionId)))
        {
            context.OfferPriceRevisions.Add(new OfferPriceRevisionRow
            {
                Id = revision.RevisionId,
                OfferId = offer.OfferId,
                EffectiveAt = revision.EffectiveAt,
                ObservedAt = revision.ObservedAt,
                Source = revision.Source,
                SourceReference = revision.SourceReference,
            });

            foreach (var tier in revision.Tiers)
            {
                context.OfferPriceTiers.Add(new OfferPriceTierRow
                {
                    Id = Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture),
                    RevisionId = revision.RevisionId,
                    Kind = tier.Kind,
                    Amount = tier.Price.Amount,
                    Currency = tier.Price.Currency,
                    MinimumQuantity = tier.MinimumQuantity,
                    MaximumQuantity = tier.MaximumQuantity,
                    Audience = tier.Audience,
                    SaleUnit = tier.SaleUnit,
                    Calculated = tier.Calculated,
                });
            }
        }

        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        await RecordFreshnessAsync(offer, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Records how fresh each field of a saved offer is, under the offer's own id - the id <see cref="FindOfferAsync"/> and the
    /// offers API use, so a caller can actually reach what was written. Which fields count as stated, and when each was
    /// observed, is <see cref="OfferFieldReadings.Of"/>; this method only writes them.
    /// </summary>
    private async Task RecordFreshnessAsync(SupplierOffer offer, CancellationToken cancellationToken)
    {
        foreach (var reading in OfferFieldReadings.Of(offer, _clock.GetUtcNow()))
        {
            await _freshness.RecordAsync(reading, cancellationToken).ConfigureAwait(false);
        }
    }

    public async Task<SupplierOffer?> FindOfferAsync(string accountId, string offerId, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(accountId);

        await using var context = _contexts();
        var row = await context.Offers
            .AsNoTracking()
            .FirstOrDefaultAsync(offer => offer.Id == offerId && offer.AccountId == accountId, cancellationToken)
            .ConfigureAwait(false);

        if (row is null)
        {
            return null;
        }

        var revisions = await RevisionsAsync(context, [row.Id], cancellationToken).ConfigureAwait(false);
        return ToOffer(row, [.. revisions.Select(revision => revision.Revision)]);
    }

    public async Task<OfferSearchResult> SearchAsync(string accountId, OfferSearch search, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(accountId);
        ArgumentNullException.ThrowIfNull(search);

        var cap = search.BoundedCap;
        await using var context = _contexts();

        // The account is the first condition, not a filter someone can forget: nothing here can reach another account's rows.
        var offers = context.Offers.AsNoTracking().Where(offer => offer.AccountId == accountId);

        // Hiding is a control somebody applied, and it reaches every read that exposes an offer: a supplier the directory
        // records as anything but visible is out of the answer and out of both counts beside it, so the results page, the
        // counts it prints and the package the publish route builds from this same query all leave the same rows out. This
        // is `SupplierExposure.Withdrawn`, written here as the comparison it makes because a query cannot call it. A supplier
        // with no profile row has never been hidden, so a catalogue imported before the directory existed keeps working.
        var withdrawn = context.SupplierProfiles
            .AsNoTracking()
            .Where(profile => profile.Visibility != SupplierVisibility.Visible)
            .Select(profile => profile.SupplierId);

        offers = offers.Where(offer => !withdrawn.Contains(offer.SupplierId));

        if (!string.IsNullOrWhiteSpace(search.SupplierId))
        {
            var supplier = search.SupplierId.Trim();
            offers = offers.Where(offer => offer.SupplierId == supplier);
        }

        if (!string.IsNullOrWhiteSpace(search.Sku))
        {
            var sku = search.Sku.Trim();
            offers = offers.Where(offer => offer.SourceSku != null && offer.SourceSku.Contains(sku));
        }

        if (!string.IsNullOrWhiteSpace(search.Unit))
        {
            var unit = search.Unit.Trim();
            offers = offers.Where(offer => offer.SaleUnit != null && offer.SaleUnit.Contains(unit));
        }

        // The name and the category belong to the product, so the narrowing happens where they live rather than on a join that
        // would have to be repeated for each of them.
        if (!string.IsNullOrWhiteSpace(search.Name) || !string.IsNullOrWhiteSpace(search.Category))
        {
            var name = search.Name?.Trim();
            var category = search.Category?.Trim();

            var products = context.CatalogueProducts.AsNoTracking().Where(product => product.AccountId == accountId);
            if (!string.IsNullOrWhiteSpace(name))
            {
                products = products.Where(product => product.Title != null && product.Title.Contains(name));
            }

            if (!string.IsNullOrWhiteSpace(category))
            {
                products = products.Where(product =>
                    (product.ApprovedCategory ?? product.SourceCategory) == category);
            }

            offers = offers.Where(offer => offer.ProductId != null && products.Any(product => product.Id == offer.ProductId));
        }

        // A price filter asks whether the offer has a price in the range at all, in any of its revisions: "cheaper than" is a
        // question about the offer, not about which revision happened to be newest.
        if (search.MinPrice is not null || search.MaxPrice is not null)
        {
            var min = search.MinPrice;
            var max = search.MaxPrice;
            offers = offers.Where(offer => context.OfferPriceRevisions.Any(revision =>
                revision.OfferId == offer.Id
                && context.OfferPriceTiers.Any(tier =>
                    tier.RevisionId == revision.Id
                    && (min == null || tier.Amount >= min)
                    && (max == null || tier.Amount <= max))));
        }

        // One row more than the page: that is how "there is more" is known without counting the whole table.
        var page = await offers
            .OrderBy(offer => offer.SourceSku ?? offer.Id)
            .Take(cap + 1)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var more = page.Count > cap;
        if (more)
        {
            page = [.. page.Take(cap)];
        }

        if (page.Count == 0)
        {
            var orphans = await context.Offers
                .AsNoTracking()
                .Where(offer => offer.AccountId == accountId && !withdrawn.Contains(offer.SupplierId))
                .CountAsync(offer => offer.ProductId == null, cancellationToken)
                .ConfigureAwait(false);

            return new OfferSearchResult([], false, cap, orphans);
        }

        var rows = await RowsForAsync(context, page, cancellationToken).ConfigureAwait(false);

        // Counted over the whole account, not over the page: the point is what the filters cannot see, and that is a fact
        // about the catalogue rather than about the rows that happened to come back. A row whose supplier somebody hid is
        // not one of the rows the filters could not see; it is out of the catalogue, the same way it is out of the answer.
        var unlinked = await context.Offers
            .AsNoTracking()
            .Where(offer => offer.AccountId == accountId && !withdrawn.Contains(offer.SupplierId))
            .CountAsync(offer => offer.ProductId == null, cancellationToken)
            .ConfigureAwait(false);

        return new OfferSearchResult(rows, more, cap, unlinked);
    }

    /// <summary>
    /// The comparison: the same row the results screen shows, for the ids the person picked, in their order. The account is
    /// the first condition here too, so an id belonging to another account is not found rather than refused - the answer
    /// must not say whether someone else has that row.
    /// </summary>
    public async Task<IReadOnlyList<OfferSearchRow>> CompareAsync(string accountId, IReadOnlyList<string> offerIds, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(accountId);
        ArgumentNullException.ThrowIfNull(offerIds);

        if (offerIds.Count == 0)
        {
            return [];
        }

        var wanted = offerIds.Distinct(StringComparer.Ordinal).ToList();
        await using var context = _contexts();

        var owned = await context.Offers
            .AsNoTracking()
            .Where(offer => offer.AccountId == accountId && wanted.Contains(offer.Id))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var rows = await RowsForAsync(context, owned, cancellationToken).ConfigureAwait(false);

        // The person's order is the comparison's order: a column that moves is a column they have to find again.
        var byId = rows.ToDictionary(row => row.OfferId, StringComparer.Ordinal);
        return [.. wanted.Where(byId.ContainsKey).Select(id => byId[id])];
    }

    /// <summary>
    /// One row shape for both the results page and the comparison, so the two can never disagree about what a row carries:
    /// the numbers, where they were read from, and when.
    /// </summary>
    private static async Task<List<OfferSearchRow>> RowsForAsync(
        SanfBoxDbContext context,
        IReadOnlyList<OfferRow> page,
        CancellationToken cancellationToken)
    {
        if (page.Count == 0)
        {
            return [];
        }

        var ids = page.Select(offer => offer.Id).ToList();
        var revisions = await context.OfferPriceRevisions.AsNoTracking()
            .Where(revision => ids.Contains(revision.OfferId))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        // The reading a row shows is the newest one: when it was observed, and what it pointed at.
        var latest = revisions
            .GroupBy(revision => revision.OfferId)
            .ToDictionary(group => group.Key, group => group.OrderByDescending(revision => revision.ObservedAt).First());

        var revisionIds = latest.Values.Select(revision => revision.Id).ToList();
        var tiers = await context.OfferPriceTiers.AsNoTracking()
            .Where(tier => revisionIds.Contains(tier.RevisionId))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var productIds = page.Where(offer => offer.ProductId != null).Select(offer => offer.ProductId!).Distinct().ToList();
        // The supplier's name, read once for the page rather than per row: a results screen that prints an id where a
        // merchant expects a name is showing its plumbing.
        var supplierIds = page.Select(offer => offer.SupplierId).Distinct().ToList();
        var supplierTitles = await context.Suppliers.AsNoTracking()
            .Where(supplier => supplierIds.Contains(supplier.Id))
            .ToDictionaryAsync(supplier => supplier.Id, supplier => supplier.Title, cancellationToken)
            .ConfigureAwait(false);

        var productsById = await context.CatalogueProducts.AsNoTracking()
            .Where(product => productIds.Contains(product.Id))
            .ToDictionaryAsync(product => product.Id, cancellationToken)
            .ConfigureAwait(false);

        var rows = new List<OfferSearchRow>(page.Count);
        foreach (var offer in page)
        {
            latest.TryGetValue(offer.Id, out var reading);
            var price = reading is null
                ? null
                : tiers
                    .Where(tier => tier.RevisionId == reading.Id)
                    .OrderBy(tier => tier.MinimumQuantity)
                    .FirstOrDefault();

            productsById.TryGetValue(offer.ProductId ?? string.Empty, out var product);

            supplierTitles.TryGetValue(offer.SupplierId, out var supplierTitle);

            rows.Add(new OfferSearchRow(
                offer.Id,
                offer.SupplierId,
                supplierTitle,
                offer.ProductId,
                product?.Title,
                product is null ? null : product.ApprovedCategory ?? product.SourceCategory,
                offer.SourceSku,
                offer.VariantName,
                offer.SaleUnit,
                price?.Amount,
                price?.Currency,
                offer.StockState,
                offer.StockQuantity,
                reading?.ObservedAt,
                reading?.SourceReference));
        }

        return rows;
    }

    public async Task<IReadOnlyList<SupplierOffer>> ListOffersAsync(string accountId, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(accountId);

        await using var context = _contexts();
        var rows = await context.Offers
            .AsNoTracking()
            .Where(offer => offer.AccountId == accountId)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var revisions = await RevisionsAsync(context, [.. rows.Select(row => row.Id)], cancellationToken).ConfigureAwait(false);
        return [.. rows.Select(row => ToOffer(row, [.. revisions.Where(revision => revision.OfferId == row.Id).Select(revision => revision.Revision)]))];
    }

    public async Task<IReadOnlyList<OfferPriceRevision>> RevisionsAsync(string accountId, string offerId, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(accountId);

        await using var context = _contexts();
        // The offer has to belong to the account before its revisions are even asked for.
        var owned = await context.Offers
            .AnyAsync(offer => offer.Id == offerId && offer.AccountId == accountId, cancellationToken)
            .ConfigureAwait(false);

        if (!owned)
        {
            return [];
        }

        var revisions = await RevisionsAsync(context, [offerId], cancellationToken).ConfigureAwait(false);
        return [.. revisions.Select(revision => revision.Revision)];
    }

    public async Task<IReadOnlyList<PriceTier>> TiersAsync(string accountId, string revisionId, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(accountId);

        await using var context = _contexts();
        // The revision is reached through its offer, and the offer has to belong to the account asking.
        var owned = await context.OfferPriceRevisions
            .Where(revision => revision.Id == revisionId)
            .Join(
                context.Offers.Where(offer => offer.AccountId == accountId),
                revision => revision.OfferId,
                offer => offer.Id,
                (revision, offer) => revision.Id)
            .AnyAsync(cancellationToken)
            .ConfigureAwait(false);

        if (!owned)
        {
            return [];
        }

        var tiers = await context.OfferPriceTiers
            .AsNoTracking()
            .Where(tier => tier.RevisionId == revisionId)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return [.. tiers.Select(ToTier)];
    }

    public async Task AddEvidenceAsync(string accountId, string? offerId, string? productId, FieldEvidence evidence, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(accountId);
        ArgumentNullException.ThrowIfNull(evidence);

        await using var context = _contexts();
        context.FieldEvidence.Add(FieldEvidenceRow.From(
            Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture),
            accountId,
            offerId,
            productId,
            evidence));

        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<FieldEvidence>> EvidenceAsync(string accountId, string? offerId, string? productId, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(accountId);

        await using var context = _contexts();
        var rows = await context.FieldEvidence
            .AsNoTracking()
            .Where(row => row.AccountId == accountId
                && (offerId == null || row.OfferId == offerId)
                && (productId == null || row.ProductId == productId))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return [.. rows.Select(row => row.ToEvidence())];
    }

    private static async Task<List<(string OfferId, OfferPriceRevision Revision)>> RevisionsAsync(
        SanfBoxDbContext context,
        IReadOnlyCollection<string> offerIds,
        CancellationToken cancellationToken)
    {
        if (offerIds.Count == 0)
        {
            return [];
        }

        var revisions = await context.OfferPriceRevisions
            .AsNoTracking()
            .Where(revision => offerIds.Contains(revision.OfferId))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var revisionIds = revisions.Select(revision => revision.Id).ToList();
        var tiers = await context.OfferPriceTiers
            .AsNoTracking()
            .Where(tier => revisionIds.Contains(tier.RevisionId))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return
        [
            .. revisions.Select(revision => (revision.OfferId, new OfferPriceRevision(
                revision.Id,
                [.. tiers.Where(tier => tier.RevisionId == revision.Id).Select(ToTier)],
                revision.EffectiveAt,
                revision.ObservedAt,
                revision.Source,
                revision.SourceReference)))
        ];
    }

    private static PriceTier ToTier(OfferPriceTierRow row) =>
        new(row.Kind, row.ToMoney(), row.MinimumQuantity, row.MaximumQuantity, row.Audience, row.SaleUnit, row.Calculated);

    private static SupplierOffer ToOffer(OfferRow row, IReadOnlyList<OfferPriceRevision> revisions) =>
        new(
            row.Id,
            row.AccountId,
            row.SupplierId,
            row.SourceSku,
            row.VariantName,
            row.SaleUnit,
            row.UnitsPerCarton,
            row.MinimumOrderQuantity,
            row.StockState,
            row.StockQuantity,
            revisions,
            row.SourceUpdatedAt,
            row.MinimumOrderSource);

    private static CatalogueProduct ToProduct(CatalogueProductRow row, IReadOnlyList<string> variants) =>
        new(
            row.Id,
            row.AccountId,
            row.IdentityKey,
            row.Title,
            row.TitleInferred,
            row.SourceCategory,
            row.ApprovedCategory,
            variants,
            row.FirstObservedAt);
}
