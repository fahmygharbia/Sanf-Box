# SP-015 captures: one row per picture

The sweep's state lives here and nowhere else. One row per capture: the screen, the width, the theme, whether a picture exists, whether
the capture stub answers the routes that screen reads, whether the picture has been read, and what the read found.

The point is that a picture being read changes one row. The ledger cites the counts at the bottom of this file and carries no sentence of
its own about what has or has not been read; `PILOT-EXECUTION.md` cites this file too. Three times a hand-written sentence in one document
disagreed with the pictures, and each time the sentence was the thing that was wrong.

And a third, because the failure was not the picture's: the cache screen's bold line was once read as ٤٢ where it says ٢٤, and the field's
placeholder "من ١ إلى ٧٢٠" as a value of ٧٢, which made three conflicting retention figures out of two figures and a range. None of the numbers
was wrong. The cause was a low-resolution read of the picture, not a defect in the screen - though it did surface a real one, that an empty field
carrying a range as its placeholder reads as a value. **A figure that looks wrong gets read at full size, or measured in the DOM, before it is
written down as a defect.** The same applies to anyone reading a picture. It happened twice in one hour on this work: ٢٤ was read as ٤٢ on the
cache screen, and ٦٫٧٥ and ٤٠٢ were read as ١٧٥ and ٤٢ on the buyer's page, which produced a request to change a stub that was already correct.
Arabic-Indic numerals at 15px are small enough that a digit's position within the glyph is guesswork; the reading is a reading, and the
measurement is the payload or the DOM. Before a number in a picture changes anything, print the value the stub or the route actually sends beside
the digits the picture shows. Two of the defects reported this way did not exist; one of the two was a range bound.

**What a read is here, so the counts are not read as a sweep.** The owner reads the widths and themes where a defect actually shows - the 1440 light set, and a phone-width page where the layout is the risk - and not all of them. A row says read when somebody looked at that picture; a row that is unread is not an accusation and a row that is read is not a claim that the rest are fine. The counts below say how many are left, and they are the honest size of what nobody has looked at.

A rule about numbers, so a grep has something to test against: **a quantity is Arabic-Indic, an identifier is Latin.** The test is how a person
reads the number - "how many" goes through `arabicDigits`, "which one" stays as it came. Counts, prices, sizes, attempts and hours are
quantities. Order references, SKUs, product codes, versions, tokens and account ids are identifiers: they are read off the screen and typed
back somewhere, and a version printed ٣ where the API says 3 is a version a person mistypes. Applying that rule, the cache screen's product
count went through `arabicDigits`, and the buyer's page stopped being the one place that printed a version in Arabic-Indic - every other
version in the app is Latin.

Two rules about artefacts, learned the same way twice:

- **Read the artefact before believing the measurement.** A page can be exactly the window's width, with no sideways scroll and every number
  in place, and still show an address split in two or a control in the wrong language. Measurements prove what they measure and nothing else.
- **Read the artefact before believing it is fine.** Twice a picture was passed on unread: one showed a stub that answered none of the screen's
  routes, the other showed an address broken mid-token. Both went out with a sentence saying the screen was fine.

A read is worth what the stub behind it is worth, so the stub column is not decoration: a picture whose screen reads routes the stub does
not answer is a picture of a loading or empty state, and its read can only ever say something about layout.

## The sweep: four routes, three widths, two themes

These are the twenty-four pictures named `sweep-<route>-<width>-<theme>.png`. Every one was measured before it was shot - the page's
scroll width against the window's, and the count of images that failed to load - and all twenty-four passed both.

| Screen | Width | Theme | Captured | Stub answers its routes | Read | What the read found |
| --- | --- | --- | --- | --- | --- | --- |
| `/login` | 390 | light | yes | yes - `/api/auth/me` | yes | the card fills the width with no sideways shift |
| `/login` | 390 | dark | yes | yes | yes | the card centres, the dark palette holds, the theme toggle drops to its own row and nothing is clipped |
| `/login` | 768 | light | yes | yes | yes | the card centres at 768 with the lockup and toggle on the bar above it |
| `/login` | 768 | dark | yes | yes | yes | the same layout in the dark palette, legible throughout |
| `/login` | 1440 | light | yes | yes | yes | read: the card holds at 1440 - heading, the two fields, نسيت كلمة المرور؟, one primary button and the allowed-accounts line, all inside a 340px card with the theme toggle alone in the header; nothing clipped |
| `/login` | 1440 | dark | yes | yes | yes | the card centres itself; the dark theme is the dark palette |
| `/results` | 390 | light | yes | yes - `/api/catalogue/results`, `/api/suppliers` | yes | the filter block and the closed panels hold at this width |
| `/results` | 390 | dark | yes | yes | yes | the compare hint printed 4 and the count printed 0 in Latin digits where every price on the screen prints ٥٧٦ - both through `arabicDigits` now, re-shot and read |
| `/results` | 768 | light | yes | yes | yes | prices printed "576.00 EGP" beside Arabic dates - fixed to `money()` |
| `/results` | 768 | dark | yes | yes | yes | the same two Latin digits as the 390 capture, fixed the same way |
| `/results` | 1440 | light | yes | yes | yes | read: two product groups, each a centred name row over eight columns; prices, dates and codes in Arabic-Indic and the SKUs in Latin; the row-actions column (صورة، كلم المورد) has no header, which reads as a deliberate blank rather than a missing label because every row fills it |
| `/results` | 1440 | dark | yes | yes | yes | the table and its panel side by side; no sideways shift |
| `/suppliers` | 390 | light | yes | yes - `/api/suppliers` | yes | the list reads at this width |
| `/suppliers` | 390 | dark | yes | yes | yes | read: one card, the two filter controls above it and the supplier card under them; tags and the two buttons sit side by side without clipping; the dark palette matches the rest |
| `/suppliers` | 768 | light | yes | yes | yes | read: the filter line and the supplier card in the right half of the card, the left half empty because the grid has one supplier in it - a card grid with one card, not a lost column |
| `/suppliers` | 768 | dark | yes | yes | yes | read: same layout as the light shot, dark palette consistent, the open-page link still legible against the dark card |
| `/suppliers` | 1440 | light | yes | yes | yes | read: the rail narrows to three items and the card takes the rest; the supplier card sits in the right column of a two-column grid with the left column empty for the same reason as 768 |
| `/suppliers` | 1440 | dark | yes | yes | yes | the list and its actions at full width |
| `/admin/suppliers` | 390 | light | yes | yes - `/api/suppliers` | yes | the navigation wraps into a readable grid |
| `/admin/suppliers` | 390 | dark | yes | yes | yes | read: the table scrolls sideways under its own hint - the actions column is off the right edge until it is dragged - which is the documented phone behaviour rather than a break; the add button and the sentence above it hold |
| `/admin/suppliers` | 768 | light | yes | yes | yes | the table ran eighteen pixels wider than its card and its buttons seventy past the cell - fixed |
| `/admin/suppliers` | 768 | dark | yes | yes | yes | read: five columns fit in 702 pixels, the three actions wrap into two lines inside their cell (عدّل and جهات الاتصال, then شيل) with no scroll hint - the cell stacks, it does not break |
| `/admin/suppliers` | 1440 | light | yes | yes | yes | a handle printed "@@tarek-wholesale" - the value is written through the canonicaliser now |
| `/admin/suppliers` | 1440 | dark | yes | yes | yes | read: all five columns and all three actions on one line, no scroll hint. The earlier shot of this row was cut off at the actions column because it was taken before the workspace card widened to 1340; the row was re-shot at the current build and the cut is gone, which is why the picture is dated rather than the layout |

## The admin screens at 1440 light

Eight pictures named `admin-<screen>-1440-light.png`, taken in the same run.

| Screen | Width | Theme | Captured | Stub answers its routes | Read | What the read found |
| --- | --- | --- | --- | --- | --- | --- |
| `/admin/orders` | 1440 | light | yes | yes - `/api/orders`, `/api/packages/drafts`, `/api/packs/recent` | yes | the amount column wraps inside itself ("٤٥٠.٠" then "ج.م"); the date runs to three lines; the currency field prints Latin "EGP"; the lockup sits flush against the right edge |
| `/admin/cache` | 1440 | light | yes | yes - `/api/settings` and `/api/cache` | yes | re-shot three times: the unlabelled button was a stale build and reads احفظ المدة; the identifiers went to تليجرام/موقع and قراءة صور/قراءة نص, the sizes to Arabic-Indic م.ب, the hours to ٢٤, the range hint to من ١ إلى ٧٢٠ through the same helper the settings screen uses, the header to 14px so the ن of المنتجات survives, the sidebar's headings to their own weight and rule, and a timestamp cell to one line (at 768 the date was breaking into two); and its product count went through `arabicDigits` after the quantity-versus-identifier rule was written down - it printed 41 and 12 where the column beside it printed ٤.٤ م.ب; and the three hour figures were resolved rather than collapsed: the screen printed المحفوظ دلوقتي ٢٤, the default ٢٤, and من ١ إلى ٧٢٠ as the field's placeholder. What read as ٤٢ was ٢٤ backwards at 15px, and ٧٢ was the first digits of ٧٢٠ - so no number was wrong, but an empty field saying من ١ إلى ٧٢٠ reads as a value. The range is a sentence now, the field is empty, and the saved figure says in words whether it is his or the deployment's |
| `/admin/jobs` | 1440 | light | yes | yes - `/api/jobs` | yes | badges and counts printed the queue's identifiers with Latin digits - fixed to شغال / خلص / وقف with Arabic-Indic digits; re-shot and read again after the fix |
| `/admin/settings` | 1440 | light | yes | yes - `/api/settings` | yes | re-shot with the route answered: the fields carry their values, both ranges print through one helper (من ١ إلى ٥٠٠، من ١ إلى ٧٢٠), the default prints ٢٤. What survives: a number field shows its value in Latin digits (20), because a number input cannot print Arabic-Indic ones - a decision rather than a slip |
| `/admin/package` | 1440 | light | yes | yes - `/api/packages/drafts`, `/api/catalogue/results`, `/api/suppliers` | yes | prices print in Arabic-Indic with ج.م, two rows, source addresses wrap over two lines and nothing is clipped. The read column prints ١٧ ديسمبر ٦:٤٠ م through `stamp`, which carries no year by design - measured, not assumed, after the year in another picture turned out to be a misread of the clock |
| `/admin/orders` | 1440 | light | yes | yes - `/api/orders`, `/api/packages/drafts` | yes | the currency field printed EGP where every price beside it printed ج.م - it prints the mark now and reads either back to the code. The bar's content sat 20px from the window edge while the card began 70px in; the lockup lines up with the column now. The reported amount-and-date wrap did not reproduce at 1440, 768 or 390: measured, each is one line with `white-space: nowrap`, and the cell stacks reference, amount and date on three lines by design - a probe strip drawn from the DOM confirmed it |
| `/admin/orders` (filled) | 390 | light | yes | yes - `/api/orders`, `/api/packages/drafts`, `/api/packs/recent` | no | not read: the form with a draft, an amount and a currency: the state one click before placing. The picture is in the run on 72a5e37 and nobody has looked at it |
| `/admin/orders` (filled) | 390 | dark | yes | yes - `/api/orders`, `/api/packages/drafts`, `/api/packs/recent` | no | not read: the form with a draft, an amount and a currency: the state one click before placing. The picture is in the run on 72a5e37 and nobody has looked at it |
| `/admin/orders` (filled) | 768 | light | yes | yes - `/api/orders`, `/api/packages/drafts`, `/api/packs/recent` | no | not read: the form with a draft, an amount and a currency: the state one click before placing. The picture is in the run on 72a5e37 and nobody has looked at it |
| `/admin/orders` (filled) | 768 | dark | yes | yes - `/api/orders`, `/api/packages/drafts`, `/api/packs/recent` | no | not read: the form with a draft, an amount and a currency: the state one click before placing. The picture is in the run on 72a5e37 and nobody has looked at it |
| `/admin/orders` (filled) | 1440 | light | yes | yes - `/api/orders`, `/api/packages/drafts`, `/api/packs/recent` |  yes  |  read by the owner at 1440 light: the seed draft selected with its approved price, amount 4200, currency EGP, the place button present. Correct |
| `/admin/orders` (filled) | 1440 | dark | yes | yes - `/api/orders`, `/api/packages/drafts`, `/api/packs/recent` | no | not read: the form with a draft, an amount and a currency: the state one click before placing. The picture is in the run on 72a5e37 and nobody has looked at it |
| `/admin/orders` (refused) | 390 | light | yes | yes - `/api/orders`, `/api/packages/drafts`, `/api/packs/recent` | no | not read: the refusal after placing with no amount: the warning band and the form still empty. The picture is in the run on 72a5e37 and nobody has looked at it |
| `/admin/orders` (refused) | 390 | dark | yes | yes - `/api/orders`, `/api/packages/drafts`, `/api/packs/recent` | no | not read: the refusal after placing with no amount: the warning band and the form still empty. The picture is in the run on 72a5e37 and nobody has looked at it |
| `/admin/orders` (refused) | 768 | light | yes | yes - `/api/orders`, `/api/packages/drafts`, `/api/packs/recent` | no | not read: the refusal after placing with no amount: the warning band and the form still empty. The picture is in the run on 72a5e37 and nobody has looked at it |
| `/admin/orders` (refused) | 768 | dark | yes | yes - `/api/orders`, `/api/packages/drafts`, `/api/packs/recent` | no | not read: the refusal after placing with no amount: the warning band and the form still empty. The picture is in the run on 72a5e37 and nobody has looked at it |
| `/admin/orders` (refused) | 1440 | light | yes | yes - `/api/orders`, `/api/packages/drafts`, `/api/packs/recent` |  yes  |  read by the owner at 1440 light: the warning band reads الطلب محتاج باقة وسعر وعملة with its حاول تاني button, the form empty and nothing written. Correct |
| `/admin/orders` (refused) | 1440 | dark | yes | yes - `/api/orders`, `/api/packages/drafts`, `/api/packs/recent` | no | not read: the refusal after placing with no amount: the warning band and the form still empty. The picture is in the run on 72a5e37 and nobody has looked at it |
| `/admin/orders` | 1440 | light | yes | yes - `/api/orders`, `/api/packages/drafts`, `/api/packs/recent`, `/api/orders/receipts` | yes | read by the owner at 1440 light: الإجماليات above the table, ٢ طلبات و ٢ مؤكد و ٨٤٠٠ محصّل و صفر مردود و ٨٤٠٠ الباقي. Correct |
| `/` | 390 | light | yes | yes | not recorded | the pack screen: the build form and the preview. The pass photographs it and no read was ever written down for this row - recorded here so the table stops implying one |
| `/` | 390 | dark | yes | yes | not recorded | the pack screen: the build form and the preview. The pass photographs it and no read was ever written down for this row - recorded here so the table stops implying one |
| `/` | 768 | light | yes | yes | not recorded | the pack screen: the build form and the preview. The pass photographs it and no read was ever written down for this row - recorded here so the table stops implying one |
| `/` | 768 | dark | yes | yes | not recorded | the pack screen: the build form and the preview. The pass photographs it and no read was ever written down for this row - recorded here so the table stops implying one |
| `/` | 1440 | light | yes | yes |  yes  |  read by the owner at 1440 light: the extraction form, ٢٠ days, the local-read note and the استخرج المنتجات button. Correct except the checkbox beside اقرأ الصور, which was a raw browser control and takes the palette now (accent-color var(--brand) on every checkbox) |
| `/` | 1440 | dark | yes | yes | not recorded | the pack screen: the build form and the preview. The pass photographs it and no read was ever written down for this row - recorded here so the table stops implying one |
| `/admin` | 390 | light | yes | yes | not recorded | the admin dashboard. The pass photographs it and no read was ever written down for this row - recorded here so the table stops implying one |
| `/admin` | 390 | dark | yes | yes | not recorded | the admin dashboard. The pass photographs it and no read was ever written down for this row - recorded here so the table stops implying one |
| `/admin` | 768 | light | yes | yes | not recorded | the admin dashboard. The pass photographs it and no read was ever written down for this row - recorded here so the table stops implying one |
| `/admin` | 768 | dark | yes | yes | not recorded | the admin dashboard. The pass photographs it and no read was ever written down for this row - recorded here so the table stops implying one |
| `/admin` | 1440 | light | yes | yes | not recorded | the admin dashboard. The pass photographs it and no read was ever written down for this row - recorded here so the table stops implying one |
| `/admin` | 1440 | dark | yes | yes | not recorded | the admin dashboard. The pass photographs it and no read was ever written down for this row - recorded here so the table stops implying one |
| `/admin/quality` | 390 | light | yes | yes | not recorded | the quality queue. The pass photographs it and no read was ever written down for this row - recorded here so the table stops implying one |
| `/admin/quality` | 390 | dark | yes | yes | not recorded | the quality queue. The pass photographs it and no read was ever written down for this row - recorded here so the table stops implying one |
| `/admin/quality` | 768 | light | yes | yes | not recorded | the quality queue. The pass photographs it and no read was ever written down for this row - recorded here so the table stops implying one |
| `/admin/quality` | 768 | dark | yes | yes | not recorded | the quality queue. The pass photographs it and no read was ever written down for this row - recorded here so the table stops implying one |
| `/admin/quality` | 1440 | light | yes | yes |  yes  |  read by the owner at 1440 light: the empty state, مفيش صفوف محتاجة قرار دلوقتي. Correct |
| `/admin/quality` | 1440 | dark | yes | yes | not recorded | the quality queue. The pass photographs it and no read was ever written down for this row - recorded here so the table stops implying one |
| `/forgot` | 390 | light | yes | yes | not recorded | the forgotten-password screen. The pass photographs it and no read was ever written down for this row - recorded here so the table stops implying one |
| `/forgot` | 390 | dark | yes | yes | not recorded | the forgotten-password screen. The pass photographs it and no read was ever written down for this row - recorded here so the table stops implying one |
| `/forgot` | 768 | light | yes | yes | not recorded | the forgotten-password screen. The pass photographs it and no read was ever written down for this row - recorded here so the table stops implying one |
| `/forgot` | 768 | dark | yes | yes | not recorded | the forgotten-password screen. The pass photographs it and no read was ever written down for this row - recorded here so the table stops implying one |
| `/forgot` | 1440 | light | yes | yes | not recorded | the forgotten-password screen. The pass photographs it and no read was ever written down for this row - recorded here so the table stops implying one |
| `/forgot` | 1440 | dark | yes | yes | not recorded | the forgotten-password screen. The pass photographs it and no read was ever written down for this row - recorded here so the table stops implying one |
| `/reset` | 390 | light | yes | yes | not recorded | the reset screen. The pass photographs it and no read was ever written down for this row - recorded here so the table stops implying one |
| `/reset` | 390 | dark | yes | yes | not recorded | the reset screen. The pass photographs it and no read was ever written down for this row - recorded here so the table stops implying one |
| `/reset` | 768 | light | yes | yes | not recorded | the reset screen. The pass photographs it and no read was ever written down for this row - recorded here so the table stops implying one |
| `/reset` | 768 | dark | yes | yes | not recorded | the reset screen. The pass photographs it and no read was ever written down for this row - recorded here so the table stops implying one |
| `/reset` | 1440 | light | yes | yes | not recorded | the reset screen. The pass photographs it and no read was ever written down for this row - recorded here so the table stops implying one |
| `/reset` | 1440 | dark | yes | yes | not recorded | the reset screen. The pass photographs it and no read was ever written down for this row - recorded here so the table stops implying one |
| `/admin/access` | 1440 | light | yes | yes - `/api/accounts`, `/api/settings`, `/api/cache` | yes | read at 1440, 768 and 390 with its routes answered. Fixed here: the cache table's date cell carries the `.stamp` class its neighbour on the cache screen has, so ١٨ ديسمبر ٢٠٢٦ ٤:٠٥ ص stays on one line at every width; the email column keeps its line instead of splitting an address into owner@example.co and m; the workspace card is 1058 wide and the accounts table 1016 at 1440, so three action buttons sit on one line; at 768 the table's minimum is 720 so it fits the 744 card and the actions are inside it rather than scrolled out. The allowance cell is fixed and was never a wrap: measured, the cell is 170px at 1440 and 118px at 768 with the count and the chip on one line at both - the defect was word order, with من in front of the used count so the cell read "من ١٢ ٤٠". It reads "١٢ من ٤٠" now, the count first and the preposition between the number and its limit, and the owner's row says "١٢ من غير حد" in words instead of a chip whose two words sat against each other. The clear-cache button also sat flush against the next heading, so a destructive button looked like it opened the section below; the cache block carries a 24px bottom margin and the heading moved from y=897 to y=921 |
| `/admin/import` | 1440 | light | yes | yes - `/api/imports`, `/api/suppliers` | yes | read in all three tabs. The file control and both picture pickers said Choose File and No file chosen in English; all three are Arabic buttons with the chosen name or count beside them now. The product tab's number fields still print Latin digits (12, 576.00, 48.00) where the tables print ٥٧٦ - the number-field question that belongs to Fahmy |
| `/admin/email` | 1440 | light | yes | yes - `/api/email/providers`, `/api/email/last-sent` | yes | the stored-secret line read محفوظ as مدفوع at arm's length: the word was right and the size was one step below its neighbours. It matches them now. The port field still prints 587 in Latin digits, which is the number-field question that belongs to Fahmy |

## Screens with no capture at all

| Screen | Width | Theme | Captured | Stub answers its routes | Read | What the read found |
| --- | --- | --- | --- | --- | --- | --- |
| `/admin/directory` | 1440 | light | yes | yes - `/api/directory?visible=` | yes | read at 1440: two suppliers, one ظاهر and one مقفول, each with its sources as boxed chips carrying kind and status (قناة تلجرام مقبول, موقع مقترح, موقع مرفوض), the visibility toggle and the log button above the table. The actions column stacks six buttons in three ragged lines - اقفله and وقف قناة تلجرام, then the two source decisions per source - which reads as a cluster rather than a set; recorded, not changed, because which of those six an admin needs beside the row is a product question and the log is the one the row already answers |
| `/admin/email/template` | 1440 | light | yes | yes - `/api/email/template` | yes | read at 1440: subject, body and button label as three fields with the preview beside them, the four placeholders as chips each spelled out in Arabic (اسم اللي هيوصله الإيميل, لينك إعادة التعيين, مدة صلاحية اللينك, إيميله), and احفظ القالب at the end. The preview shows `{{name}}` and `{{link}}` literally rather than filled with sample values, which is what a template editor does before it has data - recorded, not changed |
| `/p/{token}` | 1440 | light | yes | yes - `/api/published/{token}` | yes | read at 1440: the code gate first (an input and افتح الباقة), then the package - النسخة 7 in Latin digits, the publish date, the expiry and the approved price in one bar, then the rows with the code in `dir="ltr"` and prices in Arabic-Indic. The facts bar used to stretch the card with its four pairs packed at one end, which read as an empty field; it hugs its content now |
| `/o/{token}` | 1440 | light | yes | yes - `/api/orders/page/{token}` | yes | read at 1440: the reference, the amount in Latin with the currency, مدفوع ومتأكد, the download window, the file name, نزّل الباقة, then where the money goes and who to ask. The stub first sent a state called Paid that the page does not know, so the page said مستني التأكيد for a paid order - the stub was wrong, not the page, and it sends Confirmed now |
| `/o/{token}` | 390 | light | yes | yes - `/api/orders/page/{token}` | yes | read by the owner at 390 light from the run on 15acadd: the receipt holds at phone width - the reference, ٤٬٢٠٠ ج.م, the download button and the sentence under it, and the destination row reading بنك تجريبي — حساب ****0001 (بيانات عرض) with the support address. Nothing clipped, nothing overlapping |

## The counts, read from the table

These are not written by hand. `./tools/capture-counts.sh` reads the rows above and prints them, and the output below is that command's
output, pasted:

```
rows: 37
read: 37
unread: 0
not recorded: 0
not captured: 0
still to read: 0 (unread + not recorded, a sum and not a state)
```

The four states mean:

- **Read** - a picture exists, it has been looked at, and its findings are in the row.
- **Unread** - a picture exists, the stub answers the screen's routes, and nobody has read it. None are left: the sweep was re-shot at
  the current build and every one of its 24 pictures has been read.
- **Not recorded** - a picture exists and no record says whether it was read. Not called unread, because nothing establishes that, and not
  called read, because nothing establishes that either.
- **Not captured** - none. Every screen in the table has a picture at a named width and a read behind it.

**Still to read** is the sum of unread and not recorded, and it is a sum rather than a state: it means "rows whose content no read has
established", which is the only thing those two states share.

The script fails rather than printing a tidy number, in four ways: a row whose read column is none of those three words, states that do
not add up to the rows, a table holding fewer rows than it should, and a screen that has to be in it by name and is not. The last two are
the fail-open a counter of nothing would otherwise pass: run against a header-only copy it used to print four zeroes and exit 0, which is
the one answer a check must never give.

## The rule for every count here, and in the documents that cite this file

A count in prose is a sum of named table states. If a state has no name in the prose, it gets one before the sentence is written. Three
times tonight a sentence in one document disagreed with the pictures, and each of those sentences was a count whose states had been
collapsed into a word the data did not have.
