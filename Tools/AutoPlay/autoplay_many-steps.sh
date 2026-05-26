#!/usr/bin/env bash
# AutoPlay: From MainMenu to playable game level via Unity REPL + input simulation.
# Usage: ./Tools/AutoPlay/autoplay_many-steps.sh
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "$0")" && pwd)"
PROJECT_DIR="$(cd "$SCRIPT_DIR/../.." && pwd)"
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

# Load a coroutine class file, then invoke ClassName.Run()
run_coroutine() {
    local label="$1" file="$2" class="$3"
    echo ">>> $label"
    local result
    result=$("$REPL" -f "$SCRIPT_DIR/$file" 2>&1) || true
    result=$("$REPL" -e "${class}.Run()" 2>&1) || true
    echo "  $result"
}

poll() {
    local label="$1" pattern="$2" file="$3"
    local max="${4:-30}" interval="${5:-2}"
    echo "--- Polling: $label (max ${max}x${interval}s)"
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
echo " AutoPlay"
echo "=============================="

# 1. Open MainMenu (Edit Mode)
run_file "Open MainMenu" "01_OpenMainMenu.cs"

# 2. Enter Play Mode
run_file "Enter Play Mode" "02_EnterPlayMode.cs"

# 3. Wait for Play Mode
poll "Play Mode" "playing=True" "03_CheckPlayMode.cs" 15 2

# 4. Click "Local Mode"
run_file "Click Local Mode" "04_ClickLocalMode.cs"
sleep 2

# 5. Click "New Game"
run_file "Click New Game" "05_ClickNewGame.cs"
sleep 3

# 6. Confirm character selection (F + H)
run_coroutine "Confirm Characters (F+H)" "06_ConfirmCharacters.cs" "ConfirmCharacters"

# 7. Wait for Lab
poll "Lab loaded" "active=Labhub" "07_CheckLab.cs" 30 2

# 8. Skip dialogue (waits for dialogue to start, then presses Space)
run_coroutine "Skip Dialogue" "08_SkipDialogue.cs" "SkipDialogue"

# 9. Teleport players to UploadDevice
sleep 1
run_file "Teleport to UploadDevice" "09_TeleportToUpload.cs"
sleep 1

# 10. Interact with UploadDevice (E + U)
run_coroutine "Interact UploadDevice (E+U)" "10_InteractUpload.cs" "InteractUpload"
sleep 5

# 11. Select level (U)
# NOTE: This step may not always respond on the first try.
#       If it times out, the level selection screen may need manual U press.
run_coroutine "Select Level (U)" "11_SelectLevel.cs" "SelectLevel"

# 12. Wait for game playing with spawned players
poll "Game playing" "state=Playing.*p1=Player" "12_CheckGame.cs" 45 2

# 13. Test input: WASD/IJKL movement, 1234/6789 building select, F/H place
sleep 2
run_coroutine "Test Input (WASD/IJKL/1234/6789/F/H)" "13_TestInput.cs" "TestInput"

echo ""
echo "=============================="
echo " AutoPlay complete!"
echo "=============================="
