# KC050 - Player Slope Traversal

This standalone scene verifies that the production Player prefab moves smoothly over a continuous 25° slope.

## Run

Open `Scenes/KC050_PlayerSlopeTraversal.unity` and enter Play mode. Hold `D` / Right Arrow to move uphill, then hold `A` / Left Arrow to move downhill.

## Acceptance criteria

- The player remains grounded while crossing the slope in either direction.
- The sprite remains visually attached to the slope; no repeated vertical bounce or flicker occurs.
- The on-screen diagnostics report the current grounded ratio and the observed vertical movement values.

Use **Tools > KC050 > Build Or Rebuild Player Slope Traversal** to recreate the scene and its generated sprite asset.
