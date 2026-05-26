#!/usr/bin/env bash
set -euo pipefail

SCRIPT_DIR=$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)
PROJECT_ROOT=$(cd "$SCRIPT_DIR/.." && pwd)
REPL_SCRIPT="$PROJECT_ROOT/Packages/com.lambda-labs.unity-repl/repl.sh"

if [ ! -f "$REPL_SCRIPT" ]; then
    echo "ERROR: Unity REPL client not found: $REPL_SCRIPT" >&2
    exit 3
fi

TEMP_SCRIPT=$(mktemp "${TMPDIR:-/tmp}/unity-repl.XXXXXX.sh")

cleanup() {
    rm -f "$TEMP_SCRIPT"
}

trap cleanup EXIT

# The package script is currently committed with CRLF. Normalize on the fly so
# Codex and other bash-based agents can invoke it reliably from WSL/Linux.
tr -d '\r' < "$REPL_SCRIPT" > "$TEMP_SCRIPT"
chmod +x "$TEMP_SCRIPT"

cd "$PROJECT_ROOT"
exec bash "$TEMP_SCRIPT" "$@"
