---
agent: 'agent'
description: 'Detect drift between the project and its instructions (components, stacks, commands, structure, CI, environments, architecture) and apply an approved update'
---

# Sync Instructions

Follow `.github/playbooks/self-maintenance.md`. Input: what changed (for example "add a .NET orders service at services/orders-svc", "extract billing into a service"), a spec's approved Instruction Impact, or nothing (full scan).

1. **Preflight:** if the status is `UNINITIALIZED`, offer `project-init` instead. Read `architecture.md`, `tech-stack.md`, `delivery.md`, and the managed sections
2. **Detect** each difference between the instructions and reality:

   | Check | Reality | Target |
   |---|---|---|
   | Components | Component folders, manifests, `architecture.md` | `components` section, `<component>.*` files |
   | Commands & gate | Scripts, build files, CI workflows | `commands` section, overview, definition of done |
   | Stack & versions | Manifests, lockfiles | `tech-stack.md`, overview tables |
   | Layout | Folders inside components | `structure` section, overview layout |
   | Delivery | `deploy.yml`, environments, variables and secret names | `environments` section, `delivery.md` |
   | Architecture | `architecture.md`, decisions, cross-component calls | `overview` section |
   | Known issues | Recent failures and workarounds | `common-issues` section |

3. **Plan:**
   - **New component:** confirm the name, folder, kind, and profile. Use the profile if it exists; regenerate it from `.github/stacks/KEY-CHOICES.md` if it was removed; create it from `_template/` if none fits. Plan the activation (`activate.ps1`, `.github/stacks/README.md`) and its `agent-os.yml` entry, an ADR, an `architecture.md` row, `automation` specs for its flows or endpoints, its CI workflow, and a "Skeleton" roadmap item
   - **Removed component:** delete its `<component>.*` files, its rows, and its `agent-os.yml` entry (keep its specs)
   - **Architecture change:** an ADR plus an `architecture.md` update, following the playbook's Evolution section
   - **Changed facts:** precise edits in the managed sections and component files
4. **Approve ⏸:** changes in a spec's approved Instruction Impact are already approved, so apply them. Show everything else as a diff (file → section → before/after, reason) and wait. Record rejected items
5. **Apply:** only managed sections, `<component>.*` files, `.agent-os/product/*`, `.github/stacks/`, and `.github/agent-os.yml`. Change core files only on an explicit request
6. **Validate:** as in step 4 of the self-maintenance procedure
7. **Commit and push:** `docs: sync agent instructions`, or inside the calling spec's commit
8. **Summary:** the applied changes per file, rejected or deferred items, ADR ids, and the next step
