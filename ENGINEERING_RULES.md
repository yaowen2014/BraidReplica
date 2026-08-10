# Engineering Rules

## GitHub Issue Access Rule

This rule applies whenever a task requires reading a GitHub Issue.

1. Read Issue content with the GitHub CLI (`gh`), using `gh issue view` and, when discussion context is needed, `--comments`.
2. Specify `--repo OWNER/REPOSITORY` whenever the target repository is not unambiguous from the current checkout.
3. Do not use `curl` to retrieve GitHub Issue content from either GitHub web pages or the GitHub API.
4. If `gh` cannot read the Issue because it is unavailable, unauthenticated, unauthorized, or the Issue cannot be found, report the exact failure and ask for the required access or Issue content. Do not fall back to `curl`.

## Movement Authority Rule

This rule applies to the entire project.

For any movable object, position, rotation, velocity, and physics simulation state must have exactly one active writer at a time.

### Required constraints

1. Only one system may own movement state at a given moment.
2. Any non-owner system must be read-only, or must request state changes through the owner.
3. Physics-driven gameplay, rewind, replay, cutscenes, knockback, teleport, AI patrol, and manual transform correction must never write movement state in parallel.
4. During rewind or replay, the rewind or replay system becomes the sole authority and physics simulation must remain disabled for the duration of that ownership.
5. During normal physics gameplay, movement must be driven through `Rigidbody2D` and not concurrently through direct `Transform` writes.
6. Ownership transitions must be explicit: disable the previous writer first, then enable the new writer.
7. When ownership returns to gameplay, restore the final authoritative state first, then re-enable the gameplay movement system.

### Unity-specific guidance

1. Do not let `Transform.position` and `Rigidbody2D` simulation both drive the same object in the same mode.
2. Do not toggle `body.simulated` back on inside per-frame rewind or replay application code.
3. If an object supports multiple movement modes, represent ownership explicitly with a state such as `Gameplay`, `Rewind`, `Replay`, `Cutscene`, or `Dead`.
4. Any system that temporarily takes ownership of movement must also own the restore path back to gameplay.

### Review checklist

Before merging movement-related code, verify:

1. Which system is the current movement authority for this object?
2. Is any other system still writing position, rotation, velocity, or simulation state?
3. Does mode switching disable the old writer before the new writer starts?
4. Does rewind, replay, or cutscene logic keep physics disabled for the full duration of takeover?
5. Does the object return to gameplay with a single clear owner?
