---
agent: 'agent'
description: 'Analyze an existing codebase (brownfield) to pre-fill project-init: product, components, architecture, stacks, delivery, and gaps'
---

# Analyze Product (brownfield)

Normally run by `init-project` in brownfield mode. Run on its own (`/analyze-product`), it does this analysis and then continues with `.github/prompts/init-project.prompt.md` from Step 1, passing the findings as pre-filled answers. **Never change code or existing `.github/` files.**

## Analyze

| Area | Find |
|---|---|
| Components | Every deployable folder (its own manifest or entry point): path (note an app at the repository root), language, framework, versions |
| Stack match | Match each component with the **Detect** column of the catalog in `.github/stacks/README.md`; then read only the matched `profile.md` and its overview to list **deviations** (missing gate steps, scripts, test kinds, conventions). Record them; never fix them here |
| Architecture | The current style (`.github/playbooks/architecture/README.md`), communication between components (HTTP clients, brokers), shared databases, boundary violations |
| Features | Implemented features (routes, pages, endpoints), work in progress, auth model and identity provider, data model |
| Design | Existing design tokens, fonts, and component library (they replace the profile's default `design-system.md`) |
| Delivery | Existing CI/CD, environments and URLs, hosting and IaC, secret handling, observability |
| AI | Model/provider SDKs, prompts, vector stores, agents and their tools, evals (or their absence) |
| `.github/` | Files that aren't part of the framework (workflows, scripts, old instructions) and what depends on them |
| Quality & security | Test kinds and rough coverage, lint and format setup, dependency freshness, obvious gaps against `.github/playbooks/security.md` |

## Report to the developer

```markdown
## Findings
- **Product (inferred):** [...]
- **Components:** [name → path → stack → matching profile]
- **Deviations per component:** [each becomes a "Known deviations" entry and a Harden roadmap item]
- **Architecture:** [style, evidence, violations]
- **Delivery & .github:** [what exists vs local/n2a/n1/prod; files to keep]
- **Gaps:** [tests, CI, security, observability, docs], each a candidate Harden item
```

Then ask what the code can't tell you: the problem, the users, the planned features, and the constraints. Hand everything to `init-project`; its roadmap lists existing features under "Already completed".
