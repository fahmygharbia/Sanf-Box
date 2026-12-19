#!/bin/sh
# Scores the extraction over a held-out set that never enters this repository.
#
#   SANF_HELDOUT_DIR=/path/to/set ./tools/held-out.sh
#
# The set is a folder holding posts.json (the posts a channel published, with the pictures it carried as files beside
# them) and expected.json (the products a person says the channel holds). The number it prints is precision and recall,
# counted the same way the suite's benchmark counts them, so a set of real authorised groups can be scored without
# changing any code: point the variable at the folder and run this.
#
# The path is an environment variable rather than an argument so the set stays outside the repository and out of every
# command that gets copied around; nothing here reads a supplier's data unless someone has pointed at it.
set -e

if [ -z "${SANF_HELDOUT_DIR:-}" ]; then
    echo "SANF_HELDOUT_DIR is not set: point it at the folder holding posts.json and expected.json." >&2
    exit 2
fi

if [ ! -d "$SANF_HELDOUT_DIR" ]; then
    echo "SANF_HELDOUT_DIR is not a folder: $SANF_HELDOUT_DIR" >&2
    exit 2
fi

root="$(cd "$(dirname "$0")/.." && pwd)"
cd "$root"

export DOTNET_NOLOGO=1
export NO_COLOR=1

# The SDK is not always on PATH in a plain shell. DOTNET_ROOT is set wherever the build works; the other two are where
# a machine-installed SDK usually sits.
if ! command -v dotnet >/dev/null 2>&1; then
    for candidate in "${DOTNET_ROOT:-}" "$HOME/.dotnet" /usr/share/dotnet; do
        if [ -n "$candidate" ] && [ -x "$candidate/dotnet" ]; then
            PATH="$candidate:$PATH"
            export PATH
            break
        fi
    done
fi

if ! command -v dotnet >/dev/null 2>&1; then
    echo "dotnet is not on PATH: install the SDK, or set DOTNET_ROOT to the folder holding it." >&2
    exit 2
fi

exec dotnet run --project src/SanfBox.Cli --configuration Release -- --held-out "$SANF_HELDOUT_DIR" "$@"
