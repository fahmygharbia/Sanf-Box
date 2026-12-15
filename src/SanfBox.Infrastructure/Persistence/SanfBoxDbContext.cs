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

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);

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
