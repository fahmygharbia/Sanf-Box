#!/usr/bin/env bash
# Every test file in this repository, with the project it runs in and how many [Fact] cases it carries.
#
# The evidence files quote these numbers and EvidenceCountTests checks them against the files themselves, so this script counts the
# same thing that guard counts: occurrences of [Fact]. Theory cases are not counted, because they are not a number the files quote.
#
#   ./tools/test-inventory.sh          # a table: file, project, facts
#   ./tools/test-inventory.sh --totals # one line per project
#
# A count that moves without a person noticing is what this exists for: run it before writing a number into a document, rather
# than counting from memory.
set -euo pipefail

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
cd "$root"

mode="${1:-table}"

for project in tests/SanfBox.Tests.*/; do
  name="$(basename "$project")"
  total=0
  for file in "$project"*.cs; do
    [ -e "$file" ] || continue
    facts="$(grep -c '\[Fact\]' "$file" || true)"
    total=$((total + facts))
    if [ "$mode" != "--totals" ] && [ "$facts" -gt 0 ]; then
      printf '%s\t%s\t%s\n' "$(basename "$file" .cs)" "$name" "$facts"
    fi
  done
  if [ "$mode" = "--totals" ]; then
    printf '%s\t%s\n' "$name" "$total"
  fi
done | sort
