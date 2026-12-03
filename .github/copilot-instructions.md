# Copilot Instructions

<!-- agent-os:managed:begin status -->
> **Status: INITIALIZED** (2026-11-30) · modular monolith + SPA · single repo. Use `/agent sync-instructions` to add components or evolve the architecture.
<!-- agent-os:managed:end status -->

<!-- agent-os:managed:begin bootstrap -->
<!-- agent-os:managed:end bootstrap -->

## Project

<!-- agent-os:managed:begin overview -->
**Purpose:** Club Libertador is a local discount club web app (installable PWA) for Libertador San Martín: members subscribe to a plan (Mercado Pago), browse promotions from local businesses, and redeem them in the shop with a live credential (a rotating signed QR scanned by the employee's native camera, with a rotating two-word code as fallback); businesses publish one active promotion; administrators manage members, subscriptions, businesses, promotions and categories.

**Architecture:** modular monolith (`club-api`: modules `members`, `billing`, `catalog`, `redemption`) plus a React SPA on the same origin, with Auth0 as the identity provider; chosen because one developer on a minimal budget needs one deployable while keeping clear module boundaries. Source of truth: `.agent-os/product/architecture.md` (DEC-002).

**Repository:** https://github.com/nicanororlando/club-libertador
<!-- agent-os:managed:end overview -->

## Components

<!-- agent-os:managed:begin components -->
| Component | Path | Kind | Stack profile |
|---|---|---|---|
| web | `apps/web` | frontend | `web-react` |
| club-api | `services/club-api` | service | `net-services` |
| automation | `automation` | automation | `automation-playwright` |
| infra | `infra` | infra | `infra-terraform` |
<!-- agent-os:managed:end components -->

Each component lives in its own folder, and its rules are in `.github/instructions/<component>.*.instructions.md`, auto-applied under its path. Before planning or reviewing work on a component, read its `<component>.overview.instructions.md`.

## Environments

<!-- agent-os:managed:begin environments -->
Lean mode (no n1), subdomains of `clublibertador.com`; details in `.agent-os/product/delivery.md`.

| Env | Web | API | Deployed |
|---|---|---|---|
| local | http://localhost:5173 | `/api` via the Vite proxy → http://localhost:5080 | By the developer |
| n2a | https://n2a.clublibertador.com | https://n2a.clublibertador.com/api | `deploy.yml`, automatically on `main` (Cloudflare Pages + Azure Container Apps; Cloudflare Access) |
| prod | https://clublibertador.com | https://clublibertador.com/api | `promote.yml`, approved by @nicanororlando (backend applied at go-live) |
<!-- agent-os:managed:end environments -->

## Build & Validation

<!-- agent-os:managed:begin commands -->
All components are greenfield; these gates apply after each component's skeleton spec. Every gate also runs in its `.github/workflows/{component}-ci.yml`.

### web (web-react), from `apps/web`:
`npm run lint && npm run typecheck && npm run format:check && npm test && npm run build && npm run test:e2e`

### club-api (net-services), from `services/club-api`:
`dotnet build -warnaserror && dotnet test && dotnet format --verify-no-changes`
Locally, integration tests use the MongoDB replica set when `MONGO_TEST_URI` is set (for example `mongodb://localhost:27017/?directConnection=true`), otherwise Testcontainers (needs Docker). In CI, PRs also run `oasdiff breaking` on `openapi/v1.json` against the base branch.

### automation (automation-playwright), from `automation`:
`npm run lint && npm run typecheck && npm run format:check && npx playwright test --list`

### security (all components), `.github/workflows/security.yml`:
`security / secrets` (gitleaks), `dependencies` and `licenses` (osv-scanner), `filesystem and iac` (Trivy), `dependency review` (PRs), `sast` (CodeQL); high or critical findings block. Locally: `gitleaks git . --redact`.

### infra (infra-terraform), from `infra`:
`terraform fmt -check -recursive && tflint --recursive && terraform -chdir=envs/n2a init -backend=false && terraform -chdir=envs/n2a validate && trivy config --severity HIGH,CRITICAL --exit-code 1 .`
CI also validates `envs/prod` and `bootstrap`, and runs `terraform test` (mocked providers) in every folder with `tests/*.tftest.hcl`.
<!-- agent-os:managed:end commands -->

## Project Rules

<!-- agent-os:managed:begin critical-rules -->
- User-facing copy is Spanish (`es-AR`); dates shown in `America/Argentina/Buenos_Aires`, stored in UTC
- A business has at most one active promotion at any time, on every plan (DEC-001): enforced by the API with a unique index, and never offered by plan copy, admin tools or features ("unlimited promotions" is not a product feature)
- Plan, subscription status and admin role are always read from the `members` module per request, never trusted from token claims or the client
- Subdomain layout: n2a is same-site with prod, so cookies are host-only `__Host-`, each environment has its own `Origin` allowlist, Auth0 tenant, secrets and data, and n2a never holds real data
- Personal data follows Ley 25.326 (`.agent-os/product/security.md` §3); payment card data never reaches our systems (Mercado Pago)
<!-- agent-os:managed:end critical-rules -->

Always: LF line endings · no secrets anywhere · no AI attribution · Conventional Commits, pushed after each parent task.

## Structure

<!-- agent-os:managed:begin structure -->
```
apps/web/            React + Vite SPA (PWA), Tailwind design tokens
services/club-api/   .NET modular monolith: Modules/{members,billing,catalog,redemption}, MongoDB
automation/          Playwright UI + API suite per environment, k6 perf
infra/               Terraform: modules/ + envs/{n2a,prod} (Cloudflare, Azure, Atlas)
.github/             Agent OS: instructions (auto), playbooks + stacks + templates (on demand), agents, prompts, skills
.agent-os/           product/ docs and specs/
```
<!-- agent-os:managed:end structure -->

## Read On Demand

| Need | File |
|---|---|
| Architecture styles and the decision guide | `.github/playbooks/architecture/` |
| HTTP contract (envelope, errors, pagination) | `.github/playbooks/architecture/api-conventions.md` |
| Environments, promotion, automation per environment | `.github/playbooks/delivery.md` |
| Security checklist (OWASP, LLM/agentic), CI security gates | `.github/playbooks/security.md` |
| Test layers, coverage, contracts, performance, test data | `.github/playbooks/testing.md` |
| Logs, traces, metrics, SLOs, alerts | `.github/playbooks/observability.md` |
| Hosting options, infrastructure as code | `.github/playbooks/hosting.md` |
| LLM, RAG, agents (patterns, evals, cost) | `.github/playbooks/ai.md` |
| Updating these instructions | `.github/playbooks/self-maintenance.md` |
| Stack profiles and activation | `.github/stacks/README.md` |
| Product: mission, tech stack, architecture, delivery, roadmap, decisions, ideas | `.agent-os/product/` |

## Workflows

| CLI `/agent …` | VS Code | Purpose |
|---|---|---|
| `project-init` | `/init-project` | Discovery, architecture decision, stacks, environments, product docs, instruction setup |
| `spec-and-execute` | `/create-spec` + `/execute-tasks` | Plan a feature, then build it with TDD, committing and pushing each parent task |
| `spec-create` / `tasks-execute` | `/create-spec` / `/execute-tasks` | The same flow in two steps |
| `product-advisor` | `/product-advisor` | Research and propose business and system ideas; approved ones go into the roadmap |
| `security-review` | `/security-review` | OWASP-based review of a component, spec, branch, or environment |
| `sync-instructions` | `/sync-instructions` | Fix instruction drift, add components, evolve the architecture |
| `upgrade-framework` | `/upgrade-framework` | Move this project to a newer framework version (`.github/agent-os.yml`) |

## Common Issues

<!-- agent-os:managed:begin common-issues -->
| Symptom | Cause | Fix |
|---|---|---|
| `git commit` takes minutes or the message gets a `#AI` prefix | The global `prepare-commit-msg` hook (`~/.githooks`) scans every staged file and tags AI-looking commits, which breaks the no-attribution rule | This repository overrides it locally: `git config --local core.hooksPath .git/hooks` (re-run after a fresh clone) |
<!-- agent-os:managed:end common-issues -->

Trust these instructions. Search further only if something is missing or wrong, and then propose a fix through `sync-instructions`.
