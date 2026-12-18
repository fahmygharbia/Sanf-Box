# SP-015 captures: one row per picture

The sweep's state lives here and nowhere else. One row per capture: the screen, the width, the theme, whether a picture exists, whether
the capture stub answers the routes that screen reads, whether the picture has been read, and what the read found.

The point is that a picture being read changes one row. The ledger cites the counts at the bottom of this file and carries no sentence of
its own about what has or has not been read; `PILOT-EXECUTION.md` cites this file too. Three times a hand-written sentence in one document
disagreed with the pictures, and each time the sentence was the thing that was wrong.

A read is worth what the stub behind it is worth, so the stub column is not decoration: a picture whose screen reads routes the stub does
not answer is a picture of a loading or empty state, and its read can only ever say something about layout.

## The sweep: four routes, three widths, two themes

These are the twenty-four pictures named `sweep-<route>-<width>-<theme>.png`. Every one was measured before it was shot - the page's
scroll width against the window's, and the count of images that failed to load - and all twenty-four passed both.

| Screen | Width | Theme | Captured | Stub answers its routes | Read | What the read found |
| --- | --- | --- | --- | --- | --- | --- |
| `/login` | 390 | light | yes | yes - `/api/auth/me` | yes | the card fills the width with no sideways shift |
| `/login` | 390 | dark | yes | yes | not recorded | - |
| `/login` | 768 | light | yes | yes | not recorded | - |
| `/login` | 768 | dark | yes | yes | not recorded | - |
| `/login` | 1440 | light | yes | yes | not recorded | - |
| `/login` | 1440 | dark | yes | yes | yes | the card centres itself; the dark theme is the dark palette |
| `/results` | 390 | light | yes | yes - `/api/catalogue/results`, `/api/suppliers` | yes | the filter block and the closed panels hold at this width |
| `/results` | 390 | dark | yes | yes | not recorded | - |
| `/results` | 768 | light | yes | yes | yes | prices printed "576.00 EGP" beside Arabic dates - fixed to `money()` |
| `/results` | 768 | dark | yes | yes | not recorded | - |
| `/results` | 1440 | light | yes | yes | not recorded | - |
| `/results` | 1440 | dark | yes | yes | yes | the table and its panel side by side; no sideways shift |
| `/suppliers` | 390 | light | yes | yes - `/api/suppliers` | yes | the list reads at this width |
| `/suppliers` | 390 | dark | yes | yes | not recorded | - |
| `/suppliers` | 768 | light | yes | yes | not recorded | - |
| `/suppliers` | 768 | dark | yes | yes | not recorded | - |
| `/suppliers` | 1440 | light | yes | yes | not recorded | - |
| `/suppliers` | 1440 | dark | yes | yes | yes | the list and its actions at full width |
| `/admin/suppliers` | 390 | light | yes | yes - `/api/suppliers` | yes | the navigation wraps into a readable grid |
| `/admin/suppliers` | 390 | dark | yes | yes | not recorded | - |
| `/admin/suppliers` | 768 | light | yes | yes | yes | the table ran eighteen pixels wider than its card and its buttons seventy past the cell - fixed |
| `/admin/suppliers` | 768 | dark | yes | yes | not recorded | - |
| `/admin/suppliers` | 1440 | light | yes | yes | yes | a handle printed "@@tarek-wholesale" - the value is written through the canonicaliser now |
| `/admin/suppliers` | 1440 | dark | yes | yes | not recorded | - |

## The admin screens at 1440 light

Eight pictures named `admin-<screen>-1440-light.png`, taken in the same run.

| Screen | Width | Theme | Captured | Stub answers its routes | Read | What the read found |
| --- | --- | --- | --- | --- | --- | --- |
| `/admin/orders` | 1440 | light | yes | yes - `/api/orders`, `/api/packages/drafts`, `/api/packs/recent` | yes | the amount column wraps inside itself ("٤٥٠.٠" then "ج.م"); the date runs to three lines; the currency field prints Latin "EGP"; the lockup sits flush against the right edge |
| `/admin/cache` | 1440 | light | yes | partly - `/api/settings` answered, `/api/cache` not | yes | the save button draws as a green rectangle with no label, and the DOM agrees its text is empty while the source template has one; unexplained until a rebuild and a re-shoot |
| `/admin/jobs` | 1440 | light | yes | yes - `/api/jobs` | yes | badges and counts printed the queue's identifiers with Latin digits - fixed to شغال / خلص / وقف with Arabic-Indic digits; re-shot and read again after the fix |
| `/admin/settings` | 1440 | light | yes | yes - `/api/settings` | yes | labels, both ranges and the three switches draw; the two number fields are empty because the answer was not there when it was shot |
| `/admin/package` | 1440 | light | yes | partly - `/api/packages/drafts` answered, publish routes not | no | - |
| `/admin/access` | 1440 | light | yes | not checked | no | - |
| `/admin/import` | 1440 | light | yes | not checked | no | - |
| `/admin/email` | 1440 | light | yes | not checked | no | - |

## Screens with no capture at all

| Screen | Width | Theme | Captured | Stub answers its routes | Read | What the read found |
| --- | --- | --- | --- | --- | --- | --- |
| `/admin/directory` | any | any | no | - | no | - |
| `/admin/email/template` | any | any | no | - | no | - |
| `/p/{token}` | any | any | no | - | no | - |
| `/o/{token}` | any | any | no | - | no | - |

## The counts, read from the table

- Rows: 36 - twenty-four sweep pictures, eight admin pictures, four screens with no picture.
- Captured: 32. Not captured: 4.
- Read: 13. Not read: 19. Of those not read, fifteen are sweep pictures whose read is not recorded anywhere.

The sweep file's own list names nine pictures as read; the ledger has said at times that all twenty-four were read. Both sentences are
gone. The table records the nine the file names, and the fifteen that no record covers are marked as not recorded rather than as read or
as unread - the difference between those two words is exactly what has been lost three times, and a table that guesses it would lose it
again.
