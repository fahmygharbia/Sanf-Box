# Secrets the tool needs

Nothing here belongs in the repository. Fill it in one of two ways:

## 1. User secrets (recommended, kept outside the repository)

The API and the CLI both have a user-secrets id, so the same commands work for either:

```
dotnet user-secrets set "ConnectionStrings:SanfBox" "Server=localhost;Database=SanfBox;User Id=sa;Password=your-password;TrustServerCertificate=True" --project src/SanfBox.Api
dotnet user-secrets set "Security:MasterKey" "$(openssl rand -base64 32)" --project src/SanfBox.Api
dotnet user-secrets set "Vision:GeminiApiKey" "AIza..." --project src/SanfBox.Api
dotnet user-secrets set "Vision:CloudflareAccountId" "0123456789abcdef0123456789abcdef" --project src/SanfBox.Api
dotnet user-secrets set "Vision:CloudflareApiToken" "..." --project src/SanfBox.Api
```

Repeat with `--project src/SanfBox.Cli` for command-line runs, or use `--project` on whichever host you run.

## 2. appsettings.json beside the host

Copy `appsettings.example.json` to `src/SanfBox.Api/appsettings.json` (and the same for `src/SanfBox.Cli`), then fill the values. Both files are gitignored. The `_notes` block explains each setting and can be deleted.

## The settings

| Setting | Required | Shape |
|---|---|---|
| `ConnectionStrings:SanfBox` | yes | SQL Server: `Server=host;Database=SanfBox;User Id=sa;Password=...;TrustServerCertificate=True`. PostgreSQL: `Host=localhost;Database=sanfbox;Username=postgres;Password=...` |
| `Security:MasterKey` | yes | base64 of exactly 32 random bytes. `openssl rand -base64 32`. It encrypts provider credentials and is never written to the database. |
| `Vision:GeminiApiKey` | for vision | Google AI Studio key, starts with `AIza` |
| `Vision:CloudflareAccountId` | for the fallback | 32 hex characters |
| `Vision:CloudflareApiToken` | for the fallback | Cloudflare API token, 40 characters |

Provider keys can also be entered on the admin screen once the database is configured; what is stored there is encrypted and used first, with these values as the fallback.

## Check what is present

```
dotnet run --project src/SanfBox.Cli -- --check-secrets
```

One line per setting: `set` or `not set`, whether it is required, and what is wrong when a value is present but the wrong shape (for example a master key that decodes to 16 bytes). It never prints a value.
