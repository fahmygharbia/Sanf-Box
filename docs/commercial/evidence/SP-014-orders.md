# SP-014 — the pilot order screen

## What was photographed

The screen at `/admin/orders`, rendered from the built app against a stub that answers the four payloads the screen reads, with the
shapes the real routes send:

- `GET /api/auth/me` → the signed-in owner, so the admin guard lets the screen draw.
- `GET /api/orders` → `{ orders: [...] }` with one confirmed, one placed and one refunded order.
- `GET /api/packages/drafts` → an array with `id`, `version`, `approvedPrice`, `approvedPriceCurrency`, `hasApprovedPrice`.
- `GET /api/packs/recent` → `{ packs: [...] }` with two builds.

Six pictures: 390, 768 and 1440 wide, each in both themes, because the theme is the app's own stored preference
(`localStorage['sanfbox-theme']`) and a pass that only sets the system preference captures dark twice.

| Picture | What it shows |
| --- | --- |
| `orders-admin-390-light.png` | One column, the nav wrapped to three rows, the form stacked, the orders table scrolling sideways with its hint |
| `orders-admin-390-dark.png` | The same in dark |
| `orders-admin-768-light.png` | Two-column form beginning to spread, the table fitting five columns without scrolling |
| `orders-admin-768-dark.png` | The same in dark |
| `orders-admin-1440-light.png` | The shell's wide layout with the nav as a side rail |
| `orders-admin-1440-dark.png` | The same in dark |

## What reading them changed

Two faults were found by looking, not by reading the DOM:

1. **The amounts printed in Latin digits.** `4500 EGP` beside dates that read `١٧ ديسمبر ٨:١٥ م` - one screen, two number systems. The
   amounts now go through the product's own `money()`, which folds the digits to Arabic-Indic and puts the currency beside them, so the
   table reads `٤٥٠٠ ج.م`.
2. **The date column clipped its own text at 1440.** `stamp()` is a day and a clock, and in a sixth column it was cut off mid-word. The date
   moved under the order reference as a second line, which removed a column and made the whole row readable at 768 as well.

3. **The wordmark was a broken image on every screen with a path.** The lockup source was relative, so it resolved against the route -
   `/sanfbox-lockup-bar-28.svg` at `/` and `/admin/sanfbox-lockup-bar-28.svg` everywhere else, which 404s. It is root-absolute now, and the
   capture job fails on the request rather than on the pixels: `capture.mjs` records every image response that is 4xx or that fails, and
   refuses the route with the URLs named.
4. **The amount was clipped at 390.** The row read `٤٥,٠` where the value is `٤٥٠٠` - a cut-off number is a wrong number, and on a phone it
   reads as forty-five. A minimum width did not survive the table's own layout, so the amount moved under the order reference, beside the
   date, where nothing can clip it. The scroll hint stays.

A third thing was checked and left alone: the `حدّث` button's label renders thin at small sizes. It is the same button and the same word the
jobs screen uses, so it is not this screen's defect to change.

## What this does not prove

- The screen has not been driven against the real API. The stub answers the real shapes, but nothing here shows a placed order arriving
  from `POST /api/orders`, a refusal sentence from the server, or the guard refusing a non-admin.
- Only the default state of the form is photographed: nothing is chosen, nothing is typed, and the `سجّل الطلب` button has not been pressed
  in a picture.
- Focus, hover and error states are unphotographed.
