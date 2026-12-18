# SP-015 — the two walks: the directory screen and the buyer's journey, against a running API

Status: PARTIAL. This file is the evidence for the row; what it waits on is at the end of it.

The visual sweep photographed every screen against a stub. A stub answers the shape a route is believed to return, so a sweep can prove a
layout and cannot prove that the screen and the server agree. These two walks are the part a picture cannot do: a real API, a real database,
the built screen served in front of them, and a browser driven through the journey a person takes.

Both run in the CI job `Browser walk`, on every push to the branch, and both are green on run
[50307649319](https://github.com/fahmygharbia/Sanf-Box/actions/runs/50307649319): step 13 for the directory screen, step 14 for the buyer's
journey, with every other job on that run green as well.

## The directory screen — `tools/e2e/directory-walk.mjs`

What it does, in order, all of it against the API rather than a stub:

1. Signs in over HTTP and keeps the session cookie the API answers with. Every later call carries it; without that the create comes back
   401 and the walk never reaches the browser.
2. Creates a supplier, accepting 200 or 409 so a second run finds the row the first run made instead of failing on its own leftover.
3. Adds a source through the admin route `POST /api/directory/{id}/sources` — kind `Website`, the synthetic address, status `Qualified`.
4. Reads `GET /api/directory` and asserts the supplier's title and the source separately, so a missing title and a missing source fail as
   the different facts they are.
5. Opens `/admin/directory` in Chrome, signs in through the form the way a person does, and asserts the supplier and its source are on the
   screen. The source may be shown as text, as a host, or as a link, so the check accepts any of those shapes; when none hold it prints the
   values the API answered with beside the page's links and text.

The defect this walk found, and what it was: the first version created a supplier and then looked for its address as a directory source.
`POST /api/suppliers` writes only the supplier row; the sources the directory renders are rows of their own, written by the directory route.
So the screen was right and the assertion was wrong, and the walk now creates what it looks for. A supplier's own address is not a source.

## The buyer's journey — `tools/e2e/order-walk.mjs`

1. Signs in, creates a supplier, and imports one product from a CSV through the same preview and commit a merchant's file goes through, so
   the package has a row to show rather than being empty.
2. Creates a package draft, sets the approved price, publishes. Publishing answers with the link and the code, which are delivered
   separately by design: the link alone opens nothing.
3. Opens `/p/{token}` and asserts the page asks for a code before it asks the server for anything, then types the code and asserts the
   supplier, the row and the approved price are on the page.
4. Places an order for that draft and amount, confirms it the way an operator confirms a statement (settlement reference, amount, who
   checked it), uploads the delivered file, and issues the grant.
5. Opens `/o/{grant}` and asserts the reference, the amount and the one download link. Clicks the link in the browser with a download
   directory set, and waits for a non-empty file to arrive.
6. Reloads the buyer's page and asserts it says the link was used and no longer offers the download, then requests the download route again
   and requires 410.

The API is started with `Pilot:MoneyDestination` and `Pilot:SupportAddress` set, because a buyer's page is not issued while either is unset —
the route refuses and names the missing setting rather than showing a placeholder a buyer might act on.

## What the walks do not cover

- **The exporter.** The order walk uploads a small PDF of its own rather than a pack the exporter built. It proves the delivery path and the
  one-download rule, not the documents; those are covered by the documents tests and by `evidence/SP-015-trial.md`.
- **Every visibility state of the directory.** The walk drives one supplier with one source. Hidden and withdrawn suppliers, and the
  source-status control, are covered by the database tests rather than by a browser.
- **A real payment.** The confirmation is manual by design; there is no gateway and no card anywhere in this milestone.
- **A real screen reader, zoom or 320-pixel reflow**, which `evidence/SP-016-accessibility.md` also names as outside its own pass.

## How a failure reads

Both walks emit a GitHub workflow command (`::error::`) on every failure path, because a job's log is not readable without a credential and an
annotation is. The CI step captures each walk's output and re-emits its tail as an annotation too, so a crash before the walk can speak — a
missing browser binary, a syntax error — still says something. A failure names the step, what the API answered, and the page's URL, title and
first few hundred characters, so the next run answers the question instead of repeating it.

## What this row is waiting on

One thing, and it is the owner's: a host the backup and restore steps may run against - or an explicit "not before the pilot" - plus
his acceptance of the MVP. The runbook exists and has been corrected against the code; no step of it has run against a real host.
