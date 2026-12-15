# Secrets the tool needs

Nothing here belongs in the repository. **The two `appsettings.json` files are tracked in git**
(`src/SanfBox.Api/appsettings.json` and `src/SanfBox.Cli/appsettings.json`), so a value written into
one of them is a value committed. They hold ordinary settings only; never put a connection string, a
master key, a provider key or an email password in them.

Fill the secrets in one of these two ways instead.

## 1. User secrets (recommended, kept outside the repository)

Both hosts have a user-secrets id, so the same command shape works for either:

```
dotnet user-secrets set "ConnectionStrings:SanfBox" "Server=localhost;Database=SanfBox;User Id=sa;Password=your-password;TrustServerCertificate=True" --project src/SanfBox.Api
dotnet user-secrets set "Security:MasterKey" "<base64 of exactly 32 bytes>" --project src/SanfBox.Api
dotnet user-secrets set "Accounts:OwnerEmail" "you@example.com" --project src/SanfBox.Api
dotnet user-secrets set "Vision:GeminiApiKey" "AIza..." --project src/SanfBox.Api
dotnet user-secrets set "Vision:CloudflareAccountId" "0123456789abcdef0123456789abcdef" --project src/SanfBox.Api
dotnet user-secrets set "Vision:CloudflareApiToken" "..." --project src/SanfBox.Api
```

For a command-line run, repeat with `--project src/SanfBox.Cli`.

Make a master key with `openssl rand -base64 32`, or on Windows PowerShell:

```
[Convert]::ToBase64String((1..32 | ForEach-Object { Get-Random -Maximum 256 }))
```

## 2. Environment variables

ASP.NET Core reads `Section__Key` from the environment, so the same values can be set there. The
connection string also has its own variable, `SANF_DB_CONNECTION`, which the API reads as a fallback:

```
setx SANF_DB_CONNECTION "Server=localhost;Database=SanfBox;User Id=sa;Password=your-password;TrustServerCertificate=True"
setx Security__MasterKey "<base64 of exactly 32 bytes>"
setx Accounts__OwnerEmail "you@example.com"
```

## The settings

| Setting | Required | Shape |
|---|---|---|
| `ConnectionStrings:SanfBox` | yes | SQL Server: `Server=host;Database=SanfBox;User Id=sa;Password=...;TrustServerCertificate=True`. PostgreSQL: `Host=localhost;Database=sanfbox;Username=postgres;Password=...`, but the API wires the SQL Server context only. |
| `Security:MasterKey` | yes | base64 of exactly 32 random bytes. It encrypts provider credentials and is never written to the database. |
| `Accounts:OwnerEmail` | yes | The one email that signs in as the owner. With none, the API refuses every `/api` route but `/api/health`. |
| `Accounts:ResetLinkBase` | for reset emails | The screen's own address, e.g. `https://app.example.com/reset`. Defaults to `http://localhost:4200/reset`, the dev server. The API has no reset page of its own. |
| `Vision:GeminiApiKey` | for vision | Google AI Studio key, starts with `AIza` |
| `Vision:CloudflareAccountId` | for the fallback | 32 hex characters |
| `Vision:CloudflareApiToken` | for the fallback | Cloudflare API token, 40 characters |

Provider keys can also be entered on the admin screen once the database is configured; what is stored
there is encrypted and used first, with these values as the fallback.

## Check what is present

```
dotnet run --project src/SanfBox.Cli -- --check-secrets
```

One line per setting: `set` or `not set`, whether it is required, and what is wrong when a value is
present but the wrong shape (for example a master key that decodes to 16 bytes). It never prints a
value.
