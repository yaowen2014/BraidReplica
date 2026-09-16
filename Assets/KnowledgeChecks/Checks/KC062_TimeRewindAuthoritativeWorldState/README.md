# KC062: Authoritative World State

Use `Tools/KC062/Build Authoritative World State Scene` to recreate the scene.

The scene currently contains these deterministic stations:

- cloud platforms and their V2 particle visuals;
- projectile and cloud-platform generators for runtime lifecycle restoration;
- player, patrol enemy, key, doors, lever, and moving platform for relations and derived state;
- `IgnoreTimeRewind`, parallax, and background music presentation channels.

The Builder intentionally owns asset creation, scene saving, and coverage construction. The `KC062GeneratedSceneAssetExists` editor test verifies that its generated scene is present without changing the active scene. Its F10 Play Mode probe validates a fixed-frame direct target restore, resolved global-channel inspection, live lifecycle materialization, and future-branch truncation.

In Play Mode, `F6` records the manager's current resolved global frame; `F8` directly materializes that retained frame; `F7` compares the resolved entity lifecycle set; `F9` resumes normal time and verifies that the later future frame was discarded by the new branch.

`F10` runs the same minimal sequence automatically: capture a target frame, wait 12 physics frames, directly restore the target, compare lifecycle state, resume normal time, and verify future-branch truncation.

The scene disables `PlayerDeathWorldFreezeController`: a demonstration-player death must not pause global fixed-frame capture and make this focused probe nondeterministic. Death-freeze behavior has its own dedicated coverage.
