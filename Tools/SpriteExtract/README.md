# Sprite Extraction Tool

This tool extracts a moving character from a gameplay recording and builds a sprite sheet.

## What It Does

1. Opens a gameplay recording.
2. Lets you define the character region once.
3. Tracks that region across frames.
4. Crops each tracked pose.
5. Removes as much background as possible with a lightweight method.
6. Deduplicates near-identical frames.
7. Packs the remaining frames into a sprite sheet.

## Manual Installs Required

The current workspace does not have the required Python packages installed.

Install them manually:

```bash
python3 -m pip install -r Tools/SpriteExtract/requirements.txt
```

If your environment is missing tracker support, reinstall `opencv-contrib-python`.

## When This Tool Works Well

- The recording shows one main character.
- The character is visible most of the time.
- The camera is mostly static or only slightly moving.
- The recording focuses on one action clip at a time, such as run or jump.

## When You Will Need A Stronger Pipeline

- The background is very busy.
- Multiple characters overlap.
- The camera follows the player aggressively.
- You need clean transparent edges for production art.

In those cases, add a model-based segmentation stage later. Good options are `rembg` or a SAM-based workflow, but they are intentionally not part of this first pass.

## Recommended Workflow

### 1. Save the recording

Place the source video somewhere under the project, for example:

`Tools/SpriteExtract/input/run.mp4`

### 2. Pick the character region

Use one of these:

- `--interactive-roi` if you have a local desktop session
- `--bbox X Y W H` if you already know the coordinates

### 3. Run extraction

Example with manual bbox:

```bash
python3 Tools/SpriteExtract/extract_sprites.py \
  Tools/SpriteExtract/input/run.mp4 \
  --output-dir Tools/SpriteExtract/output/run \
  --bbox 420 180 80 96 \
  --start-frame 0 \
  --max-frames 120 \
  --frame-step 2 \
  --alpha-mode grabcut \
  --save-debug-frames
```

Example with interactive ROI:

```bash
python3 Tools/SpriteExtract/extract_sprites.py \
  Tools/SpriteExtract/input/run.mp4 \
  --output-dir Tools/SpriteExtract/output/run \
  --interactive-roi \
  --max-frames 120 \
  --frame-step 2
```

### 4. Review output

The script writes:

- `spritesheet.png`
- `spritesheet.json`
- `frames/*.png` if `--save-debug-frames` is enabled

### 5. Import into Unity

1. Copy `spritesheet.png` into `Assets/Images/Characters/...`
2. Set `Texture Type` to `Sprite (2D and UI)`
3. Set `Sprite Mode` to `Multiple`
4. Slice the sheet using the same canvas size you passed to the script
5. Build `Idle`, `Run`, `Jump` clips from the sliced frames

## Suggested Recording Rules

- Record one move set per clip
- Keep the character centered if possible
- Avoid HUD overlap
- Avoid motion blur
- Record at 30 or 60 FPS
- Use a plain background if you can stage the animation in a test scene

## Next Upgrade Path

If you later want better cutouts, extend this pipeline in this order:

1. Add a manual keyframe accept/reject step.
2. Add segmentation refinement with `rembg` or SAM.
3. Add automatic action clustering to split `run`, `jump`, `idle`.
4. Add export into Unity-ready animation folders.
