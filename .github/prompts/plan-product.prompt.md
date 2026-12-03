---
agent: 'agent'
description: 'Create the Agent OS product docs (mission, tech stack, architecture, delivery, security, roadmap, decisions, ideas); normally called by init-project'
---

# Plan Product

Normally called by `init-project`, which has already collected every answer, so ask only for what's missing. If the status is `UNINITIALIZED` and this wasn't called by `init-project`, stop and offer `project-init`. Write the files to `.agent-os/product/` (ask before overwriting). Use LF line endings and no extra commit (`init-project` commits).

## mission.md

```markdown
# Product Mission
## Pitch
[PRODUCT] is a [type] that helps [users] [solve problem] by [key value].
## Users
- **[Segment/persona]:** [role, context, pain points, goals]
## The Problem
### [Problem]
[1-3 sentences with impact.] **Our solution:** [1 sentence]   (2-4 problems)
## Differentiators
- Unlike [alternative], we [advantage], which results in [benefit].   (2-3)
## Key Features
- **[Feature]:** [user benefit]   (grouped by category)
```

## mission-lite.md

The pitch, plus 1-3 sentences on the value, the target users, and the main differentiator.

## tech-stack.md

One section per component: profile, language and runtime (with versions), framework, data store, key libraries, tests, lint/format, hosting per environment. Then the project: style, repo layout, hosting and IaC, observability backend, CI (GitHub Actions), AI providers and models (if any), repository URL.

## architecture.md / delivery.md

Use the output templates in `.github/playbooks/architecture/README.md` and `.github/playbooks/delivery.md`.

## security.md

The product's own security model. Generic checklists stay in `.github/playbooks/security.md`; this file records **this** product's threats and controls, the spec that builds each one, and how it's verified. Specs cite its sections instead of restating them, and add rows when they introduce a threat or control.

```markdown
# Security & Privacy
> Generic checklists: `.github/playbooks/security.md`. Specs cite sections of this file.
## 1. External threats
| Threat | Controls | Spec | Verified by |
|---|---|---|---|
## 2. Own security (how we build and operate)
- [Code, secrets, least privilege, changes, people and coding agents, privileged/support access, resilience, observability and response]
## 3. Data protection & privacy
- [Data held, encryption, retention, tenant offboarding (export and deletion), AI providers, applicable law]
## 4. Verification plan
| When | What |
|---|---|
## 5. Agents (only when AI agents are in scope; `.github/playbooks/ai.md` › Agent safety)
- [Identity and isolation, roles, tool classes and confirmation, limits, prompt injection, audit and kill switches]
```

## roadmap.md

```markdown
# Product Roadmap
## Already completed (brownfield only)
- [x] [Existing feature] - [what the code already does]
## Phase 0: Foundation
- [ ] Harden: [component] - [deviation from its profile, from Known deviations] `S`   (brownfield only, first)
- [ ] Skeleton: [component] ([profile]) - per the profile's Skeleton section `S`
- [ ] Infrastructure: infra (infra-terraform) - hosting per DEC-006, n2a environment applied `M`
- [ ] Security CI - security.yml, dependabot.yml, .zap/rules.tsv from .github/templates/ `S`
- [ ] Delivery pipeline - deploy.yml + promote.yml from .github/templates/workflows/, /api/health contract, repository settings (protected main, environments of the mode: n2a, n1 unless lean, prod; automation-*, ai-evals if AI), edge access for the lower environments, dashboards, SLO alerts, and runbooks per observability.md `M`
## Phase 1: [Name]
**Goal:** [...] · **Success criteria:** [measurable]
- [ ] [Feature] - [description] `[XS|S|M|L|XL]`
```

- Phase 0 lists the skeletons only for components of **this** repository that don't exist yet. In brownfield mode, existing components go under "Already completed" (`[x]`), with "Harden: [component]" items for gaps against their profile
- Order: app skeletons first, the automation skeleton after the components it tests, then Infrastructure, Security CI, and the delivery pipeline last (it calls `security.yml` and needs the infrastructure). Skip Infrastructure when nothing is deployed yet; when hosting is undecided, use "Decide hosting, then add infra (sync-instructions)" instead
- Then 1-4 product phases (MVP → differentiators → scale), with 3-7 features each. Effort: XS = 1 day, S = 2-3 days, M = 1 week, L = 2 weeks, XL = 3+ weeks

## decisions.md

```markdown
# Product Decisions Log
> Override priority: highest. These decisions override conflicting preferences elsewhere.

## YYYY-MM-DD: [Title]
**ID:** DEC-NNN · **Status:** Accepted · **Category:** product | technical | process | security
### Decision
### Context
### Alternatives Considered
- **[Alternative]:** pros / cons
### Consequences
```

When called by `init-project`, add DEC-001 to DEC-007 (see its Step 5).

## ideas.md

```markdown
# Ideas Backlog
> Maintained by `/agent product-advisor`. Status: proposed | accepted (→ roadmap) | parked | rejected.

| ID | Date | Idea | Lens | Impact | Effort | Confidence | Status | Notes |
|---|---|---|---|---|---|---|---|---|
```
