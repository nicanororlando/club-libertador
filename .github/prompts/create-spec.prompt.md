---
agent: 'agent'
description: 'Create a feature spec package (spec, spec-lite, technical spec, optional API/schema sub-specs, tasks) through an interactive planning conversation'
---

# Create Spec

The output goes to `.agent-os/specs/YYYY-MM-DD-<name>/`: `spec.md`, `spec-lite.md`, `sub-specs/technical-spec.md`, optionally `sub-specs/api-spec.md` and `sub-specs/database-schema.md`, and `tasks.md`. `<name>` is kebab-case, at most 5 words; the date is today's from context. Stop after `tasks.md` unless the caller continues with execution.

## 1. Agree on the feature

- If the status is `UNINITIALIZED`, stop and offer `project-init`
- **"what's next?":** suggest the first unchecked item in `roadmap.md` and wait for approval. Otherwise accept the description as given
- Read whatever isn't in context yet: `mission-lite.md`, `tech-stack.md`, `architecture.md`, and the `<component>.overview.instructions.md` of each affected component. Its **Spec & Task Requirements** apply to this spec
- **Skeleton** roadmap items: the plan is the **Skeleton** section of `.github/stacks/<profile>/profile.md`; **Harden** items: the component's **Known deviations**

## 2. Research before designing

- **Precedent:** grep the affected components for 1-2 domain nouns (including variants in the project's languages). Report "Found [term] in [files]; following that pattern" or "Searched [paths] for [term]: none"
- **Abstraction:** if the roadmap shows this is the first of a recurring pattern, design the generic abstraction now
- **Architecture impact:** a new, split, or removed component or module; a new data store, broker, or stack; a new communication path; a breaking contract change; a style change. If any applies, explain the options, draft an ADR with the developer, and wait for approval
- **Security impact:** authentication or authorization, personal data, input handling, files, external calls, payments, or secrets. If any applies, threat-model it with `.github/playbooks/security.md`; cite the sections of `.agent-os/product/security.md` that apply instead of restating them, and add a row there when the spec introduces a new threat or control
- **Dependency check:** everything the spec uses (endpoints, fields, modules and their public interfaces, fixtures, infrastructure, identities, permissions, enum values) is created by this spec or by an earlier one in the roadmap's execution order; otherwise add it here or propose a reorder
- **Order and model:** `Order` is the spec's position in the roadmap's execution order. `Model: strong` when the spec builds authentication, authorization or tenant isolation, money or other irreversible flows, agents and their tools, or infrastructure identities and secrets; otherwise `standard` (a mid-tier model is enough)
- **Delivery impact:** new configuration or secrets per environment, migrations, infrastructure (`hosting.md`), new automation flows, observability (spans, metrics, alerts per `observability.md`)
- **Test impact:** contract changes (breaking-change check), hot endpoints needing a k6 script, test data needs (`.github/playbooks/testing.md`)
- **AI impact:** new prompts, models, tools, or data sources: pattern, limits, eval cases, and LLM/agentic risks (`.github/playbooks/ai.md`)
- Ask numbered questions only for real gaps in scope or behavior

## 3. Write

**Lean writing** (specs are re-read on every execution): state each fact once, in the file that owns it: stories and deliverables in `spec.md`, decisions and exact values in `technical-spec.md`, steps in `tasks.md`. Don't restate rules from instructions or product docs; cite them. Use one-line stories, terse bullets, and no boilerplate sections. Cite reference files by path and line range instead of copying them. A handful of routes or collections can live as tables in `technical-spec.md` instead of separate `api-spec.md`/`database-schema.md` files.

**spec.md**

```markdown
# Spec: [Name]
> Created: YYYY-MM-DD · Status: Planning · Order: [NN | n/a] · Model: [standard | strong] · Roadmap: [item | n/a]
## Overview
[1-2 sentences: the goal]
## User Stories
### [Title]
As a [user], I want [action], so that [benefit]. [Workflow details]   (1-3 stories)
## Scope
1. **[Feature]** - [one sentence]   (1-5)
## Out of Scope
- [...]
## Expected Deliverable
1. [An outcome verifiable in a browser, with an API request, or by tests; name the environments]   (1-3)
```

**spec-lite.md:** 1-3 sentences on the goal.

**sub-specs/technical-spec.md** (include the optional sections only when they apply)

```markdown
# Technical Spec: [Name]
## Requirements
- [Specific, testable; real paths and names]
## Affected Components
- [component] ([profile]) at [path]: [what changes]
## Existing Pattern Reuse
- [Precedent result; abstraction decision with roadmap evidence]
## Security (optional)
- Assets · entry points · trust boundaries · abuse cases → mitigations (OWASP ids), each with a test
## Delivery (optional)
- Variables and secrets per environment (names only) · migrations · infrastructure changes · automation specs and tags · k6 scripts · spans, metrics, and alerts
## Instruction Impact (optional)
### Before implementation
- [ADR, architecture.md, profile activation, scopes, registration]
### After implementation
- [Measured commands, durations, test counts, layout, CI facts]
## External Dependencies (optional)
- **[package]**: purpose · justification · license · maintained · no known high/critical vulnerabilities
## Open Questions (optional)
- [Never replace an unresolved value with a "closest" guess]
```

**api-spec.md** (when endpoints change): follow `api-conventions.md` and the component's `api-standards`. For each endpoint give the method and path, purpose, handler, auth (scopes and the resource rule), parameters with limits, the response, and **every** status code.

**database-schema.md** (when stored data changes): use the component's data-store conventions. Cover entities, fields, keys and public ids, every index, concurrency, and a backward-compatible migration.

## 4. Review ⏸

List the files and ask for a review. Revise until approved. Approving the spec also approves its Instruction Impact. When several specs were planned in one session, run a cross-spec coherence review first (the `rubber-duck` agent or a second model): missing dependencies in execution order, contradictions between specs and product docs (enums, permissions, limits, environments, which component verifies what), and leftovers from replaced decisions.

## 5. tasks.md

```markdown
# Tasks: [Name]
- [ ] 1. [Parent task]
  - [ ] 1.1 Write tests for [...]
  - [ ] 1.2 [Implementation step]
  - [ ] 1.N Verify all tests pass
```

- 1-5 parent tasks (skeleton specs up to 7), at most 8 subtasks each. The first subtask writes tests (for docs, CI, or relocation tasks: records the baseline and how it is verified); the last one verifies
- Order by dependency: infra → contracts → data → service → API → UI → automation. Keep each parent task within one component where possible
- *Before implementation* items become the **first** parent task, "Prepare architecture docs and instructions"; *After implementation* items become the **last**, "Update instructions with measured facts"
- Changed user flows or endpoints get automation specs (in the `automation` component), with the right tags; if `automation` has no skeleton yet, list them under **Delivery** for its skeleton to pick up

## 6. Decisions

If the spec deviates significantly from the mission or the roadmap and no ADR covers it yet, explain the deviation and ask whether to append DEC-next to `decisions.md`.

Spec files are committed with the first parent task on the spec branch. Then stop with: "Next: `/agent tasks-execute <spec folder>`" (unless running inside `spec-and-execute`).
