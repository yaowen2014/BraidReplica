# GamePlay (Standalone)

Load a level directly from the GamePlay scene using the standalone art level picker path (`LoadStandaloneArtLevelSelection`). Bypasses MainMenu and Laboratory.

Used for quick iteration and testing vision/input agent tools.

## Usage

```bash
# Default: L4 ArtLevel_Kitchen
./Tools/AutoPlay/GamePlay/gameplay.sh

# Specify scene name and level number
./Tools/AutoPlay/GamePlay/gameplay.sh ArtLevel_Sanatorium 2
```

### Input test (run after gameplay.sh)

```bash
# Test WASD movement + 1-5 building selection
./Tools/AutoPlay/GamePlay/07_test_input.sh
```

## Flow

1. Open GamePlay scene (Edit Mode)
2. Enter Play Mode
3. Load level via `LevelProgressManager.LoadStandaloneArtLevelSelection(sceneName, levelNumber)`
4. Wait for ArtLevel loaded, players spawned, state = Playing
5. Take a screenshot

## Agent tool dependencies

- **unity-repl** (`com.lambda-labs.unity-repl`) — C# expression evaluation
- **unity-agent-vision** (`com.lambda-labs.unity-agent-vision`) — `GameViewCaptureUtility.CaptureGameViewWithUIToFile()`
- **unity-agent-input** (`com.lambda-labs.unity-agent-input`) — `InputAbility.PressKey()` / `ReleaseKey()`

## Files

| File | Purpose |
|------|---------|
| `gameplay.sh` | Main orchestrator script |
| `01_OpenGamePlay.cs` | Open GamePlay scene |
| `02_EnterPlayMode.cs` | Enter Play Mode |
| `03_CheckPlayMode.cs` | Poll: Play Mode active? |
| `04_LoadStandalone.cs` | Load level via standalone path |
| `05_CheckGame.cs` | Poll: game Playing with players? |
| `06_Screenshot.cs` | Take screenshot via vision tool |
| `07_test_input.sh` | WASD + 12345 input test |
| `08_CoroutineInput.cs` | Coroutine version of input test |
| `GetPos.cs` | Helper: read Player1 position |

## Notes

- Input simulation requires Play Mode and `com.unity.inputsystem`
- In REPL coroutines, use fully qualified `UnityEngine.InputSystem.Key.W` instead of `using` statements
