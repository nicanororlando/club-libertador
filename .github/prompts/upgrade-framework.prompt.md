---
agent: 'agent'
description: 'Upgrade an initialized project to a newer Agent OS framework version without losing project-specific instructions'
---

# Upgrade Framework

Input: the target version (default: latest) and the framework source (default: `source` in `.github/agent-os.yml`; ask if empty). Only for `INITIALIZED` projects; otherwise offer `project-init`.

## 1. Fetch

- Read `.github/agent-os.yml` (`version` = local version, `components`)
- **Git source:** clone the target (`git clone --depth 1 --branch v<target> <source> <tmp>/new`) and, if the tag exists, the base (`--branch v<local>` → `<tmp>/base`) for three-way comparison. **Path source:** use it as `new`; there is no base, so every local difference is treated as a possible customization
- Stop if the target isn't newer. Read `CHANGELOG.md` entries after the local version and summarize them; **major** entries list the manual steps they need

## 2. Plan per file class

| Class | Files | Action |
|---|---|---|
| Framework-owned | `instructions/core.instructions.md`, `instructions/workflow.instructions.md`, `playbooks/**`, `templates/**`, `prompts/**`, `agents/**`, `stacks/_template/**`, `stacks/activate.ps1`, `stacks/KEY-CHOICES.md`, `stacks/<profile>/**` for profiles present locally, `CHANGELOG.md`, `agent-os.yml` (only `version`; keep `source`, `initialized`, `components`) | Unchanged locally (equal to base) → replace. Changed locally → three-way merge, conflicts shown to the developer. New files → add |
| Catalog | `stacks/README.md` | Take the new text; keep the local **Status** of every profile; add new profiles as `removed (regenerate from Key choices)` unless the developer wants them |
| Mixed | `copilot-instructions.md`, `README.md` | Take the new unmanaged text; keep the local content of every managed section; add new managed sections with their default content and mark them for `sync-instructions` |
| Activated | `instructions/<component>.*.instructions.md` | For each component whose `profile_version` is older: re-activate the new profile into a scratch copy of the repository with `activate.ps1` and the recorded `values`, diff it against the current files, and propose a merge that keeps project facts (commands, durations, layout, common issues) |
| Workflows | `.github/workflows/*.yml` created from templates | Diff old vs new template and propose the same change in the workflow; never overwrite project-specific steps |
| Project-owned | `.agent-os/**`, application code, `skills/` edits | Never touch (skills shipped by a profile follow that profile) |

## 3. Review ⏸

Show the changelog summary, the plan grouped by class (replace, merge, conflict, add, propose), and any manual steps from major versions. Wait for approval; apply only approved items.

## 4. Apply and validate

Apply, then run the checks from step 4 of `.github/playbooks/self-maintenance.md`. Update `.github/agent-os.yml`: `version`, and `profile_version` for each re-activated component. Delete `<tmp>`.

## 5. Commit

`chore: upgrade agent os to v<target>`, then push (per `workflow.instructions.md`). The summary lists what was replaced, merged, skipped, and anything left for `sync-instructions`.
