# Playbook: Self-Maintenance (keeping the instructions true)

Instructions that no longer match the code are worse than none, because agents trust them. Workflows follow this playbook whenever they change instructions.

## Who may change what

| Area | Changed by | How |
|---|---|---|
| `agent-os:managed` sections of `copilot-instructions.md` and `README.md` | `project-init`, `sync-instructions` | Only the content between `<!-- agent-os:managed:begin X -->` and `<!-- agent-os:managed:end X -->` |
| `.github/instructions/<component>.*` | `project-init`, `sync-instructions` | Activation from `.github/stacks/`, or project facts (commands, layout, durations, issues) |
| `.agent-os/product/*` | Init, spec workflows, `product-advisor`, `sync-instructions` | Follow each file's template; decisions are appended, never rewritten |
| `.github/stacks/` | `project-init` (prune), `sync-instructions` (regenerate or add a profile) | `.github/stacks/README.md` |
| `.github/agent-os.yml` | `project-init`, `sync-instructions`, `upgrade-framework` | Framework version, source, and components with their profile versions and values |
| Core: `core` and `workflow` instructions, unmanaged sections, playbooks, templates, agents, prompts | `upgrade-framework`, or an explicit developer request | Never as a side effect of other work |

## Drift triggers

A component, module, stack, data store, or environment is added, removed, renamed, or moved; a command, script, port, tool version, or gate step changes; a folder convention changes; a CI workflow is added or changed; a recurring problem gets a workaround (**Common Issues**); measured durations or test counts drift.

## Procedure

1. **Detect:** compare the instructions with reality (manifests, scripts, folders, workflows, `architecture.md`, `delivery.md`)
2. **Propose:** a grouped diff (file → section → before/after), with a reason per change
3. **Approve:** apply only approved changes. Instruction Impact listed in an approved spec counts as approved: *Before implementation* items run as the spec's first parent task, *After implementation* items as its last. Drift found during execution goes into the completion summary
4. **Validate:** no unfilled placeholders in generated content (each profile's declared placeholders, case-sensitive, plus regex `<[a-z][a-z-]*>` and `_Set by`); LF line endings; balanced managed markers; valid `applyTo` globs; links resolve
5. **Commit:** `docs: sync agent instructions` (or inside the spec's parent-task commit), then push

## Never

- Delete or rename a managed marker, or edit outside managed sections during a sync
- Weaken a rule to make a change pass; raise the conflict instead
- Write rules for code that doesn't exist yet
- Copy secrets, credentialed URLs, or personal data into instructions
