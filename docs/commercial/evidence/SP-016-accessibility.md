# SP-016: the accessibility pass

Four checks over the screens the trial exposes: accessible names, focus visibility, contrast, and tab order. Each was measured against the built
app with the capture stub behind it, at 1440 pixels wide, in both themes, on 18 December 2026 at commit 31b620c. The scripts are in `tools/a11y/`
and the numbers below are what they printed.

This is not a conformance audit. It is the four things that would stop a keyboard or screen-reader user doing the job, measured rather than
asserted, on the screens a merchant or an operator actually opens.

## What was measured

**Accessible names.** Every `input`, `select`, `textarea` and `button` that is rendered, on seven screens, in both themes: 0 unnamed. The counts per
screen were 4 to 19 controls. A control counts as named when it has `aria-label`, `aria-labelledby`, a wrapping `<label>`, a `label[for]`, its own
text, or a placeholder, which is the weakest of those and is used only where the field has no visible label.

**Focus visibility.** Each of the first eight focusable elements on every screen was focused and its computed `outline` and `box-shadow` read. No
element was found with neither, in either theme.

**Contrast**, measured against the nearest opaque background rather than the page background, because a card sits on the page and a cell sits on
the card:

| Text | Size | Light | Dark | AA needs |
| --- | --- | --- | --- | --- |
| muted (`--muted`) | 14px | 5.33:1 | 6.86:1 | 4.5:1 |
| hint | 15px | 5.33:1 | 6.86:1 | 4.5:1 |
| table header | 14px | 5.33:1 | 6.86:1 | 4.5:1 |
| table cell | 13-15px | 14.99:1 | 12.86:1 | 4.5:1 |

**Tab order.** Every screen was tabbed through from the top, and each step was compared to the previous one's position. Two shapes of step were
flagged and both are the layout's, not a defect: the sidebar sits before the main content in the document, so focus leaves the last sidebar item and
lands at the top of the card; and the sign-in page focuses its first field on load, so a run that starts there ends at the header's theme toggle and
wraps. On `/results`, a row's action buttons (صورة، كلّم المورد) are tabbed after the product name and before the row's data columns, which matches
the document order and puts a row's actions next to the row's subject.

## The one defect it found, and the fix

Latin runs inside right-to-left tables had no direction of their own. The bidi algorithm decides a run's punctuation placement from the paragraph
direction, so a URL in an RTL cell can render as if it ended somewhere it does not, and a reference with a hyphen can appear reordered.

Fixed at commit 51c03a9: the cache table's handle and URL cells and the orders table's references carry `dir="ltr"`, as the published page's code
column already did. Re-run after the fix: `/admin/cache` and `/admin/orders` report no undirected Latin run, where before they reported
`tarekwholesale`, `https://elmasry-market.example` and three `ORD-` references.

## What this pass does not cover

- **A real screen reader.** Names and ARIA roles were read from the DOM, not from NVDA or VoiceOver. A control can have a name and still be announced
  in an order that confuses, and that is not visible to a script.
- **The zoom and reflow cases.** Everything was measured at 1440 wide. 400% zoom and a 320-pixel viewport are separate checks, and the sweep's
  phone-width captures show layout rather than reflow.
- **Motion, timing and error announcement.** Toasts and inline errors exist on these screens; whether they are announced politely, and whether
  anything moves without a reduced-motion path, was not measured here.
- **The trader workspace's own screens**, which the trial's operator workflow does not reach.

## Reproducing it

```
SANF_CHROME=/usr/bin/google-chrome SANF_PUPPETEER=/path/to/node_modules/puppeteer-core \
  node tools/a11y/a11y.mjs       # names and focus rings
  node tools/a11y/contrast.mjs   # ratios against the real background
  node tools/a11y/ltr.mjs        # Latin runs without a direction
  node tools/a11y/taborder.mjs   # tab order against position
```

Each needs the built app served by the capture stub on port 4400, which is the same rig the captures use.
