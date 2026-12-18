#!/bin/sh
# Counts the capture table's states instead of trusting a sentence about them.
#
# The table in docs/commercial/evidence/SP-015-captures.md has one row per picture and four states that matter: read, unread,
# not recorded, and not captured. Three times a hand-written count disagreed with the rows, so the counts are generated here and
# pasted under the table's heading, and this script is named in the file so the next reader can re-run it.
#
#   ./tools/capture-counts.sh
#
# Prints the four states and the one derived figure, which is the sum of unread and not recorded and is labelled as a sum
# wherever it appears. Exits non-zero when the table cannot be read, so a broken table is not silently reported as zero rows.
set -e
cd "$(dirname "$0")/.."

file="docs/commercial/evidence/SP-015-captures.md"
[ -f "$file" ] || { echo "no capture table at $file" >&2; exit 1; }

awk -F'|' '
  # A row is a table line whose first cell names a screen in backticks. Everything else - headings, prose, the header row - is skipped.
  /^\|/ && $2 ~ /`\// {
    rows++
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
    printf "rows: %d\n", rows
    printf "read: %d\n", readCount
    printf "unread: %d\n", unread
    printf "not recorded: %d\n", notRecorded
    printf "not captured: %d\n", notCaptured
    printf "still to read: %d (unread + not recorded, a sum and not a state)\n", unread + notRecorded
    if (unknown > 0) {
      printf "rows whose read column is none of yes, no or not recorded: %d\n", unknown
      exit 1
    }
    if (readCount + unread + notRecorded + notCaptured != rows) {
      printf "the states do not add up to the rows\n"
      exit 1
    }
  }
' "$file"
