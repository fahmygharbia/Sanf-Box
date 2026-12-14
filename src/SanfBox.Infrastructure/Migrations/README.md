# Migrations, one assembly, two providers

The tool stores its packs in SQL Server by default and in PostgreSQL when asked for. Both providers'
migrations live here, in this same assembly, each in its own folder and namespace so a run only ever
picks up its own provider's migrations.

Generate one provider's migration with the provider named after `--`:

```
dotnet ef migrations add <Name> --project src/SanfBox.Infrastructure \
  --output-dir Migrations/SqlServer --namespace SanfBox.Infrastructure.Migrations.SqlServer \
  -- --provider sqlserver

dotnet ef migrations add <Name> --project src/SanfBox.Infrastructure \
  --output-dir Migrations/Postgres --namespace SanfBox.Infrastructure.Migrations.Postgres \
  -- --provider postgres
```

The connection string comes from `SANF_DB_CONNECTION`; a local default is used when it is unset.
Apply with `dotnet ef database update --project src/SanfBox.Infrastructure -- --provider postgres`.
