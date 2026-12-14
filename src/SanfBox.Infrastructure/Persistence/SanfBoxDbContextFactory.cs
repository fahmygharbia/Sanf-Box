using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace SanfBox.Infrastructure.Persistence;

/// <summary>
/// How the migration tools reach each engine's context. One project holds both, so the provider is
/// named on the command line and each engine keeps its own context type, which is what lets EF tell
/// one engine's migrations from the other's:
/// <code>
/// dotnet ef migrations add InitialCreate --context SqlServerSanfBoxDbContext --output-dir Migrations/SqlServer --namespace SanfBox.Infrastructure.Migrations.SqlServer -- --provider sqlserver
/// dotnet ef migrations add InitialCreate --context PostgresSanfBoxDbContext  --output-dir Migrations/Postgres  --namespace SanfBox.Infrastructure.Migrations.Postgres  -- --provider postgres
/// </code>
/// </summary>
public sealed class SqlServerSanfBoxDbContextFactory : IDesignTimeDbContextFactory<SqlServerSanfBoxDbContext>
{
    public SqlServerSanfBoxDbContext CreateDbContext(string[] args)
    {
        var connection = Environment.GetEnvironmentVariable("SANF_DB_CONNECTION")
            ?? "Server=localhost;Database=SanfBox;Trusted_Connection=False;User Id=sa;Password=Your_password123;TrustServerCertificate=True";
        var migrations = typeof(SqlServerSanfBoxDbContext).Assembly.FullName!;

        return new SqlServerSanfBoxDbContext(
            new DbContextOptionsBuilder<SqlServerSanfBoxDbContext>()
                .UseSqlServer(connection, options => options.MigrationsAssembly(migrations))
                .Options);
    }
}

public sealed class PostgresSanfBoxDbContextFactory : IDesignTimeDbContextFactory<PostgresSanfBoxDbContext>
{
    public PostgresSanfBoxDbContext CreateDbContext(string[] args)
    {
        var connection = Environment.GetEnvironmentVariable("SANF_DB_CONNECTION")
            ?? "Host=localhost;Database=sanfbox;Username=postgres;Password=postgres";
        var migrations = typeof(PostgresSanfBoxDbContext).Assembly.FullName!;

        return new PostgresSanfBoxDbContext(
            new DbContextOptionsBuilder<PostgresSanfBoxDbContext>()
                .UseNpgsql(connection, options => options.MigrationsAssembly(migrations))
                .Options);
    }
}
