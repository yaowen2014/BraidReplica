#!/usr/bin/env bash
# Test WASD movement and 1-5 building selection via InputAbility.
# Run after gameplay.sh has loaded a level.
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "$0")" && pwd)"
PROJECT_DIR="$(cd "$SCRIPT_DIR/../../.." && pwd)"
REPL="$PROJECT_DIR/Packages/com.lambda-labs.unity-repl/repl.sh"
HOLD=0.3

press_key() {
    "$REPL" -e "LambdaLabs.UnityAgentInput.InputAbility.PressKey(UnityEngine.InputSystem.Key.$1); \"$1 pressed\"" 2>&1
    echo ""
}

release_key() {
    "$REPL" -e "LambdaLabs.UnityAgentInput.InputAbility.ReleaseKey(UnityEngine.InputSystem.Key.$1); \"$1 released\"" 2>&1
    echo ""
}

tap_key() {
    local key="$1"
    press_key "$key"
    sleep "$HOLD"
    release_key "$key"
}

screenshot() {
    local path
    path=$("$REPL" -e 'LambdaLabs.UnityAgentVision.GameViewCaptureUtility.CaptureGameViewWithUIToFile()' 2>&1)
    echo "  Screenshot: $path"
}

get_pos() {
    "$REPL" -f "$SCRIPT_DIR/GetPos.cs" 2>&1
    echo ""
}

echo "=============================="
echo " Input Test: WASD + 12345"
echo "=============================="

echo ""
echo "--- Position before movement"
get_pos

echo "--- WASD movement (${HOLD}s each)"
for key in W A S D; do
    tap_key "$key"
    sleep 0.1
done

echo "--- Position after movement"
get_pos
screenshot

echo ""
echo "--- Number keys 1-5 (building selection)"
for key in Digit1 Digit2 Digit3 Digit4 Digit5; do
    tap_key "$key"
    sleep 0.2
done
screenshot

echo ""
echo "=============================="
echo " Input test complete!"
echo "=============================="
