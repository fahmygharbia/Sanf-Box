#!/bin/sh
# Checks that every test count quoted in docs/commercial/evidence/*.md matches the test file it names.
#
# The check itself is an architecture test (EvidenceCountTests) rather than a script of its own, so there is one
# implementation of the rule and the same one runs in CI. This wrapper is for running it from the repository root without
# remembering the filter.
#
#   ./tools/check-evidence-counts.sh
#
# Exits non-zero when a count is stale, and prints which file, which claim and what the test file actually holds.
set -e
cd "$(dirname "$0")/.."
export DOTNET_NOLOGO=1
export NO_COLOR=1

# The SDK is not always on PATH in a plain shell; DOTNET_ROOT is set wherever the build works.
if ! command -v dotnet >/dev/null 2>&1 && [ -x "${DOTNET_ROOT:-/usr/share/dotnet}/dotnet" ]; then
    PATH="${DOTNET_ROOT:-/usr/share/dotnet}:$PATH"
    export PATH
fi

exec dotnet test tests/SanfBox.Tests.Architecture --configuration Release \
    --filter "FullyQualifiedName~EvidenceCountTests" "$@"
