#!/bin/sh
# Counts the capture table's states instead of trusting a sentence about them.
#
# The table in docs/commercial/evidence/SP-015-captures.md has one row per picture and four states that matter: read, unread,
# not recorded, and not captured. Four times a hand-written count disagreed with the rows, so the counts are generated here and
# pasted under the table's heading, and this script is named in the file so the next reader can re-run it.
#
#   ./tools/capture-counts.sh
#
# Prints the four states and the one derived figure, which is the sum of unread and not recorded and is labelled as a sum
# wherever it appears.
#
# It fails rather than printing a tidy zero. Three ways, each proved in the file's own history:
#   - a row whose read column is none of yes, no or not recorded;
#   - states that do not add up to the rows;
#   - a table that has lost rows, or lost a screen that has to be in it.
# The last one is the fail-open that a counter of nothing would otherwise pass: a header-only table is not a sweep of zero
# pictures, it is a table that lost its rows.
set -e
cd "$(dirname "$0")/.."

file="docs/commercial/evidence/SP-015-captures.md"
[ -f "$file" ] || { echo "no capture table at $file" >&2; exit 1; }

awk -F'|' '
  # The rows this table is expected to hold at least, and the screens that must be in it by name. A floor, not an exact
  # count: the table grows as widths and themes are added, and a check that breaks on growth gets deleted instead of fixed.
  BEGIN {
    minimumRows = 36
    required["/admin/directory"] = 1
    required["/admin/email/template"] = 1
    required["/p/{token}"] = 1
    required["/o/{token}"] = 1
  }

  # A row is a table line whose first cell names a screen in backticks. Everything else - headings, prose, the header row - is skipped.
  /^\|/ && $2 ~ /`\// {
    rows++

    screen = $2
    gsub(/[` ]/, "", screen)
    seen[screen] = 1

    captured = $5; read = $7
    gsub(/^ +| +$/, "", captured)
    gsub(/^ +| +$/, "", read)

    if (captured == "no") { notCaptured++; next }
    if (read == "yes") { readCount++; next }
    if (read == "no") { unread++; next }
    if (read ~ /^not recorded/) { notRecorded++; next }
    unknown++
  }

  END {
    failed = 0

    printf "rows: %d\n", rows
    printf "read: %d\n", readCount
    printf "unread: %d\n", unread
    printf "not recorded: %d\n", notRecorded
    printf "not captured: %d\n", notCaptured
    printf "still to read: %d (unread + not recorded, a sum and not a state)\n", unread + notRecorded

    if (rows < minimumRows) {
      printf "FAIL: the table holds %d rows and at least %d are expected - a table that lost rows is not a sweep of %d pictures\n", rows, minimumRows, rows
      failed = 1
    }

    for (screen in required) {
      if (!(screen in seen)) {
        printf "FAIL: %s has no row, and every screen the sweep covers has to be in the table by name\n", screen
        failed = 1
      }
    }

    if (unknown > 0) {
      printf "FAIL: %d row(s) whose read column is none of yes, no or not recorded\n", unknown
      failed = 1
    }

    if (readCount + unread + notRecorded + notCaptured != rows) {
      printf "FAIL: the states do not add up to the rows\n"
      failed = 1
    }

    exit failed
  }
' "$file" || exit $?

# The pass photographs the screens its own list names, and this table is the only record of what was photographed. Holding the two
# against each other is how five screens - the pack screen, the admin dashboard, the quality queue, and the two password screens - were
# found photographed with no row at all, while the table claimed every picture had a read behind it. The pass names a route with its
# query string and the table names the screen, so the query is dropped before comparing; the token routes are skipped because their path
# is a placeholder and the table names them by the route a person opens.
missing=0
for path in $(grep -o "path: '[^']*'" frontend/e2e/capture.mjs | sed "s/path: '//; s/'$//; s/?.*//" | grep -v ':token' | sort -u); do
  if ! grep -Fq "\`$path\`" "$file"; then
    echo "FAIL: the capture pass photographs $path and this table has no row for it"
    missing=1
  fi
done
[ "$missing" -eq 0 ] || exit 1
