# Sanf Box

Turns a public Telegram channel into a supplier pack: one row per product, with the picture, the name,
the code, the prices and how many pieces fit in a carton, exported as a designed `.docx` and `.pdf`,
Arabic right to left.

The channel is read through its public preview (`t.me/s/<handle>`), so no Telegram account and no login
are involved. A private channel has no preview and is reported as private rather than as an error.

## Where this is

Milestone one. The command line path runs end to end: a channel handle in, a pack out. There is no
database and no web screen yet.

The solution and the projects are still named `SupplierPack`. Renaming them to `SanfBox` is a separate,
deliberate step, so nothing here assumes the new name yet.

## Run it

You need three things installed:

1. **.NET 10 SDK** (`dotnet --version` should print `10.0.4xx`).
2. **Tesseract** on `PATH`, with the English and Arabic traineddata (`eng`, `ara`). On Windows the
   installer from UB Mannheim ships both; on Debian/Ubuntu, `apt install tesseract-ocr tesseract-ocr-ara`.
3. Nothing else. No database and no API key for this milestone.

Then, from the repository root:

```bash
dotnet run --project src/SupplierPack.Api -- --channel kidsworldstore --out ./out --days 365
```

`--channel` takes what a person types: `kidsworldstore`, `@kidsworldstore`, `t.me/kidsworldstore` or
`https://t.me/s/kidsworldstore`. `--days` is the history window (365 by default) and `--max-posts` caps
the posts read. The command writes `out/pack.docx` and `out/pack.pdf` and prints one summary line.

Reading pictures is the slow part: about one second per picture, so a year of a busy channel is a
several-minute run.

### The HTTP routes

Run without `--channel` and the same executable starts a small HTTP surface:

| Route | What it does |
| --- | --- |
| `GET /api/health` | answers `{"status":"ok"}` |
| `POST /api/packs` | body `{"channel":"kidsworldstore","days":365}` builds a pack and returns a summary |
| `GET /api/packs/{id}/pack.docx` | that pack as a Word document |
| `GET /api/packs/{id}/pack.pdf` | that pack as a PDF |

Packs live in the process's memory, so a restart forgets them. These routes are the seam a screen and a
database will attach to later; neither exists yet.

## What it produces

A cover page with the supplier's name and contacts taken from the channel bio, then one table row per
product: picture, name, code, category, unit price, carton price, pieces per carton, availability,
source link and a status.

The same eleven columns are used for every source, and a field a platform does not publish is printed
as `—`, never as zero. Every row links to its own post, and the picture links there too.

Three rules the pack is built on, each of them measured on real channels rather than assumed:

- **A price only ever comes from the post's text.** A number printed on a product picture was never
  once the price in 44 checked posts; it is a carton count when the words beside it say so, and it is
  left for a person otherwise.
- **Names read off a picture are accepted only if they look like product text.** OCR noise is dropped,
  the row keeps its picture and the status says `يحتاج مراجعة`.
- **Duplicates are collapsed by the picture itself**, byte-identical first, then by a 64-bit perceptual
  hash, so a product reposted 98 times is one row.

## Project layout

| Project | What is in it |
| --- | --- |
| `src/SupplierPack.Domain` | the pack, the product, the post, price and deduplication rules. No dependencies |
| `src/SupplierPack.Application` | the build handler and the ports it needs from the outside world |
| `src/SupplierPack.Sources.Abstractions` | the channel source contract and its faults |
| `src/SupplierPack.Sources.Telegram` | the public preview reader and the page parser |
| `src/SupplierPack.Images` | picture fetching, perceptual hash, OCR, the corner stamp |
| `src/SupplierPack.Documents` | the `.docx` and `.pdf` writers, the Arabic font, the pack text |
| `src/SupplierPack.Api` | the entry point: command line, HTTP routes, in-memory pack store |
| `tests/*` | the four test projects listed below |

`SupplierPack.Infrastructure`, the two `Migrations` projects, `SupplierPack.Sources.Testing` and the
`Tests.Architecture` and `Tests.Integration` projects exist with only a project file. They are the
seams for the database milestone and hold no code yet.

## What it does not do yet

- No database and no web screen. This is the command line path end to end.
- Telegram only. Shopify, WooCommerce, Salla, Zid and EasyOrders are planned, not built.
- No vision model: names come from OCR, so a picture with no printed text stays unnamed.
- No stock and no category from Telegram, because the channel does not publish them.
- WhatsApp is shown only where the channel's own bio says WhatsApp; otherwise the number is a plain
  phone link.
- Packs are not kept: the HTTP routes hold them in memory and a restart loses them.

## Tests

```bash
dotnet test SupplierPack.slnx
```

44 tests: the text parser, the duplicate clusterer, contact extraction, the channel handle rules, the
Telegram page parser against a page captured from the live channel, the picture-name plausibility rule,
and both writers (a `.docx` Word can open and a `.pdf` with the Arabic font embedded).

Two projects in the solution hold no tests yet (`Tests.Architecture` and `Tests.Integration`), and the
test runner counts "no tests ran" as a failure, so running the whole solution needs the exit code
ignored:

```bash
dotnet test SupplierPack.slnx -- --ignore-exit-code 8
```

CI passes that flag and then requires at least 44 tests to have run, so an empty project cannot hide a
suite that went missing.

Formatting is checked with `dotnet format SupplierPack.slnx --verify-no-changes`.

## Checks

Every push and pull request runs the same jobs. A check that fails fails the run; there are no advisory
steps yet.

| Check | What it holds |
| --- | --- |
| Build | `dotnet build -c Release` with warnings as errors, so an analyzer finding fails |
| Formatting | `dotnet format --verify-no-changes` |
| Tests | 44 tests, and the run fails if fewer than 44 ran |
| Vulnerable packages | `NuGetAudit` over direct and transitive packages, during restore |
| gitleaks | committed secrets, with gitleaks' own rules and no allowlist |
| trivy | known vulnerabilities, secrets and misconfiguration at HIGH and CRITICAL |
| CodeQL | C# analysis, uploaded to the repository's code scanning |

All of it runs on stock GitHub-hosted runners, every tool is free for a public repository, and no
repository secret is needed. No step talks to Telegram, so the suite never depends on a live channel.
