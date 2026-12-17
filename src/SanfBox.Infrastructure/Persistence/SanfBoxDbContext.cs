using Microsoft.EntityFrameworkCore;

namespace SanfBox.Infrastructure.Persistence;

/// <summary>
/// The tool's own store: one model, and one concrete context per engine so each engine keeps its own
/// migrations. SQL Server is the default and PostgreSQL is the alternative; the model is written once
/// here and never twice.
/// </summary>
public abstract class SanfBoxDbContext : DbContext
{
    protected SanfBoxDbContext(DbContextOptions options) : base(options)
    {
    }

    public DbSet<PackRecord> Packs => Set<PackRecord>();

    public DbSet<ProviderCredential> Credentials => Set<ProviderCredential>();

    public DbSet<Account> Accounts => Set<Account>();

    public DbSet<Supplier> Suppliers => Set<Supplier>();

    public DbSet<SupplierTag> SupplierTags => Set<SupplierTag>();

    public DbSet<SupplierProfile> SupplierProfiles => Set<SupplierProfile>();

    public DbSet<SupplierSourceRow> SupplierSources => Set<SupplierSourceRow>();

    public DbSet<SupplierAuditRow> SupplierAudits => Set<SupplierAuditRow>();

    public DbSet<EmailProvider> EmailProviders => Set<EmailProvider>();

    public DbSet<PasswordResetToken> PasswordResetTokens => Set<PasswordResetToken>();

    public DbSet<PackCache> PackCache => Set<PackCache>();

    public DbSet<EmailTemplateRow> EmailTemplates => Set<EmailTemplateRow>();

    public DbSet<OutboundEmailRow> OutboundEmails => Set<OutboundEmailRow>();

    public DbSet<AppSettingsRow> AppSettings => Set<AppSettingsRow>();

    public DbSet<CatalogueProductRow> CatalogueProducts => Set<CatalogueProductRow>();

    public DbSet<CatalogueVariantRow> CatalogueVariants => Set<CatalogueVariantRow>();

    public DbSet<OfferRow> Offers => Set<OfferRow>();

    public DbSet<OfferPriceRevisionRow> OfferPriceRevisions => Set<OfferPriceRevisionRow>();

    public DbSet<OfferPriceTierRow> OfferPriceTiers => Set<OfferPriceTierRow>();

    public DbSet<FieldEvidenceRow> FieldEvidence => Set<FieldEvidenceRow>();

    public DbSet<SupplierContactRow> SupplierContacts => Set<SupplierContactRow>();

    public DbSet<ImportRunRow> ImportRuns => Set<ImportRunRow>();

    public DbSet<ProviderUsageRow> ProviderUsage => Set<ProviderUsageRow>();

    public DbSet<ProviderCallRow> ProviderCalls => Set<ProviderCallRow>();

    public DbSet<OperatorActionRow> OperatorActions => Set<OperatorActionRow>();

    public DbSet<JobRow> Jobs => Set<JobRow>();

    public DbSet<ContentCacheRow> ContentCache => Set<ContentCacheRow>();

    /// <summary>One row per offer and field: the pair is the key, so a field has one state and no row means unknown.</summary>
    public DbSet<OfferFieldFreshnessRow> OfferFieldFreshness => Set<OfferFieldFreshnessRow>();

    public DbSet<ProductPictureRow> ProductPictures => Set<ProductPictureRow>();

    public DbSet<PackageDraftRow> PackageDrafts => Set<PackageDraftRow>();

    public DbSet<PublicationRow> Publications => Set<PublicationRow>();

    public DbSet<PilotOrderRow> PilotOrders => Set<PilotOrderRow>();

    public DbSet<AccountUsageRow> AccountUsage => Set<AccountUsageRow>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);

        ConfigureCatalogue(modelBuilder);

        modelBuilder.Entity<ProviderUsageRow>(usage =>
        {
            usage.ToTable("ProviderUsage");
            usage.HasKey(row => new { row.Provider, row.Day });
            usage.Property(row => row.Provider).HasMaxLength(64);
            usage.Property(row => row.Day).HasMaxLength(10);
        });

        modelBuilder.Entity<ProviderCallRow>(call =>
        {
            call.ToTable("ProviderCalls");
            call.HasKey(row => row.Id);
            call.Property(row => row.Id).HasMaxLength(64);
            call.Property(row => row.Provider).HasMaxLength(64);
            call.Property(row => row.Day).HasMaxLength(10);
            call.Property(row => row.Outcome).HasMaxLength(64);
            call.Property(row => row.Model).HasMaxLength(120);
            call.HasIndex(row => new { row.Provider, row.Day });
        });

        modelBuilder.Entity<OfferFieldFreshnessRow>(freshness =>
        {
            freshness.ToTable("OfferFieldFreshness");
            freshness.HasKey(row => new { row.OfferId, row.Field });
            freshness.Property(row => row.OfferId).HasMaxLength(128);
            freshness.Property(row => row.Field).HasMaxLength(32);
            freshness.HasIndex(row => row.LastCheckedAt);
        });

        modelBuilder.Entity<ContentCacheRow>(entry =>
        {
            entry.ToTable("ContentCache");
            entry.HasKey(row => row.Id);
            entry.Property(row => row.Id).HasMaxLength(64);
            entry.Property(row => row.Kind).HasMaxLength(32);
            entry.Property(row => row.Source).HasMaxLength(200);
            entry.Property(row => row.Account).HasMaxLength(64);
            entry.Property(row => row.ArtifactPath).HasMaxLength(400);
            entry.Property(row => row.Digest).HasMaxLength(64);
            entry.HasIndex(row => new { row.Kind, row.Source });
            entry.HasIndex(row => row.Account);
            entry.HasIndex(row => row.ObservedAt);
        });

        modelBuilder.Entity<JobRow>(job =>
        {
            job.ToTable("Jobs");
            job.HasKey(row => row.Id);
            job.Property(row => row.Id).HasMaxLength(64);
            job.Property(row => row.Kind).HasMaxLength(32);
            job.Property(row => row.Source).HasMaxLength(200);
            job.Property(row => row.Status).HasMaxLength(32);
            job.Property(row => row.LeaseOwner).HasMaxLength(120);
            job.Property(row => row.LastError).HasMaxLength(1000);
            job.HasIndex(row => new { row.Status, row.CreatedAt });
        });

        modelBuilder.Entity<OperatorActionRow>(action =>
        {
            action.ToTable("OperatorActions");
            action.HasKey(row => row.Id);
            action.Property(row => row.Id).HasMaxLength(64);
            action.Property(row => row.RowKey).HasMaxLength(200);
            action.Property(row => row.Kind).HasMaxLength(32);
            action.Property(row => row.Operator).HasMaxLength(160);
            action.Property(row => row.Reason).HasMaxLength(600);
            action.Property(row => row.Field).HasMaxLength(64);
            action.Property(row => row.OldValue).HasMaxLength(400);
            action.Property(row => row.NewValue).HasMaxLength(400);
            action.Property(row => row.Evidence).HasMaxLength(1200);
            action.HasIndex(row => new { row.RowKey, row.At });
        });

        modelBuilder.Entity<PackRecord>(pack =>
        {
            pack.ToTable("Packs");
            pack.HasKey(record => record.Id);
            pack.Property(record => record.Id).HasMaxLength(64);
            pack.Property(record => record.SupplierTitle).HasMaxLength(400);
            pack.Property(record => record.Source).HasMaxLength(400);
            pack.Property(record => record.BuiltAt).IsRequired();
            pack.HasIndex(record => record.BuiltAt);
        });

        modelBuilder.Entity<Account>(account =>
        {
            account.ToTable("Accounts");
            account.HasKey(row => row.Id);
            account.Property(row => row.Id).HasMaxLength(64);
            account.Property(row => row.Email).HasMaxLength(320).IsRequired();
            account.HasIndex(row => row.Email).IsUnique();
            account.Property(row => row.PasswordHash).IsRequired();
            account.Property(row => row.Role).IsRequired();
            account.Property(row => row.Allowance).IsRequired();
            account.Property(row => row.Used).IsRequired();
            account.Property(row => row.IsActive).IsRequired();
            account.Property(row => row.CreatedAt).IsRequired();
            account.Property(row => row.LastSignInAt);
        });

        modelBuilder.Entity<Supplier>(supplier =>
        {
            supplier.ToTable("Suppliers");
            supplier.HasKey(row => row.Id);
            supplier.Property(row => row.Id).HasMaxLength(64);
            supplier.Property(row => row.Kind).IsRequired();
            supplier.Property(row => row.Value).HasMaxLength(400).IsRequired();
            supplier.Property(row => row.Title).HasMaxLength(400).IsRequired();
            supplier.Property(row => row.CreatedAt).IsRequired();
            supplier.Property(row => row.CreatedBy).HasMaxLength(64).IsRequired();
            supplier.HasIndex(row => new { row.Kind, row.Value }).IsUnique();
            supplier.HasMany(row => row.Tags).WithOne().HasForeignKey(tag => tag.SupplierId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<SupplierTag>(tag =>
        {
            tag.ToTable("SupplierTags");
            tag.HasKey(row => new { row.SupplierId, row.Tag });
            tag.Property(row => row.Tag).HasMaxLength(64).IsRequired();
            tag.HasIndex(row => row.Tag);
        });

        // The directory half of a supplier: visibility and filing, one row beside the supplier row.
        modelBuilder.Entity<SupplierProfile>(profile =>
        {
            profile.ToTable("SupplierProfiles");
            profile.HasKey(row => row.SupplierId);
            profile.Property(row => row.SupplierId).HasMaxLength(64);
            profile.Property(row => row.Visibility).IsRequired();
            profile.Property(row => row.Category).HasMaxLength(120);
            profile.Property(row => row.Geography).HasMaxLength(120);
            profile.Property(row => row.UpdatedAt).IsRequired();
            profile.Property(row => row.UpdatedBy).HasMaxLength(64);
            profile.HasIndex(row => row.Visibility);
            profile.HasOne<Supplier>().WithOne().HasForeignKey<SupplierProfile>(row => row.SupplierId).OnDelete(DeleteBehavior.Cascade);
        });

        // Every source of every supplier. The identity key is unique: the same channel typed six ways is one row.
        modelBuilder.Entity<SupplierSourceRow>(source =>
        {
            source.ToTable("SupplierSources");
            source.HasKey(row => row.Id);
            source.Property(row => row.Id).HasMaxLength(64);
            source.Property(row => row.SupplierId).HasMaxLength(64).IsRequired();
            source.Property(row => row.Kind).IsRequired();
            source.Property(row => row.Value).HasMaxLength(400).IsRequired();
            source.Property(row => row.IdentityKey).HasMaxLength(400).IsRequired();
            source.Property(row => row.Status).IsRequired();
            source.Property(row => row.ProposedBy).HasMaxLength(64);
            source.Property(row => row.CreatedAt).IsRequired();
            source.HasIndex(row => row.IdentityKey).IsUnique();
            source.HasIndex(row => row.SupplierId);
            source.HasIndex(row => new { row.Status, row.Kind });
            source.HasOne<Supplier>().WithMany().HasForeignKey(row => row.SupplierId).OnDelete(DeleteBehavior.Cascade);
        });

        // The trail: append-only, one row per change, with the actor and the reason the plan asks for.
        modelBuilder.Entity<SupplierAuditRow>(audit =>
        {
            audit.ToTable("SupplierAudits");
            audit.HasKey(row => row.Id);
            audit.Property(row => row.Id).HasMaxLength(64);
            audit.Property(row => row.SupplierId).HasMaxLength(64).IsRequired();
            audit.Property(row => row.Action).HasMaxLength(64).IsRequired();
            audit.Property(row => row.SourceIdentityKey).HasMaxLength(400);
            audit.Property(row => row.Actor).HasMaxLength(64).IsRequired();
            audit.Property(row => row.Reason).HasMaxLength(400);
            audit.Property(row => row.At).IsRequired();
            audit.HasIndex(row => new { row.SupplierId, row.At });
            audit.HasIndex(row => row.Action);

            // Restrict, not cascade: the trail must outlive the supplier. Deleting a supplier that has history is
            // refused rather than quietly erasing the record of who hid or denied what.
            audit.HasOne<Supplier>().WithMany().HasForeignKey(row => row.SupplierId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<PasswordResetToken>(token =>
        {
            token.ToTable("PasswordResetTokens");
            token.HasKey(row => row.Id);
            token.Property(row => row.Id).HasMaxLength(64);
            token.Property(row => row.AccountId).HasMaxLength(64).IsRequired();
            token.Property(row => row.TokenHash).HasMaxLength(128).IsRequired();
            token.HasIndex(row => row.TokenHash).IsUnique();
            token.HasIndex(row => row.AccountId);
            token.Property(row => row.ExpiresAt).IsRequired();
        });

        modelBuilder.Entity<PackCache>(cached =>
        {
            cached.ToTable("PackCache");
            cached.HasKey(row => row.Id);
            cached.Property(row => row.Id).HasMaxLength(64);
            cached.Property(row => row.Kind).IsRequired();
            cached.Property(row => row.Value).HasMaxLength(400).IsRequired();
            cached.Property(row => row.Signal).HasMaxLength(64);
            cached.Property(row => row.ProductCount).IsRequired();
            cached.Property(row => row.SummaryJson).IsRequired();
            cached.Property(row => row.Docx).IsRequired();
            cached.Property(row => row.Pdf).IsRequired();
            cached.Property(row => row.BuiltAt).IsRequired();
            cached.Property(row => row.AccountId).HasMaxLength(64);
            // One cached pack per account per supplier: a second account building the same supplier gets its own row
            // rather than replacing the first one's.
            cached.HasIndex(row => new { row.AccountId, row.Kind, row.Value }).IsUnique();
        });

        modelBuilder.Entity<EmailProvider>(provider =>
        {
            provider.ToTable("EmailProviders");
            provider.HasKey(row => row.Id);
            provider.Property(row => row.Id).HasMaxLength(64);
            provider.Property(row => row.Kind).IsRequired();
            provider.Property(row => row.Name).HasMaxLength(120).IsRequired();
            provider.HasIndex(row => row.Name).IsUnique();
            provider.Property(row => row.Host).HasMaxLength(255);
            provider.Property(row => row.UserName).HasMaxLength(255);
            provider.Property(row => row.FromAddress).HasMaxLength(320).IsRequired();
            provider.Property(row => row.IsActive).IsRequired();
            provider.Property(row => row.UpdatedAt).IsRequired();
        });

        modelBuilder.Entity<OutboundEmailRow>(email =>
        {
            email.ToTable("OutboundEmails");
            email.HasKey(row => row.Id);
            email.Property(row => row.Id).HasMaxLength(64);
            email.Property(row => row.Recipient).HasMaxLength(320).IsRequired();
            email.Property(row => row.Subject).HasMaxLength(400).IsRequired();
            email.Property(row => row.SentAt).IsRequired();
            email.HasIndex(row => row.SentAt);
        });

        modelBuilder.Entity<AppSettingsRow>(settings =>
        {
            settings.ToTable("AppSettings");
            settings.HasKey(row => row.Name);
            settings.Property(row => row.Name).HasMaxLength(32);
            settings.Property(row => row.TableSampleSize).IsRequired();
            settings.Property(row => row.CountEmptySearches).IsRequired();
            settings.Property(row => row.UpdatedAt).IsRequired();
        });

        modelBuilder.Entity<EmailTemplateRow>(template =>
        {
            template.ToTable("EmailTemplates");
            template.HasKey(row => row.Name);
            template.Property(row => row.Name).HasMaxLength(64);
            template.Property(row => row.Subject).HasMaxLength(400).IsRequired();
            template.Property(row => row.Body).IsRequired();
            template.Property(row => row.ButtonLabel).HasMaxLength(120).IsRequired();
            template.Property(row => row.UpdatedAt).IsRequired();
        });

        modelBuilder.Entity<ProviderCredential>(credential =>
        {
            credential.ToTable("ProviderCredentials");
            credential.HasKey(row => row.Provider);
            credential.Property(row => row.Provider).HasMaxLength(64);
            credential.Property(row => row.CipherText).IsRequired();
            credential.Property(row => row.MaskedTail).HasMaxLength(32).IsRequired();
            credential.Property(row => row.SelectedModel).HasMaxLength(128);
            credential.Property(row => row.UpdatedAt).IsRequired();
        });
    }
    /// <summary>
    /// The catalogue: products, their variants, offers, the price revisions that supersede each other, the tiers
    /// inside a revision, and the evidence for each field. Every row a person may read carries the account that owns
    /// it, so a scoped read is a filter rather than a convention.
    /// </summary>
    private static void ConfigureCatalogue(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<CatalogueProductRow>(product =>
        {
            product.ToTable("CatalogueProducts");
            product.HasKey(row => row.Id);
            product.Property(row => row.Id).HasMaxLength(64);
            product.Property(row => row.AccountId).HasMaxLength(64).IsRequired();
            product.Property(row => row.IdentityKey).HasMaxLength(400).IsRequired();
            product.Property(row => row.Title).HasMaxLength(400);
            product.Property(row => row.SourceCategory).HasMaxLength(200);
            product.Property(row => row.ApprovedCategory).HasMaxLength(200);
            product.Property(row => row.FirstObservedAt).IsRequired();
            product.HasIndex(row => new { row.AccountId, row.IdentityKey }).IsUnique();
        });

        modelBuilder.Entity<ProductPictureRow>(picture =>
        {
            picture.ToTable("ProductPictures");
            picture.HasKey(row => row.Id);
            picture.Property(row => row.Id).HasMaxLength(64);
            picture.Property(row => row.AccountId).HasMaxLength(64).IsRequired();
            picture.Property(row => row.IdentityKey).HasMaxLength(400).IsRequired();
            picture.Property(row => row.SourceUrl).HasMaxLength(2048).IsRequired();
            picture.Property(row => row.StoredPath).HasMaxLength(400).IsRequired();
            picture.Property(row => row.ContentType).HasMaxLength(100).IsRequired();
            picture.Property(row => row.Digest).HasMaxLength(128).IsRequired();
            picture.Property(row => row.ObservedAt).IsRequired();
            picture.Property(row => row.StoredAt).IsRequired();

            // One picture per product, and the account is part of it so the same product id in another account can never be
            // served this row.
            picture.HasIndex(row => new { row.AccountId, row.IdentityKey }).IsUnique();

            // Deleting a product must not remove bytes another product still points at, so the picture's own lookups go through
            // the stored path as well as the product.
            picture.HasIndex(row => row.StoredPath);
        });

        modelBuilder.Entity<AccountUsageRow>(usage =>
        {
            usage.ToTable("AccountUsage");

            // The account and the window together are the key: one row per account per hour, and the increment is a guarded update on it.
            usage.HasKey(row => new { row.AccountId, row.Window });
            usage.Property(row => row.AccountId).HasMaxLength(64);
            usage.Property(row => row.Window).HasMaxLength(64);
        });

        modelBuilder.Entity<PilotOrderRow>(order =>
        {
            order.ToTable("PilotOrders");

            // The reference is the key: a buyer quotes it, an operator looks it up by it, and it is built from the day and the
            // order's place in that day, so it is unique without a second column to enforce it.
            order.HasKey(row => row.Reference);
            order.Property(row => row.Reference).HasMaxLength(32);
            order.Property(row => row.AccountId).HasMaxLength(64).IsRequired();
            order.Property(row => row.DraftId).HasMaxLength(64).IsRequired();
            order.Property(row => row.Currency).HasMaxLength(3).IsRequired();
            order.Property(row => row.State).HasMaxLength(16).IsRequired();
            order.Property(row => row.Amount).HasPrecision(18, 2);
            order.Property(row => row.SettlementAmount).HasPrecision(18, 2);
            order.Property(row => row.RefundAmount).HasPrecision(18, 2);
            order.Property(row => row.SettlementReference).HasMaxLength(128);
            order.Property(row => row.SettlementVerifiedBy).HasMaxLength(128);
            order.Property(row => row.RefundReason).HasMaxLength(512);

            order.Property(row => row.GrantToken).HasMaxLength(64);
            order.Property(row => row.PackId).HasMaxLength(64);
            order.Property(row => row.DeliveredFileName).HasMaxLength(256);
            order.Property(row => row.DeliveredFormat).HasMaxLength(16);

            // An account's own orders, the day count that builds the next reference, and the token a download arrives with.
            order.HasIndex(row => row.AccountId);
            order.HasIndex(row => row.GrantToken);
            order.HasIndex(row => row.PlacedAt);
        });

        modelBuilder.Entity<PublicationRow>(publication =>
        {
            publication.ToTable("Publications");
            publication.HasKey(row => row.Token);
            publication.Property(row => row.Token).HasMaxLength(64);
            publication.Property(row => row.AccountId).HasMaxLength(64).IsRequired();
            publication.Property(row => row.DraftId).HasMaxLength(64).IsRequired();
            publication.Property(row => row.PayloadJson).IsRequired();
            publication.Property(row => row.CodeHash).HasMaxLength(64);

            // A token is the link, so it is unique by being the key; the account index is what unpublishing and listing go through.
            publication.HasIndex(row => row.AccountId);
        });

        modelBuilder.Entity<PackageDraftRow>(draft =>
        {
            draft.ToTable("PackageDrafts");
            draft.HasKey(row => row.Id);
            draft.Property(row => row.Id).HasMaxLength(64);
            draft.Property(row => row.AccountId).HasMaxLength(64).IsRequired();
            draft.Property(row => row.SupplierId).HasMaxLength(64);
            draft.Property(row => row.SupplierKey).HasMaxLength(64).IsRequired();
            draft.Property(row => row.Formats).HasMaxLength(64).IsRequired();
            draft.Property(row => row.ApprovedPrice).HasPrecision(18, 2);
            draft.Property(row => row.ApprovedPriceCurrency).HasMaxLength(3);
            draft.Property(row => row.CreatedAt).IsRequired();

            // A draft is found by its account and its id, and listed newest first for one account; both go through this index.
            draft.HasIndex(row => new { row.AccountId, row.CreatedAt });

            // A version is per account and supplier, so a package that was sent can be pointed at by the number it carried. The
            // database holds that, not the store's read-then-write: two drafts made at once must not both be version one. The key
            // is never null - an every-supplier draft carries a fixed value of its own - because a nullable column would leave
            // SQL Server and Postgres each letting the same version through, and not in the same way as each other.
            draft.HasIndex(row => new { row.AccountId, row.SupplierKey, row.Version }).IsUnique();
        });

        modelBuilder.Entity<CatalogueVariantRow>(variant =>
        {
            variant.ToTable("CatalogueVariants");
            variant.HasKey(row => new { row.ProductId, row.Name });
            variant.Property(row => row.ProductId).HasMaxLength(64);
            variant.Property(row => row.Name).HasMaxLength(200);
            variant.HasOne<CatalogueProductRow>().WithMany().HasForeignKey(row => row.ProductId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<OfferRow>(offer =>
        {
            offer.ToTable("Offers");
            offer.HasKey(row => row.Id);
            offer.Property(row => row.Id).HasMaxLength(64);
            offer.Property(row => row.AccountId).HasMaxLength(64).IsRequired();
            offer.Property(row => row.SupplierId).HasMaxLength(64).IsRequired();
            offer.Property(row => row.ProductId).HasMaxLength(64);
            offer.Property(row => row.SourceSku).HasMaxLength(120);
            offer.Property(row => row.VariantName).HasMaxLength(200);
            offer.Property(row => row.SaleUnit).HasMaxLength(120);
            offer.HasIndex(row => new { row.AccountId, row.SupplierId, row.SourceSku });
            offer.HasIndex(row => new { row.AccountId, row.ProductId });
        });

        modelBuilder.Entity<SupplierContactRow>(contact =>
        {
            contact.ToTable("SupplierContacts");
            contact.HasKey(row => row.Id);
            contact.Property(row => row.Id).HasMaxLength(64);
            contact.Property(row => row.SupplierId).HasMaxLength(64).IsRequired();
            contact.Property(row => row.Kind).HasConversion<string>().HasMaxLength(24).IsRequired();
            contact.Property(row => row.Value).HasMaxLength(200).IsRequired();
            contact.Property(row => row.SourceReference).HasMaxLength(400);

            // One row per contact per supplier: a page that prints the same number twice is one contact, and a reading
            // that replaces the last one cannot leave a duplicate behind.
            contact.HasIndex(row => new { row.SupplierId, row.Kind, row.Value }).IsUnique();
        });

        modelBuilder.Entity<OfferPriceRevisionRow>(revision =>
        {
            revision.ToTable("OfferPriceRevisions");
            revision.HasKey(row => row.Id);
            revision.Property(row => row.Id).HasMaxLength(64);
            revision.Property(row => row.OfferId).HasMaxLength(64).IsRequired();
            revision.Property(row => row.SourceReference).HasMaxLength(400);
            revision.HasIndex(row => new { row.OfferId, row.EffectiveAt });
            revision.HasOne<OfferRow>().WithMany().HasForeignKey(row => row.OfferId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<OfferPriceTierRow>(tier =>
        {
            tier.ToTable("OfferPriceTiers");
            tier.HasKey(row => row.Id);
            tier.Property(row => row.Id).HasMaxLength(64);
            tier.Property(row => row.RevisionId).HasMaxLength(64).IsRequired();
            // Two decimal places in the currency's own minor units: a price is not a float and is never rounded twice.
            tier.Property(row => row.Amount).HasPrecision(18, 2);
            tier.Property(row => row.Currency).HasMaxLength(3);
            tier.Property(row => row.Audience).HasMaxLength(120);
            tier.Property(row => row.SaleUnit).HasMaxLength(120);
            tier.HasIndex(row => row.RevisionId);
            tier.HasOne<OfferPriceRevisionRow>().WithMany().HasForeignKey(row => row.RevisionId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<FieldEvidenceRow>(evidence =>
        {
            evidence.ToTable("FieldEvidence");
            evidence.HasKey(row => row.Id);
            evidence.Property(row => row.Id).HasMaxLength(64);
            evidence.Property(row => row.AccountId).HasMaxLength(64).IsRequired();
            evidence.Property(row => row.OfferId).HasMaxLength(64);
            evidence.Property(row => row.ProductId).HasMaxLength(64);
            evidence.Property(row => row.Field).HasMaxLength(120).IsRequired();
            evidence.Property(row => row.Value).HasMaxLength(400);
            evidence.Property(row => row.Excerpt).HasMaxLength(1000);
            evidence.Property(row => row.Region).HasMaxLength(120);
            evidence.HasIndex(row => new { row.AccountId, row.OfferId });
            evidence.HasIndex(row => new { row.AccountId, row.ProductId });
        });

        modelBuilder.Entity<ImportRunRow>(import =>
        {
            import.ToTable("ImportRuns");
            import.HasKey(row => row.Id);
            import.Property(row => row.Id).HasMaxLength(64);
            import.Property(row => row.AccountId).HasMaxLength(64).IsRequired();
            import.Property(row => row.SupplierId).HasMaxLength(64);
            import.Property(row => row.SupplierScope).HasMaxLength(64).IsRequired();
            import.Property(row => row.FileName).HasMaxLength(400).IsRequired();
            import.Property(row => row.Digest).HasMaxLength(64).IsRequired();
            import.Property(row => row.StoredPath).HasMaxLength(400).IsRequired();

            // The identity is the account, the file's bytes and the supplier it was sent for: the same file for two
            // suppliers is two imports, and two accounts that send the same file keep two records.
            import.HasIndex(row => new { row.AccountId, row.Digest, row.SupplierScope }).IsUnique();
            import.HasIndex(row => new { row.AccountId, row.CreatedAt });
        });
    }
}

/// <summary>The default engine. Its migrations live in Migrations/SqlServer.</summary>
public sealed class SqlServerSanfBoxDbContext : SanfBoxDbContext
{
    public SqlServerSanfBoxDbContext(DbContextOptions<SqlServerSanfBoxDbContext> options) : base(options)
    {
    }
}

/// <summary>The alternative engine. Its migrations live in Migrations/Postgres.</summary>
public sealed class PostgresSanfBoxDbContext : SanfBoxDbContext
{
    public PostgresSanfBoxDbContext(DbContextOptions<PostgresSanfBoxDbContext> options) : base(options)
    {
    }


}
