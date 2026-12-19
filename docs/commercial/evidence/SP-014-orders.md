# SP-014 — the pilot order screen

Status: PARTIAL. This file is the evidence for the row; what it waits on is at the end of it.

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
- Focus and hover states are unphotographed. The filled and error states are photographed now, below.

## The form's filled and error states

The two states this file listed as unphotographed are photographed at 1440 and read before they were kept. **Where the pictures are:**
they are not committed to this repository and they are not in the CI capture sweep - the sweep photographs `/admin/orders` in its
default state only. Both were taken on the execution machine against a stub answering the routes' real shapes (a draft, a recent
pack, and a refusal from `POST /api/orders`), and they are attached to the delivery that recorded them rather than stored here.
That is the honest gap this section leaves: a reader of this file has the description, and the picture lives with the delivery.

**Filled.** A package version chosen, the build it carries chosen, an amount typed. The three fields keep what was typed, the two
selects print the version, the approved price and the build's source, row count and date, and `سجّل الطلب` is enabled. One thing
in the picture is deliberate and belongs to a decision that is not this screen's: the amount field prints Latin digits while every
number around it - the approved price, the row count, the stamp - prints Arabic-Indic. A native number field prints Latin digits in
every browser, and whether that should change is the open question about digits in number fields, not a defect to fix here.

**Error.** The amount cleared to zero and the order submitted: the server's own sentence arrives in the warning panel above the
form, with its retry button, and the form keeps the values it was given so the person corrects one field instead of starting again.
Nothing is claimed about an order that was actually placed - that needs the database job, and the browser walk already drives
placed, confirmed, delivered and spent (`evidence/SP-015-walks.md`).

**A reading that is a finding, not a defect.** The draft selector prints the first eight characters of the draft's id beside its
version, because the drafts route answers a supplier id and no supplier name. It is honest and it is plumbing on an Arabic screen;
the fix is for the drafts route to carry the supplier's title, which is an API change rather than a screen change and is not made
here.

## What this row is waiting on

One answer, and it is the owner's: which of the amounts the pilot order records are fees and which are costs, and whether a refund is a
negative receipt or a separate line. The acceptance line names gross receipts separate from fees, costs and refunds, and nothing computes
that split today. Nothing else in this row is open.


## What the buyer's page can show, field by field

The page is drawn from one answer, `GET /api/orders/page/{token}`, and `RouteShapes.OrderPage` decides what is in it: the
order's reference, its state, the amount and currency, the delivered file's name, whether the file is ready, whether the
download is open, when it was spent, when it closes, and the two configured values - where the money goes and who to ask.

Nothing else travels. There is no supplier name, no cost, no draft or pack identifier, no account, and no internal id of
any kind, so the question "does the buyer see something they should not" is answered by the shape rather than by reading
a picture and hoping the angle was right. A field added to that record is a field a stranger sees, which is why it is one
function and not an anonymous object built at the route.


## The money line, read rather than guessed at

The buyer's page prints `moneyDestination` exactly as the owner configured it, and the hop is short enough to check
end to end: `PilotSettings.FromConfiguration` reads `Pilot:MoneyDestination`, `RouteShapes.OrderPage` puts it in the
answer unchanged, and the screen prints it with `{{ order.moneyDestination }}`. No formatter, no digit conversion, no
template that could drop part of it.

What looked like a lost account was the capture environment's own value: `حساب ٠٠٠١`. Zero in Arabic-Indic numerals is a
dot, so four of them at screen size read as a dash beside the one - a mask that looks like a broken number, which is the
one thing a line about where the money goes must not do. The value is now `حساب ****0001`, which reads as a mask. The
page was never wrong and the fix is in the fixture, not the screen: a real owner's value is his own configuration and
the screen prints whatever he sets.


## The order form's two states, captured

The acceptance line asks for the form's filled and error states, and the sweep had only ever photographed the empty form.
Two capture entries now drive them: `admin-orders-filled` picks the seed's draft, types an amount and a currency, and
photographs the form one click before placing; `admin-orders-refused` places with no amount, waits for the refusal and
photographs that. Neither writes a row, so the pair costs the capture database nothing.

Both were performed against the real page before being written into the pass, and both behave: the filled form shows the
chosen draft with its approved price, `4200` and `EGP`; the refused one shows the warning band with
`الطلب محتاج باقة وسعر وعملة.` and the form still empty. The build select stays on `من غير باك (يتحدد بعدين)` in both,
because a pack exists only after a build and the capture environment builds none - a limitation of the fixture, not of
the form, which accepts an order without a pack and takes the pack later.

Two things the pictures show that are not fixed here. The amount field takes Latin digits while the draft's price beside
it prints Arabic-Indic ones, which is the parked question about number fields and not a decision this file can make. And
the currency field keeps the code the operator typed until it loses focus, where it prints the mark again.
