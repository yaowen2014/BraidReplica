# Execution Plan

## Goal

Given a gameplay recording, isolate the player character, extract animation frames, and build a sprite sheet that can be imported into Unity.

## Scope For The First Pass

- One recording per action group, such as run or jump
- One main target character
- Lightweight tracking and background removal
- Output as PNG sprite sheet plus JSON metadata

## Phase 1: Environment Setup

Manual steps required:

1. Install Python packages:
   `python3 -m pip install -r Tools/SpriteExtract/requirements.txt`
2. Confirm you can run OpenCV with tracker support.
3. Put the source recording under `Tools/SpriteExtract/input/`

## Phase 2: Recording Preparation

You provide:

1. A short recording focused on one action
2. Which action the clip represents, such as `run` or `jump`
3. Whether the background is static or moving
4. Whether you want transparent cutout output or simple rectangular crops

## Phase 3: Character Localization

1. Select the target once with `--interactive-roi` or `--bbox`
2. Track the character across frames with OpenCV tracker
3. Save the tracked crops for review

## Phase 4: Frame Cleanup

1. Use `grabcut` for general-purpose foreground extraction
2. Use `motion` if the camera is fixed and the background is stable
3. Drop near-duplicate frames using pixel-difference threshold
4. Normalize each kept frame onto a fixed canvas size

## Phase 5: Sprite Sheet Build

1. Pack accepted frames into `spritesheet.png`
2. Save frame metadata to `spritesheet.json`
3. Import the sheet into Unity and slice it as `Multiple`

## Phase 6: Review And Iteration

1. Check whether the cutout edges are usable
2. Check whether the frame count is enough for smooth motion
3. Re-run with different `--frame-step`, `--padding`, or `--dedupe-threshold` if needed

## Optional Phase 7: Higher Accuracy Upgrade

Manual installs likely required:

- `rembg`
- `onnxruntime`
- optionally `ffmpeg`

Use this phase only if the first-pass output is not clean enough.

## Deliverables

- `Tools/SpriteExtract/extract_sprites.py`
- `Tools/SpriteExtract/requirements.txt`
- `Tools/SpriteExtract/output/<action>/spritesheet.png`
- `Tools/SpriteExtract/output/<action>/spritesheet.json`

## Current Known Limitation

Without the actual recording, the script is intentionally generic. Final parameter tuning depends on:

- character size in pixels
- camera movement
- occlusion
- background complexity
