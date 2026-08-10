# KC051 — SolidTerrain2D

This independent KnowledgeCheck validates the reusable `SolidTerrain2D` static-terrain prefab.

## Run

Open `Scenes/KC051_SolidTerrain2D.unity` and enter Play mode. Move the player with `A`/`D` or the arrow keys. The projectile travels toward the irregular terrain sample when simulation begins.

To regenerate the prefab, material, and scene, use **Tools > KC051 > Build Or Rebuild SolidTerrain2D**.

## Acceptance checks

1. The player stays grounded while traversing the folded slope in either direction.
2. The convex-platform top and edges block and support the player without visible jitter or penetration.
3. The player cannot enter the concave corner or the interior of any terrain sample.
4. The irregular top provides continuous ground support across its profile.
5. The projectile deactivates after hitting the `SolidTerrain2D` target, proving `SolidObstacleMarker` recognition.

`SolidTerrain2D` uses one closed, non-self-intersecting `PolygonCollider2D` path. Its `Visual` child is deliberately separate from the collision component so terrain art can be changed without changing gameplay collision.
