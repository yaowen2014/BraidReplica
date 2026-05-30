#!/usr/bin/env python3
from __future__ import annotations

import argparse
import json
import math
import os
from dataclasses import dataclass
from pathlib import Path
from typing import Iterable, List, Sequence

import cv2
import numpy as np
from PIL import Image


@dataclass
class FrameSprite:
    frame_index: int
    bbox: tuple[int, int, int, int]
    image_bgra: np.ndarray


def parse_args() -> argparse.Namespace:
    parser = argparse.ArgumentParser(
        description="Track a character in a gameplay recording and build a sprite sheet."
    )
    parser.add_argument("video", type=Path, help="Input recording path, e.g. capture.mp4")
    parser.add_argument(
        "--output-dir",
        type=Path,
        default=Path("Tools/SpriteExtract/output"),
        help="Output directory for frames, metadata and sprite sheet",
    )
    parser.add_argument(
        "--bbox",
        type=int,
        nargs=4,
        metavar=("X", "Y", "W", "H"),
        help="Initial character bounding box on the first processed frame",
    )
    parser.add_argument(
        "--bbox-json",
        type=Path,
        help="Path to a JSON file with bbox data: {\"x\":..,\"y\":..,\"w\":..,\"h\":..}",
    )
    parser.add_argument(
        "--interactive-roi",
        action="store_true",
        help="Open a picker window on the first processed frame for ROI selection",
    )
    parser.add_argument(
        "--start-frame",
        type=int,
        default=0,
        help="First video frame to process",
    )
    parser.add_argument(
        "--max-frames",
        type=int,
        default=180,
        help="Maximum number of frames to process after start-frame",
    )
    parser.add_argument(
        "--frame-step",
        type=int,
        default=2,
        help="Process every Nth frame to reduce duplicates",
    )
    parser.add_argument(
        "--canvas-size",
        type=int,
        nargs=2,
        default=(96, 96),
        metavar=("WIDTH", "HEIGHT"),
        help="Per-sprite output canvas size",
    )
    parser.add_argument(
        "--padding",
        type=int,
        default=16,
        help="Extra pixels added around the tracked bbox before crop",
    )
    parser.add_argument(
        "--alpha-mode",
        choices=("none", "grabcut", "motion"),
        default="grabcut",
        help="Background removal method. motion works best on fixed-camera recordings.",
    )
    parser.add_argument(
        "--dedupe-threshold",
        type=float,
        default=10.0,
        help="Mean pixel difference threshold for dropping near-identical frames",
    )
    parser.add_argument(
        "--sheet-columns",
        type=int,
        default=6,
        help="How many columns to use in the generated sprite sheet",
    )
    parser.add_argument(
        "--save-debug-frames",
        action="store_true",
        help="Save tracked crop PNGs before sheet packing",
    )
    return parser.parse_args()


def ensure_dir(path: Path) -> None:
    path.mkdir(parents=True, exist_ok=True)


def load_bbox(args: argparse.Namespace, frame_bgr: np.ndarray) -> tuple[int, int, int, int]:
    if args.bbox:
        x, y, w, h = args.bbox
        return int(x), int(y), int(w), int(h)

    if args.bbox_json:
        data = json.loads(args.bbox_json.read_text(encoding="utf-8"))
        return int(data["x"]), int(data["y"]), int(data["w"]), int(data["h"])

    if args.interactive_roi:
        roi = cv2.selectROI("Select Character ROI", frame_bgr, showCrosshair=True, fromCenter=False)
        cv2.destroyWindow("Select Character ROI")
        x, y, w, h = [int(v) for v in roi]
        if w <= 0 or h <= 0:
            raise ValueError("ROI selection was cancelled.")
        return x, y, w, h

    raise ValueError("Provide one of --bbox, --bbox-json or --interactive-roi.")


def create_tracker() -> cv2.Tracker:
    candidates = [
        ("TrackerCSRT_create", cv2),
        ("TrackerKCF_create", cv2),
        ("TrackerMIL_create", cv2),
    ]

    legacy = getattr(cv2, "legacy", None)
    if legacy is not None:
        candidates = [
            ("TrackerCSRT_create", legacy),
            ("TrackerKCF_create", legacy),
            ("TrackerMIL_create", legacy),
        ] + candidates

    for name, namespace in candidates:
        factory = getattr(namespace, name, None)
        if factory is not None:
            return factory()

    raise RuntimeError(
        "No supported OpenCV tracker found. Install opencv-contrib-python for CSRT/KCF support."
    )


def compute_motion_background(
    video_path: Path,
    start_frame: int,
    frame_step: int,
    max_frames: int,
) -> np.ndarray | None:
    capture = cv2.VideoCapture(str(video_path))
    if not capture.isOpened():
        raise RuntimeError(f"Could not open video: {video_path}")

    frames: List[np.ndarray] = []
    capture.set(cv2.CAP_PROP_POS_FRAMES, start_frame)
    processed = 0
    frame_index = start_frame

    while processed < max_frames:
        ok, frame = capture.read()
        if not ok:
            break
        if (frame_index - start_frame) % frame_step == 0:
            frames.append(frame.astype(np.float32))
            processed += 1
        frame_index += 1

    capture.release()
    if not frames:
        return None
    return np.median(np.stack(frames, axis=0), axis=0).astype(np.uint8)


def crop_with_padding(frame_bgr: np.ndarray, bbox: Sequence[int], padding: int) -> tuple[np.ndarray, tuple[int, int, int, int]]:
    height, width = frame_bgr.shape[:2]
    x, y, w, h = [int(v) for v in bbox]
    left = max(0, x - padding)
    top = max(0, y - padding)
    right = min(width, x + w + padding)
    bottom = min(height, y + h + padding)
    return frame_bgr[top:bottom, left:right].copy(), (left, top, right - left, bottom - top)


def to_bgra_with_mask(crop_bgr: np.ndarray, mask: np.ndarray | None) -> np.ndarray:
    rgba = cv2.cvtColor(crop_bgr, cv2.COLOR_BGR2BGRA)
    if mask is None:
        rgba[:, :, 3] = 255
        return rgba
    rgba[:, :, 3] = mask
    return rgba


def make_grabcut_mask(crop_bgr: np.ndarray) -> np.ndarray:
    height, width = crop_bgr.shape[:2]
    mask = np.zeros((height, width), np.uint8)
    inset_x = max(1, width // 8)
    inset_y = max(1, height // 8)
    rect = (inset_x, inset_y, max(1, width - inset_x * 2), max(1, height - inset_y * 2))
    bgd_model = np.zeros((1, 65), np.float64)
    fgd_model = np.zeros((1, 65), np.float64)
    cv2.grabCut(crop_bgr, mask, rect, bgd_model, fgd_model, 5, cv2.GC_INIT_WITH_RECT)
    mask = np.where((mask == cv2.GC_FGD) | (mask == cv2.GC_PR_FGD), 255, 0).astype(np.uint8)
    mask = cv2.medianBlur(mask, 5)
    return mask


def make_motion_mask(crop_bgr: np.ndarray, background_crop_bgr: np.ndarray) -> np.ndarray:
    diff = cv2.absdiff(crop_bgr, background_crop_bgr)
    gray = cv2.cvtColor(diff, cv2.COLOR_BGR2GRAY)
    _, mask = cv2.threshold(gray, 24, 255, cv2.THRESH_BINARY)
    kernel = np.ones((3, 3), np.uint8)
    mask = cv2.morphologyEx(mask, cv2.MORPH_OPEN, kernel)
    mask = cv2.morphologyEx(mask, cv2.MORPH_CLOSE, kernel)
    return mask


def center_on_canvas(image_bgra: np.ndarray, canvas_size: tuple[int, int]) -> np.ndarray:
    canvas_w, canvas_h = canvas_size
    sprite_h, sprite_w = image_bgra.shape[:2]
    scale = min(canvas_w / max(1, sprite_w), canvas_h / max(1, sprite_h))
    scaled_w = max(1, int(round(sprite_w * scale)))
    scaled_h = max(1, int(round(sprite_h * scale)))
    resized = cv2.resize(image_bgra, (scaled_w, scaled_h), interpolation=cv2.INTER_AREA)

    canvas = np.zeros((canvas_h, canvas_w, 4), dtype=np.uint8)
    offset_x = (canvas_w - scaled_w) // 2
    offset_y = (canvas_h - scaled_h) // 2
    canvas[offset_y:offset_y + scaled_h, offset_x:offset_x + scaled_w] = resized
    return canvas


def sprite_difference(a_bgra: np.ndarray, b_bgra: np.ndarray) -> float:
    a_rgb = a_bgra[:, :, :3].astype(np.float32)
    b_rgb = b_bgra[:, :, :3].astype(np.float32)
    a_alpha = a_bgra[:, :, 3:4].astype(np.float32) / 255.0
    b_alpha = b_bgra[:, :, 3:4].astype(np.float32) / 255.0
    a_masked = a_rgb * a_alpha
    b_masked = b_rgb * b_alpha
    return float(np.mean(np.abs(a_masked - b_masked)))


def dedupe_sprites(sprites: Iterable[FrameSprite], threshold: float) -> list[FrameSprite]:
    unique: list[FrameSprite] = []
    for sprite in sprites:
        if not unique:
            unique.append(sprite)
            continue
        if sprite_difference(unique[-1].image_bgra, sprite.image_bgra) >= threshold:
            unique.append(sprite)
    return unique


def trim_transparent_bounds(image_bgra: np.ndarray) -> np.ndarray:
    alpha = image_bgra[:, :, 3]
    ys, xs = np.where(alpha > 0)
    if len(xs) == 0 or len(ys) == 0:
        return image_bgra
    left, right = int(xs.min()), int(xs.max()) + 1
    top, bottom = int(ys.min()), int(ys.max()) + 1
    return image_bgra[top:bottom, left:right]


def save_sprite_sheet(
    sprites: Sequence[FrameSprite],
    output_path: Path,
    canvas_size: tuple[int, int],
    columns: int,
) -> None:
    if not sprites:
        raise RuntimeError("No sprites were extracted; cannot build a sheet.")

    canvas_w, canvas_h = canvas_size
    rows = int(math.ceil(len(sprites) / columns))
    sheet = Image.new("RGBA", (columns * canvas_w, rows * canvas_h), (0, 0, 0, 0))

    for index, sprite in enumerate(sprites):
        x = (index % columns) * canvas_w
        y = (index // columns) * canvas_h
        tile = Image.fromarray(cv2.cvtColor(sprite.image_bgra, cv2.COLOR_BGRA2RGBA))
        sheet.paste(tile, (x, y), tile)

    sheet.save(output_path)


def save_metadata(sprites: Sequence[FrameSprite], output_path: Path) -> None:
    payload = {
        "frame_count": len(sprites),
        "frames": [
            {
                "frame_index": sprite.frame_index,
                "bbox": {
                    "x": sprite.bbox[0],
                    "y": sprite.bbox[1],
                    "w": sprite.bbox[2],
                    "h": sprite.bbox[3],
                },
            }
            for sprite in sprites
        ],
    }
    output_path.write_text(json.dumps(payload, indent=2), encoding="utf-8")


def main() -> None:
    args = parse_args()
    ensure_dir(args.output_dir)
    debug_dir = args.output_dir / "frames"
    if args.save_debug_frames:
        ensure_dir(debug_dir)

    background = None
    if args.alpha_mode == "motion":
        background = compute_motion_background(
            args.video,
            start_frame=args.start_frame,
            frame_step=args.frame_step,
            max_frames=args.max_frames,
        )

    capture = cv2.VideoCapture(str(args.video))
    if not capture.isOpened():
        raise RuntimeError(f"Could not open video: {args.video}")

    capture.set(cv2.CAP_PROP_POS_FRAMES, args.start_frame)
    ok, first_frame = capture.read()
    if not ok:
        raise RuntimeError("Could not read the first frame from the requested start position.")

    initial_bbox = load_bbox(args, first_frame)
    tracker = create_tracker()
    tracker.init(first_frame, tuple(initial_bbox))

    sprites: list[FrameSprite] = []
    total_processed = 0
    current_frame_index = args.start_frame

    while total_processed < args.max_frames:
        if current_frame_index == args.start_frame:
            frame = first_frame
            ok = True
            tracked_bbox = tuple(initial_bbox)
        else:
            ok, frame = capture.read()
            if not ok:
                break
            ok, tracked_bbox = tracker.update(frame)
            if not ok:
                current_frame_index += 1
                continue

        if (current_frame_index - args.start_frame) % args.frame_step != 0:
            current_frame_index += 1
            continue

        crop, expanded_bbox = crop_with_padding(frame, tracked_bbox, args.padding)

        if args.alpha_mode == "grabcut":
            mask = make_grabcut_mask(crop)
        elif args.alpha_mode == "motion":
            if background is None:
                raise RuntimeError("Motion alpha mode requires a computed background.")
            background_crop, _ = crop_with_padding(background, tracked_bbox, args.padding)
            if background_crop.shape[:2] != crop.shape[:2]:
                h = min(background_crop.shape[0], crop.shape[0])
                w = min(background_crop.shape[1], crop.shape[1])
                crop = crop[:h, :w]
                background_crop = background_crop[:h, :w]
            mask = make_motion_mask(crop, background_crop)
        else:
            mask = None

        sprite = to_bgra_with_mask(crop, mask)
        sprite = trim_transparent_bounds(sprite)
        sprite = center_on_canvas(sprite, tuple(args.canvas_size))

        sprites.append(
            FrameSprite(
                frame_index=current_frame_index,
                bbox=expanded_bbox,
                image_bgra=sprite,
            )
        )

        if args.save_debug_frames:
            debug_path = debug_dir / f"frame_{current_frame_index:05d}.png"
            Image.fromarray(cv2.cvtColor(sprite, cv2.COLOR_BGRA2RGBA)).save(debug_path)

        current_frame_index += 1
        total_processed += 1

    capture.release()

    unique_sprites = dedupe_sprites(sprites, args.dedupe_threshold)
    save_sprite_sheet(
        unique_sprites,
        args.output_dir / "spritesheet.png",
        tuple(args.canvas_size),
        args.sheet_columns,
    )
    save_metadata(unique_sprites, args.output_dir / "spritesheet.json")

    print(f"Extracted {len(sprites)} tracked frames")
    print(f"Kept {len(unique_sprites)} unique sprites after dedupe")
    print(f"Sprite sheet: {args.output_dir / 'spritesheet.png'}")
    print(f"Metadata: {args.output_dir / 'spritesheet.json'}")


if __name__ == "__main__":
    main()
