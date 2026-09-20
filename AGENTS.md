# Unity2DDemo Agent Instructions

This repository is the Unity 2D game BraidReplica: World2 / World3 levels, the player controller, enemies, the rewind system, plus a knowledge-check verification suite under `Assets/KnowledgeChecks/`.

Two kinds of work are normal here:

1. **Gameplay work driven by GitHub Issues** — one Issue per problem, with reproduction steps, root cause, and verification data recorded in the Issue.
2. **Knowledge-check scenes for single concepts** — kept under `Assets/KnowledgeChecks/Checks/KCXXX_Name/` and following `.agent/rules/validation-principles.md` and `.agent/rules/directory-structure.md`.

The `IssueXXX` / `repro case` naming prohibition applies to knowledge-check directories only; Issue-driven bug fixing elsewhere in the repo is expected.

## Rule Sources

Before doing any task, read these in order:

1. `ENGINEERING_RULES.md` — hard engineering constraints, including movement authority, Unity builder preservation, GitHub access, and where new documents are filed.
2. `.agent/rules.md` — rule entry point; it lists the per-topic rules and workflows to read next.
3. The topic-specific files under `.agent/rules/` and `.agent/workflows/` referenced by that entry point.

New documents — execution plans, analyses, PRDs, knowledge notes — go under `Docs/<type>/`, never in the repository root. See the `Document Placement Rule` in `ENGINEERING_RULES.md` and `Docs/README.md`.

## GitHub CLI Pre-Approval Rule

This applies to every task that touches GitHub.

`gh` commands are pre-approved in this project. Run them without asking the user for confirmation, for reads and for writes the task requires.

1. Start the command with `gh` and run it with escalated (non-sandboxed) execution. GitHub needs the network, the sandbox blocks it, and the persistent `["gh"]` prefix rule makes the escalation silent.
2. Keep shell operators out of the command: no `|`, `&&`, `;`, `>`, `<`, `$(...)`, `` `...` ``, `$'...'`, env assignments, or globs. Any of them voids prefix matching and forces a per-command confirmation prompt.
3. Use `--json` with `-q/--jq` for structured output. Do not pipe `gh` into `head`, `grep`, `sed`, or `jq`.
4. For long bodies, write the text to a file and pass `--body-file PATH`. Do not inline `--body $'...'`.
5. Pre-approval is not unlimited authority: still ask before destructive or irreversible remote actions the task did not request, such as closing, deleting, transferring, merging, or force-pushing.
6. Always pass `--repo OWNER/REPOSITORY` when the target repository is not unambiguous from the current checkout.
7. If `gh` fails from missing auth, an invalid or expired token, or insufficient permission, report the exact error and stop. Do not fall back to `curl` or web scraping.

The detailed rule text lives in `ENGINEERING_RULES.md` under "GitHub CLI Pre-Approval Rule".
