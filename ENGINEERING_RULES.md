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

## Document Placement Rule

This rule applies to every document created in this repository — execution plans, PRDs, analysis and diagnosis write-ups, technical knowledge notes, collaboration guidelines, prompt templates, and any other Markdown or reference image that is not itself source code or a rule file.

The repository root is not a document location. The root holds Unity project files, generated `.csproj` output, `AGENTS.md`, and `ENGINEERING_RULES.md`. A plan written next to those files cannot be found by type, cannot be routed to a reader, and accumulates one more root document every task. Documents live in the `Docs/` tree, in the subdirectory that matches their type.

### Required constraints

1. Every new document is created under `Docs/<type>/`, and the directory is chosen by the document's type, not by the Issue, PR, or session that produced it.
2. The type directories are:
   1. `Docs/ImplementationPlans/` — 执行计划、实现方案、迁移方案、修复计划、根因分析与方案对比，即 `ENGINEERING_RULES.md` 的 `Commit Message Rule` 中提到的“计划文档”
   2. `Docs/PRD/` — 产品需求文档；命名与迁移规则见 `Docs/PRD/README.md`
   3. `Docs/Knowledge/` — 可复用技术知识点沉淀，例如 2D 摩擦与重力、快照状态分析、Shader 推导
   4. `Docs/Guidelines/` — 多人协作约定，例如美术入项说明、碰撞约定
   5. `Docs/Prompts/` — 图像、代码等生成用的提示词模板
   6. `Docs/Images/` — 被上述文档引用的图片资源
3. Do not create a `.md` file in the repository root. If the type does not fit any existing subdirectory, create a new subdirectory under `Docs/` with a short, aspect-based English name and register it in `Docs/README.md`; do not fall back to the root.
4. Scratch material that is not a repository document — throwaway probe scripts, one-off notes — goes to `.codex_tmp/` and is deleted before the task ends. It never becomes a root document, and `.codex_tmp/` is never the final home of anything worth keeping.
5. Each document type has exactly one home. Rules, workflows, and skills stay in `.agent/`; per-knowledge-check `README.md` files stay in `Assets/KnowledgeChecks/Checks/KCXXX_Name/`; PRD body text stays in `Docs/PRD/` and is not duplicated into a check directory.
6. Name a new document `<Subject>_<Type>.md`, using the Issue or KC number as the prefix when one exists, for example `Docs/ImplementationPlans/Issue205_UsedKey_ImmuneRewindHistoricalRestore_FixPlan.md`. Existing names are not renamed for style alone.
7. A document referenced by a published commit message or a GitHub Issue keeps its path. Those references cannot be edited afterwards, so a document is not moved or renamed once it is published; write new documents to the correct directory in the first place.
8. Documents already in the repository root are grandfathered and stay where they are until the user asks for that specific move. Do not sweep them into `Docs/` on your own initiative, because their published commit-message and Issue references would break.

### Review checklist

Before finishing any task that produced or updated a document, verify:

1. Is every new document under `Docs/<type>/`, with the directory matching the document's type rather than the task that created it?
2. Did anything new land in the repository root?
3. Are scratch files in `.codex_tmp/`, and are they gone before the task ends?
4. If the path of an existing document changed, does anything published still point at the old path?

## Commit Message Rule

This rule applies to every commit created in this repository.

A commit message travels with the clone, cannot be edited afterwards, and is the only record that survives an Issue being deleted, transferred, or made inaccessible. That makes it the wrong place for detail that changes as understanding evolves — reproduction steps, probe logs, per-case measurement tables — and the right place for the durable minimum: what the problem was, what was decided, and how the change was verified. The long form belongs to the GitHub Issue, or for work without an Issue to the knowledge-check or planning document kept in the repository.

### Required constraints

1. The subject line is `<type>(<scope>): <observable result>`, with the Issue number appended when one exists, for example `fix(rewind): 炮台敌人回溯后水平速度被重置 (#198)`. Keep it under 72 characters and describe the user-visible effect rather than the implementation.
2. The body holds at most three short blocks: root cause, key decision or trade-off, verification result. Verification is a one-line conclusion, not the measurement series behind it.
3. Body budget: 10 lines, about 800 bytes. Anything beyond that goes into the Issue or the referenced document, which the body points at by number or path.
4. One source of truth per fact. Do not copy tables, per-case measurements, or step-by-step investigation logs out of the Issue or document into the commit message; the two copies drift and nothing keeps them in sync.
5. When no Issue exists — knowledge-check work, rule and documentation changes, Unity serialization churn — the long form lives in the repository document, filed under `Docs/<type>/` by the `Document Placement Rule`. Reference it explicitly by path, for example `详见 Docs/ImplementationPlans/Issue205_UsedKey_ImmuneRewindHistoricalRestore_FixPlan.md`.
6. Use `Fixes #NNN` when the change completes the Issue, so it closes on merge. A plain `#NNN` mention creates a cross-reference without closing it.
7. Exception: changes that must stay documented even if the tracker disappears — serialization format changes, rule changes, destructive migrations — may use a longer body. Raw data tables still stay in the referenced document.
8. Never rewrite published history to shorten existing commit messages. This rule applies to new commits only.

### Review checklist

Before committing, verify:

1. Is the subject line under 72 characters, and does it describe an observable result?
2. Does the body fit in three blocks and stay inside the line budget?
3. Would any sentence in the body need to change once a later commit changes this behavior? If so, it belongs in the Issue or the document.
4. Does the long-form document for the summarized data exist, and does the body reference it?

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
