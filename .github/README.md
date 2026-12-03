# Agent OS: Human Guide

> **For people, not agents.** This file isn't loaded into any agent's context.

<!-- agent-os:managed:begin project -->
**Project:** Club Libertador, initialized 2026-11-30: a modular monolith + SPA in a single repository, lean environments (local, n2a, prod).

| Component | Path | Profile |
|---|---|---|
| web | `apps/web` | `web-react` |
| club-api | `services/club-api` | `net-services` |
| automation | `automation` | `automation-playwright` |
| infra | `infra` | `infra-terraform` |

Next: `/agent spec-and-execute "what's next?"` to start Phase 0 of `.agent-os/product/roadmap.md`.
<!-- agent-os:managed:end project -->

## What it does

Copy this `.github/` folder into an empty folder (or an existing repository) and run `project-init`. The framework then:

1. Plans the product with you
2. **Recommends an architecture** (static site, layered or modular monolith, microservices + BFF, event-driven, serverless, or a hybrid) for you to approve, and records it as an ADR
3. Picks a **stack per component** (`web-react`, `java-remote`, `net-services`, `ai-python-langgraph`, `automation-playwright`, `infra-terraform`, or a new one generated from `_template/`)
4. Defines the **environments** local → `<app>n2a.com` → `<app>n1.com` → `<app>.com` (or a lean mode without n1, and subdomains instead of separate domains), hosting and IaC, the promotion pipeline, automation per environment, observability, and the **security gates**
5. Writes `.agent-os/product/`, activates the per-component rules, **rewrites its own instructions**, and deletes the unused stacks

From then on: build with `spec-and-execute`, get ideas from `product-advisor`, audit with `security-review`, and keep the instructions true with `sync-instructions`.

## Token budget (by design)

| Loaded | What | Size |
|---|---|---|
| Every request | `copilot-instructions.md`, `instructions/core` and `workflow` | ~11 KB |
| While editing a component | That component's `<component>.*` files only | 5-30 KB |
| When a workflow runs | Its prompt, plus the playbooks it needs | 3-8 KB each |
| Never automatically | `playbooks/`, `stacks/`, `templates/`, this README | Read on demand |

Rules live once: core rules stay stack-agnostic, stack files add only stack detail, and playbooks hold long checklists that are read only when needed.

## Workflows

| CLI `/agent …` | VS Code | Use when |
|---|---|---|
| `project-init "<idea>"` | `/init-project` | Starting a project, adopting existing code, or joining a polyrepo system (`join <architecture.md>`) |
| `spec-and-execute "<feature>"` | `/create-spec` → `/execute-tasks` | Planning and building a feature (TDD, commit and push per parent task); `"what's next?"` takes the next roadmap item |
| `spec-create` / `tasks-execute` | `/create-spec` / `/execute-tasks` | The same flow in two steps |
| `product-advisor ["focus"]` | `/product-advisor` | Ideas for the business and the system, researched with cited sources; approved ones go to the roadmap |
| `security-review ["scope"]` | `/security-review` | An OWASP-based review with scanners and a report in `.agent-os/security/` |
| `sync-instructions ["change"]` | `/sync-instructions` | Adding a component, evolving the architecture, or fixing drift |
| `upgrade-framework ["version"]` | `/upgrade-framework` | Bringing a project up to a newer framework version without losing its own instructions |
| `generate-repo-summary` / `create-copilot-instructions` | `/1-…` / `/2-…` | Repository analysis reports |

After adding or editing agents, **restart the CLI**. In VS Code, prompts are `/<name>`; in the CLI, agents are `/agent <name>`.

## Environments & delivery

| Env | Web | API | Deploy | Automation |
|---|---|---|---|---|
| local | `localhost:<port>` | `/api` (dev proxy) | Developer | Everything |
| n2a | `<app>n2a.com` | `/api` | `deploy.yml`, on every merge to `main` | `@smoke` `@regression`, ZAP baseline |
| n1 | `<app>n1.com` | `/api` | `promote.yml`, after approval | `@smoke` `@regression`, nightly |
| prod | `<app>.com` | `/api` | `promote.yml`, after approval | `@readonly` only, hourly |

In lean mode there is no n1 (`playbooks/delivery.md` › Environment modes), and a lean start can keep prod to its public parts until the first real data (`playbooks/hosting.md`). The same artifact is promoted through every environment, and a pending prod approval never blocks n2a. Security gates run before every n2a deploy. UI and API tests are one Playwright suite (`automation/`). Details: `playbooks/delivery.md`.

## Security

Core rules are always on; the full checklist (OWASP Top 10:2025, API Top 10, ASVS L2, LLM and Agentic Top 10 2026, header baseline) is in `playbooks/security.md`. CI runs gitleaks, osv-scanner (vulnerabilities and licenses), Trivy (filesystem, IaC, images), Dependabot, CodeQL (or Semgrep), Dependency Review, SBOM and build provenance, ZAP baseline on n2a, and header checks in every environment.

## Quality bar

- **Tests:** TDD per spec; 80% coverage floor and 90% on changed lines; contract checks (OpenAPI breaking changes); environment e2e with Playwright; k6 performance on n1, or n2a in lean mode (`playbooks/testing.md`)
- **Observability:** OpenTelemetry logs, traces, and metrics; SLOs with burn-rate alerts and runbooks (`playbooks/observability.md`)
- **AI:** simplest pattern first, evals as a gate, token and cost limits, OWASP LLM/Agentic controls (`playbooks/ai.md`)

## Directory map

```
.github/
├── copilot-instructions.md   AUTO: entry point, with managed sections rewritten by init and sync
├── instructions/             AUTO by glob: core, workflow, + <component>.* (scoped to each component folder)
├── playbooks/                ON DEMAND: architecture/ (guide, styles, api-conventions), delivery, security, testing, observability, hosting, ai, self-maintenance
├── stacks/                   ON DEMAND: catalog, KEY-CHOICES, activate.ps1, _template, web-react, java-remote, net-services, ai-python-langgraph, automation-playwright, infra-terraform
├── templates/                Copied by Phase 0 specs: workflows/{deploy,promote,security}.yml, dependabot.yml, zap-rules.tsv
├── agents/                   /agent <name> (thin wrappers around the prompts)
├── prompts/                  /<name>: init-project, plan-product, analyze-product, create-spec, execute-tasks,
│                             product-advisor, security-review, sync-instructions, upgrade-framework (+ scripts/ for repo analysis)
├── agent-os.yml              Framework version, source, and activated components (used by sync and upgrade)
├── CHANGELOG.md              Framework releases (SemVer)
└── README.md                 This file
.agent-os/
├── product/                  mission, tech-stack, architecture, delivery, security, roadmap, decisions, ideas (+ stack extras)
├── specs/YYYY-MM-DD-<name>/  spec, spec-lite, tasks, sub-specs/
└── security/                 Security review reports
```

## Things to know

- **Git:** Conventional Commits, one branch per spec, a commit per parent task, pushed automatically. No PRs unless you ask, and no AI attribution (`ai-disclosure.md` is the single disclosure)
- **Self-modification:** init rewrites the managed sections. Specs declare their *Instruction Impact* (approving the spec approves it); other drift is proposed and applied only after you approve. Core files change only when you ask
- **Pruned stacks** are regenerated from `stacks/KEY-CHOICES.md`. To start another project, copy the **original** `.github/`, not an initialized one
- **Components always live in folders** (`apps/`, `services/`, `automation/`, `infra/`), so scoped rules never overlap
- Keep the `agent-os:managed` markers intact when you edit by hand

## Maintaining this framework

1. Change files here (the generic repository), never directly in an initialized project
2. Bump `version` in `agent-os.yml` (SemVer; see `CHANGELOG.md`) and the `Version` row of every changed stack profile
3. Add a `CHANGELOG.md` entry; for a major version, list the manual steps projects need
4. Validate (links, placeholders, markers, frontmatter), commit, and tag `vX.Y.Z`
5. Projects then run `/agent upgrade-framework`
