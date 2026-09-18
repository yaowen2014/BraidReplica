# KC064 - Steep Slope Blocking

This standalone scene verifies that the production Player prefab cannot walk up a slope
steeper than `PlayerController.maxWalkableSlopeAngle` (default 50 degrees).

Before the fix the player climbed any slope between the walkable limit and a vertical
wall. Ground detection rejected those surfaces, so the player read as airborne, but
Physics2D turned the horizontal push into a surface-tangent climb. See issue #208.

## Run

Open `Scenes/KC064_SteepSlopeBlocking.unity` and enter Play mode.

1. Press `1` to place the player in front of the 30 degree station.
2. Hold `D` / Right Arrow and watch the player walk up the ramp.
3. Repeat with `2` through `6` for the remaining stations.
4. Press `0` to clear the recorded results.

## Acceptance criteria

- Stations 1 and 2 (30 and 45 degrees) are climbed: the player reaches the ramp top.
- Stations 3, 4 and 5 (55, 70 and 88 degrees) never raise the player: the recorded peak
  stays within 0.15 units of the start height.
- Station 6 (90 degree wall) behaves like a wall: the player is blocked and is not lifted.
- The on-screen summary reports `PASS` for every station that was visited.
- Jumping still works normally, including while pressed against the 90 degree wall.

Station 5 (88 degrees) and station 6 (90 degrees) are controls. The climb effect fades as
the surface approaches vertical because the tangent loses its horizontal component, so
those stations also passed before the fix. Stations 3 and 4 are the ones that fail
without the fix: the player climbed to the ramp top while `IsGrounded` stayed false.

Use **Tools > KC064 > Build Or Rebuild Steep Slope Blocking** to recreate the scene and
its generated sprite asset.
