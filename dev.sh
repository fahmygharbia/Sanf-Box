#!/bin/sh
# The same command as dev.cmd, for macOS and Linux: ./dev.sh [both|api|web]
exec node "$(dirname "$0")/tools/dev.mjs" "$@"
