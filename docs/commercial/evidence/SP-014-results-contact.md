# SP-014 — the results screen's contact panel

## What was photographed

`/results` with a result row's `كلّم المورد` panel open on the first row, at 390, 768 and 1440, in both themes, rendered from the built app
against a stub that answers the payloads the screen reads with the shapes the real routes send: `GET /api/orders`, `GET /api/suppliers`
(an array), `GET /api/suppliers/{id}/contacts` (`{ supplierId, state, readAt, source, contacts: [{ kind, value, link, compose }] }`) and
`GET /api/catalogue/results`.

| Picture | What it shows |
| --- | --- |
| `results-contact-390-light.png` | The panel over a phone-width page, the contacts stacked and the buttons full width |
| `results-contact-390-dark.png` | The same in dark |
| `results-contact-768-light.png` | The tablet width, the panel centred and the table behind it scrolling rather than squeezed |
| `results-contact-768-dark.png` | The same in dark |
| `results-contact-1440-light.png` | The desk layout with the panel over the wide table |
| `results-contact-1440-dark.png` | The same in dark |

## What reading them changed

The first pass showed the results table at 768 squeezed to a letter or two per column: the tablet breakpoint pins every table to 690
pixels, which held for nine columns and did not hold once the contact button made it ten. The table keeps 760 at that breakpoint and its
wrapper scrolls, which is what the wrapper's own hint promises. The panel itself needed no change: the kind words come from
`contact-words.ts` and print in Arabic, the amounts stay whole, and the page does not shift sideways.

## What is not proven here

The panel drafts a message and opens a channel; it sends nothing, so there is no delivery to show. A contact's `compose` address is used
when the payload carries one and the plain `link` otherwise, and the stub answers both shapes, but only the payload shapes are exercised
here — the real supplier page's addresses have not been seen.
