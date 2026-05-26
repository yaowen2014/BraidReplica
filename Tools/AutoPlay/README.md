# AutoPlay

Automated test scripts that use [Unity REPL](../../Packages/com.lambda-labs.unity-repl) and [Input Simulation](../../Packages/com.lambda-labs.unity-agent-input) to walk through the full game flow from MainMenu to a playable combat level.

Implements [InworldStudio/ApplianceGoneWild#163](https://github.com/InworldStudio/ApplianceGoneWild/issues/163).

## Usage

Two implementations are available: **all-in-one** (single coroutine) and **step-by-step** (individual scripts).

### All-in-one (recommended)

The entire flow runs as a single REPL coroutine. Enter Play Mode first (which triggers a domain reload that wipes class definitions), then load and run the coroutine.

```bash
REPL=./Packages/com.lambda-labs.unity-repl/repl.sh
$REPL -e 'SceneManager.GetActiveScene().name == "MainMenu" ? "ok" : EditorSceneManager.OpenScene("Assets/_Project/Scenes/MainMenu.unity").name'
$REPL -e 'EditorApplication.isPlaying = true; "playing"'
# wait for Play Mode + domain reload...
$REPL -f Tools/AutoPlay/AutoPlayAllInOne.cs          # load coroutine class
$REPL --timeout 300 -e 'AutoPlay.Run()'                 # run (all steps in one coroutine)
```

### Step-by-step

Each step is a separate `.cs` snippet. Useful for debugging or running individual steps. The shell script orchestrates polling and timing between steps.

```bash
./Tools/AutoPlay/autoplay_many-steps.sh
```

## Flow

1. Open MainMenu scene (Edit Mode)
2. Enter Play Mode
3. Click "Local Mode" menu button
4. Click "New Game" (create new save slot)
5. Confirm character selection (P1: F, P2: H)
6. Wait for Labhub scene
7. Skip intro dialogue (Space)
8. Teleport both players to UploadDevice (see Known Issues)
9. Interact with UploadDevice (P1: E, P2: U)
10. Select level (U)
11. Wait for GamePlay + ArtLevel loaded, players spawned, state = Playing
12. Test input: WASD/IJKL movement, 1234/6789 building select, F/H place

## Known Issues

- **Lab movement is unreliable**: Walking players to the UploadDevice via WASD/IJKL input simulation produces inconsistent distances, so we teleport players directly instead (step 8).
- **CharacterController blocks teleport**: Must disable `CharacterController` before setting `transform.position`, then re-enable.

## Requirements

- Unity Editor running with the project open
- `unity-repl` package installed (git submodule)
- `unity-agent-input` package installed (git submodule)

## Files

| File | Purpose |
|------|---------|
| `AutoPlayAllInOne.cs` | All-in-one coroutine (steps 3-12) |
| `autoplay_many-steps.sh` | Step-by-step orchestrator |
| `01_OpenMainMenu.cs` | Open MainMenu scene |
| `02_EnterPlayMode.cs` | Enter Play Mode |
| `03_CheckPlayMode.cs` | Poll: Play Mode active? |
| `04_ClickLocalMode.cs` | Click "Local Mode" button |
| `05_ClickNewGame.cs` | Click "New Game" (SaveSlotSelectionUI) |
| `06_ConfirmCharacters.cs` | Coroutine: F + H character confirm |
| `07_CheckLab.cs` | Poll: Labhub loaded? |
| `08_SkipDialogue.cs` | Coroutine: wait + Space to skip dialogue |
| `09_TeleportToUpload.cs` | Teleport players to UploadDevice |
| `10_InteractUpload.cs` | Coroutine: E + U interact |
| `11_SelectLevel.cs` | Coroutine: U to select level |
| `12_CheckGame.cs` | Poll: game Playing with players? |
| `13_TestInput.cs` | Coroutine: WASD/IJKL/1234/6789/F/H test |

## Subdirectories

- **[GamePlay/](GamePlay/)** — Load a level directly from the GamePlay scene (standalone path). Used for testing screenshots, input simulation, etc.
