# KC035 Static Background Image

## Purpose

This Knowledge Check validates the minimum static background image integration defined by issue [#52](https://github.com/yaowen2014/BraidReplica/issues/52).

## Covered Asset

1. `Assets/Images/world2-bg.jpg`

## What The Builder Creates

1. A dedicated validation scene at `Scenes/KC035_StaticBackgroundImage.unity`
2. A player, rewind manager, camera follow setup, and simple traversal space
3. A `BackgroundRoot/StaticBackground` hierarchy under the main camera
4. A `SpriteRenderer` that renders the background behind gameplay objects

## Validation Checklist

1. The background is visible when the scene starts.
2. The background remains stable while the player moves and the camera follows.
3. The background stays behind the player, platforms, and other gameplay visuals.
4. The camera can reach both movement boundaries without exposing blank screen edges.
5. Time rewind and normal gameplay still behave as expected.

## Rebuild Entry

Use `Tools/KC035/Build Or Rebuild Static Background Image Validation Scene`.
