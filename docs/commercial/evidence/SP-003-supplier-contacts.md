# SP-003 — the supplier's business contacts on the operator's screen

## What was photographed

`/admin/suppliers` with the contacts panel open on the first supplier, at 390, 768 and 1440, in both themes, rendered from the built app
against a stub that answers the two payloads the screen reads with the shapes the real routes send: `GET /api/suppliers` (an array) and
`GET /api/suppliers/{id}/contacts` (`{ supplierId, state, readAt, source, contacts: [{ kind, value, link, compose }] }`), plus the
`never-read` answer for the second supplier.

| Picture | What it shows |
| --- | --- |
| `suppliers-contacts-390-light.png` | One column, the panel filling the width, each contact wrapping to its own row |
| `suppliers-contacts-390-dark.png` | The same in dark |
| `suppliers-contacts-768-light.png` | The panel at the tablet width |
| `suppliers-contacts-768-dark.png` | The same in dark |
| `suppliers-contacts-1440-light.png` | The shell's wide layout with the panel centred |
| `suppliers-contacts-1440-dark.png` | The same in dark |

## What reading them changed

The first pass photographed a page that had been pushed sideways: the contact rows could not wrap, so a phone number and a handle in
`dir="ltr"` widened the modal past the viewport and the whole RTL page shifted. The rows now wrap, the value takes the remaining width and
breaks anywhere, and the page stays inside its own width at 390. That was found by looking, and it is the second time tonight that a
picture caught something no DOM read would have.

## The 768 shot that looked like overflow

The first 768 picture showed a blank band on the left, the app shifted right and the panel cut at the viewport edge. Measured in the live
page, nothing overflows: `documentElement.scrollWidth` is 768 inside a 768 viewport, the backdrop spans 0-768 and the panel sits at
124-644. The picture was the capture's fault, not the page's: it was taken with `fullPage: true`, and Chromium shifts and clips a
`position: fixed` backdrop when it captures a page taller than the viewport. The panel shots are now viewport-only, which is what the panel
is for, and every pass measures the page's width before it shoots.

The capture job now fails a route that overflows, naming the element: `capture.mjs` compares `documentElement.scrollWidth` with the
viewport after the route's steps and refuses the picture with the offender's tag and classes.

## A contact recorded by hand

The panel now carries a form above the list - kind, value, record - and each row says where it came from: `من الصفحة` for what a reading
found, `من إيدك` for one somebody recorded. The server validates the value by kind before storing it (`ContactValue.TryNormalise`), so a
number with letters in it or an address without a domain is refused where it is typed.

The store keeps both in one table with a `RecordedBy` column: a reading is replaced by the next reading, and a typed contact survives it -
which is the reason the two are told apart by a column rather than by two tables that could drift. `TypedSupplierContactTests` proves that
on both engines, and that a published contact cannot be removed through the typed route (the next read would put it back).

## What this does not prove

- The panel shows what a supplier's page published; it does not add a contact by hand. An operator-typed contact is a further slice.
- Nothing was driven against the real API: the stub answers the real shapes, but no picture shows a supplier that was read and carried no
  contacts, or a failed read.
- `انسخ الرسالة` was not exercised in a picture; the clipboard path is the browser's, and the copied state is unphotographed.
- Focus and hover states are unphotographed.
