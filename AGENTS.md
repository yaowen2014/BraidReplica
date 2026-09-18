# Unity2DDemo Agent Instructions

This repository is a Unity 2D knowledge-check project, not a bug-repro repository.

## Rule Sources

Before doing any task, read these in order:

1. `ENGINEERING_RULES.md` — hard engineering constraints, including movement authority, Unity builder preservation, and GitHub access.
2. `.agent/rules.md` — rule entry point; it lists the per-topic rules and workflows to read next.
3. The topic-specific files under `.agent/rules/` and `.agent/workflows/` referenced by that entry point.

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
