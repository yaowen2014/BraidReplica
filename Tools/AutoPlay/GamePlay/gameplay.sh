#!/usr/bin/env bash
# Gameplay: Load a level from GamePlay scene (standalone path).
# For testing screenshots, input tools, etc.
# Usage: ./Tools/AutoPlay/gameplay/gameplay.sh [scene_name] [level_number]
#   Defaults: ArtLevel_Kitchen 4
set -euo pipefail

SCENE="${1:-ArtLevel_Kitchen}"
LEVEL="${2:-4}"
SCRIPT_DIR="$(cd "$(dirname "$0")" && pwd)"
PROJECT_DIR="$(cd "$SCRIPT_DIR/../../.." && pwd)"
REPL="$PROJECT_DIR/Packages/com.lambda-labs.unity-repl/repl.sh"

if [[ ! -x "$REPL" ]]; then
    echo "ERROR: repl.sh not found at $REPL" >&2
    exit 1
fi

run() {
    local label="$1"; shift
    echo ">>> $label"
    local result
    result=$("$REPL" "$@" 2>&1) || true
    echo "  $result"
}

run_file() { run "$1" -f "$SCRIPT_DIR/$2"; }

poll() {
    local label="$1" pattern="$2" file="$3"
    local max="${4:-30}" interval="${5:-2}"
    echo "--- Polling: $label"
    for ((i = 1; i <= max; i++)); do
        local result
        result=$("$REPL" -f "$SCRIPT_DIR/$file" 2>&1) || true
        echo "  [$i] $result"
        if echo "$result" | grep -qE "$pattern"; then
            echo "--- OK"
            return 0
        fi
        sleep "$interval"
    done
    echo "--- TIMEOUT: $label" >&2
    return 1
}

echo "=============================="
echo " Gameplay → $SCENE (L$LEVEL)"
echo "=============================="

# 1. Open GamePlay scene
run_file "Open GamePlay" "01_OpenGamePlay.cs"

# 2. Enter Play Mode
run_file "Enter Play Mode" "02_EnterPlayMode.cs"

# 3. Wait for Play Mode
poll "Play Mode" "playing=True" "03_CheckPlayMode.cs" 15 2

# 4. Load level via standalone path (patch scene/level dynamically)
TMPFILE=$(mktemp)
cat > "$TMPFILE" <<EOF
var lpm = ZombieCrisis.Core.LevelProgressManager.Instance;
lpm.LoadStandaloneArtLevelSelection("$SCENE", $LEVEL);
"LoadStandaloneArtLevelSelection($SCENE, $LEVEL) triggered"
EOF
run "Load $SCENE (L$LEVEL)" -f "$TMPFILE"
rm -f "$TMPFILE"

# 5. Wait for game playing with players
poll "Game playing" "state=Playing.*p1=Player" "05_CheckGame.cs" 45 2

# 6. Screenshot
run_file "Screenshot" "06_Screenshot.cs"

echo ""
echo "=============================="
echo " Gameplay ready!"
echo "=============================="
