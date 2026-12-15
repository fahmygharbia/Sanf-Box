# Sanf Box

Turns a public Telegram channel into a supplier pack: one row per product, with the picture, the name,
the code, the prices and how many pieces fit in a carton, exported as a designed `.docx` and `.pdf`,
Arabic right to left.

The channel is read through its public preview (`t.me/s/<handle>`), so no Telegram account and no login
are involved. A private channel has no preview and is reported as private rather than as an error.

## Run the screen

The screen is an Angular 20 app in `frontend/`. Build it once, then the API serves the built files:

```
cd frontend
npm ci
npm run build
cd ..
dotnet run --project src/SanfBox.Api --urls http://127.0.0.1:5210
```

Then open http://127.0.0.1:5210. Type a channel handle, choose how many days back to read, press
«استخرج المنتجات», and download the Word and PDF files from the page. The screen is Arabic right to left,
with a dark and a light theme, and it is laid out for a phone first.

To work on the screen itself, run the API and the dev server side by side; `proxy.conf.json` sends
`/api` calls to the API on port 5210:

```
dotnet run --project src/SanfBox.Api --urls http://127.0.0.1:5210
cd frontend && npm start
```

If `frontend/dist/web/browser` is missing, the API falls back to serving the `frontend/` folder as it is.

The command line is a separate host for the same work:

```
dotnet run --project src/SanfBox.Cli -- --channel kidsworldstore --out ./out --days 365
```

## Run it

You need three things installed:

1. **.NET 10 SDK** (`dotnet --version` should print `10.0.4xx`).
2. **Tesseract** on `PATH`, with the English and Arabic traineddata (`eng`, `ara`). On Windows the
   installer from UB Mannheim ships both; on Debian/Ubuntu, `apt install tesseract-ocr tesseract-ocr-ara`.
3. Nothing else. No database and no API key for this milestone.

Then, from the repository root:

```bash
dotnet run --project src/SanfBox.Cli -- --channel kidsworldstore --out ./out --days 365
```

`--channel` takes what a person types: `kidsworldstore`, `@kidsworldstore`, `t.me/kidsworldstore` or
`https://t.me/s/kidsworldstore`. `--days` is the history window (365 by default) and `--max-posts` caps
the posts read. The command writes `out/pack.docx` and `out/pack.pdf` and prints one summary line.

Reading pictures is the slow part: about one second per picture, so a year of a busy channel is a
several-minute run.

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

## What it does not do yet

- No database and no web screen. This is the command line path end to end.
- Telegram only. Shopify, WooCommerce, Salla, Zid and EasyOrders are planned, not built.
- No vision model: names come from OCR, so a picture with no printed text stays unnamed.
- No stock and no category from Telegram, because the channel does not publish them.
- WhatsApp is shown only where the channel's own bio says WhatsApp; otherwise the number is a plain
  phone link.

## Tests

```bash
dotnet test SanfBox.slnx
```

44 tests: the text parser, the duplicate clusterer, contact extraction, the channel handle rules, the
Telegram page parser against a page captured from the live channel, the picture-name plausibility rule,
and both writers (a `.docx` Word can open and a `.pdf` with the Arabic font embedded).
