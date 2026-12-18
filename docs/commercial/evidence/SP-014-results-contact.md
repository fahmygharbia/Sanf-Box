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

## What the tablet gives up

The row gained a third thing to hold - the contact button - and at 768 the cell had 145 pixels for a name and two buttons. Three
shrinkable items in that width, in a cell whose text may break anywhere, collapsed to one glyph each: the name and both buttons
rendered one letter per line. The cell measured 145 the whole time, so a width read of the table could not see it; the picture could.

Widening the table did not settle it either, and each attempt moved the break along: the stock first ("مش / معرو / ف"), then the
reading date, then the supplier id. So between 601 and 900 pixels the results table keeps the five columns a price comparison is made
of - pick, product, supplier, price, stock - and the code, the unit, the reading date and the source step out. The phone keeps all
nine and scrolls sideways with the wrapper's own hint, because a column dropped on a phone is a column nobody can reach.

Measured after the change, each from the same page load as its picture: 768 table 702 in a 702 wrapper, scrollWidth 702; 390 table
760 in a 324 wrapper that scrolls; 1440 all nine columns with the source still a link.

## What is not proven here

The panel drafts a message and opens a channel; it sends nothing, so there is no delivery to show. A contact's `compose` address is used
when the payload carries one and the plain `link` otherwise, and the stub answers both shapes, but only the payload shapes are exercised
here — the real supplier page's addresses have not been seen.
