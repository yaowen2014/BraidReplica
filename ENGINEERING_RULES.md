# Engineering Rules

## GitHub CLI Pre-Approval Rule

This rule applies to every task that reads from or writes to GitHub.

`gh` commands are pre-approved for this project. Run them without asking the user for confirmation, both for reads (`gh issue view`, `gh pr view`, `gh api`, `gh run view`) and for writes the user requested or the task requires (`gh issue create`, `gh issue edit`, `gh issue comment`, `gh pr create`, `gh pr comment`).

The exemption is a prefix rule, so the invocation shape decides whether it applies. Follow this shape; otherwise each call falls back to a per-command confirmation.

1. Start the command with `gh` and run it outside the sandbox. GitHub access needs the network, and the sandbox blocks it, so `gh` must be launched with escalated execution. The persistent rule makes that escalation silent — no prompt is shown to the user.
2. Keep the command free of shell operators. No pipeline `|`, no `&&`/`;`, no redirection `>`/`<`, no command substitution `$(...)` or `` `...` ``, no `$'...'` strings, no environment assignments, and no globs. Any of these makes the whole command ineligible for prefix matching, which is what produces a confirmation prompt.
3. Get structured output from `gh` itself, not from the shell: use `--json` with `-q/--jq`. Never pipe `gh` into `head`, `grep`, `sed`, or `jq`.
4. For long text such as an Issue or PR body, write the text to a file first, then pass `--body-file PATH`. Do not build the body inline with `--body $'...'`.
5. Pass `--repo OWNER/REPOSITORY` whenever the target repository is not unambiguous from the current checkout.
6. Pre-approval is not unlimited authority. Still ask the user before destructive or irreversible remote actions that the task did not request, such as closing, deleting, transferring, merging, force-pushing, or rewriting a branch or Issue owned by someone else.
7. Verified shape: `gh issue list --repo yaowen2014/BraidReplica --limit 2` runs with escalated execution and produces no confirmation prompt, because it matches `prefix_rule(pattern=["gh"], decision="allow")` in `~/.codex/rules/default.rules`. Keep that rule in place so the exemption survives across sessions.
8. If `gh` fails because it is unavailable, unauthenticated, has an invalid or expired token, or lacks permission, report the exact error and stop. Do not silently fall back to `curl` or to web scraping.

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

## Unity Builder Preservation Rule

This rule applies to every Editor builder, generator, migration, and validation-scene setup tool that creates or updates Unity assets.

1. The normal Builder command is non-destructive: it may create a missing asset, node, or component, but it must not recreate an existing Prefab or Scene from a blank root.
2. When a Prefab already exists, load its contents, find the explicitly managed nodes and components, and only add missing items or change the exact nodes required by an approved migration.
3. Existing `Transform` values and serialized Inspector values are artist-authored data. Do not write defaults back to existing objects, including position, rotation, scale, sprite assignment, material, sorting, or component fields.
4. Apply defaults only to newly created assets, nodes, or components. A reference repair may update only the missing reference it repairs.
5. A migration may add, remove, or alter only its explicitly named target. It must preserve sibling nodes, child nodes, components, Prefab overrides, and unrelated serialized values.
6. Full reconstruction is exceptional. It requires a separately named destructive command, a clear list of affected assets, and explicit user confirmation before it runs.
7. Validation scenes follow the same rule: create a missing scene, but leave an existing scene and its manually tuned instances unchanged unless the user explicitly requests a scoped migration.
8. Before running a Builder against an existing asset, verify that the update path preserves existing authored values. Do not use a production Prefab as the first preservation test.

## Global Editor State Rule

This rule applies to every script, tool, probe, and test that runs inside the Unity Editor, including temporary diagnostics written by an agent.

Unity engine state such as `Time.timeScale` and `AudioListener.pause` is global and is not reset when Play Mode starts. Leaving it modified silently freezes the next Play session: `FixedUpdate` stops running (the player floats, enemies freeze) while `Update` keeps running, so the scene looks stuck rather than paused, and input that is read in `Update` still responds.

### Required constraints

1. Any code that changes `Time.timeScale` or `AudioListener.pause` must restore the previous value before it finishes.
2. Temporary and diagnostic code must restore that state inside a `finally` block, so an exception or an early return cannot leave it modified.
3. Do not use `Time.timeScale = 0` to freeze a scene for inspection. Prefer a method with no global side effect; when freezing is unavoidable, restore the value explicitly and verify it afterwards.
4. Production pause logic must go through `GamePauseService`. Do not write `Time.timeScale` directly from gameplay code.
5. `PlayModeTimeScaleGuard` clears this state when Play Mode starts and when it ends. It is a safety net, not a licence to skip restoration.

### Review checklist

Before finishing any task that ran the editor, verify:

1. Is `Time.timeScale` back to `1`?
2. Is `AudioListener.pause` back to `false`?
3. Is the editor out of Play Mode, and is the scene the user had open still the active one?
4. Did any temporary script modify global state without a `finally` restore?
