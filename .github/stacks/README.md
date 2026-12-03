# Stack Profile Library

A **stack profile** is a reusable set of Copilot instructions for one kind of component. Profiles here are **not loaded** by Copilot; `project-init` (or `sync-instructions`) **activates** one per component by copying its instruction files into `.github/instructions/`, scoped to the component's folder. After init, unused profiles are deleted; this catalog, [`KEY-CHOICES.md`](KEY-CHOICES.md), [`_template/`](_template/), and `activate.ps1` always stay, so any profile can be regenerated.

## Catalog

| Profile | Status | Kind | Detect (existing code) | Summary | Fits |
|---|---|---|---|---|---|
| `web-react` | available | frontend | `package.json` with `react` + `vite` | React + Vite + TS SPA, Tailwind design tokens (default identity adapted from clonify.com), optional MUI, Vitest + `vitest-axe`, mocked Playwright e2e, MSW | Static site, the frontend of any style |
| `java-remote` | available | bff | `build.gradle` with `spring-boot-starter-webflux` | Java 21 Spring Boot **WebFlux** BFF: functional routing, OAuth2 resource server, `WebClient` + Resilience4j, no database | Microservices (BFF role), an edge in front of a modular monolith |
| `net-services` | available | service | `*.csproj` with `Microsoft.NET.Sdk.Web` + `MongoDB.Driver` | .NET (current LTS) **minimal APIs** owning MongoDB data: JWT policies, FluentValidation, resilient typed clients, Testcontainers | Microservices (service role), a modular monolith on .NET |
| `automation-playwright` | available | automation | `playwright.config.ts` reading `TARGET_ENV` (an in-app `e2e/` suite belongs to `web-react`) | One Playwright + TS suite for UI and API of every environment, tags `@smoke @regression @readonly @security`, k6 `perf/`, prod-safe guards | Every project with a UI or API (component `automation`) |
| `infra-terraform` | available | infra | `*.tf` with a `backend` block | Terraform/OpenTofu: `modules/` + `envs/{n2a,n1,prod}`, remote state, OIDC, plan on PR, apply in the pipeline, Trivy IaC scan | Every deployed project (component `infra`), hosting per `playbooks/hosting.md` |
| `ai-python-langgraph` | available | ai-service | `pyproject.toml` with `langgraph` or `langchain` | Python + FastAPI + LangChain/LangGraph, RAG, fake-model tests, evals gate, LLM tracing, OWASP LLM/Agentic controls | Projects with LLM, RAG, or agent features (`playbooks/ai.md`) |

**Status** is `available` (the folder exists) or `removed (regenerate from Key choices)` (pruned by `project-init`).

## Profile anatomy

```
stacks/<profile-id>/
├── profile.md                   Manifest: version, kind, fit, placeholders, optional sections, file map, gate, skeleton, common issues
├── instructions/                Copied to .github/instructions/<component>.<file> on activation
├── ci.yml (+ run.yml)           GitHub Actions templates, copied by the component's skeleton spec
├── skills/                      (optional) Copied to .github/skills/ on activation
└── templates/                   (optional) Product docs copied to .agent-os/product/ on activation
```

Every instruction file's `applyTo` starts with `<component-path>/`, replaced on activation.

## Activation

Run once per component (`project-init` Step 6, or `sync-instructions` when a component is added):

```bash
pwsh .github/stacks/activate.ps1 -Profile <profile> -Component <component> -Path <folder> -Values '<json of the profile placeholders>'
```

- `<folder>` is `apps/<name>`, `services/<name>`, `automation`, or `infra`. Components never sit at the repository root, so scoped rules never overlap. **Exception (brownfield):** an existing app at the root is activated with `-RootPaths 'src/,e2e/,public/,index.html,...'` (its own top-level folders, ending in `/`, and files) instead of `-Path`, until a Harden spec relocates it
- The script copies and scopes the instruction files, fills the placeholders, appends the profile's **Common issues** to the overview, copies `skills/` and `templates/` (never overwriting), reports unfilled placeholders, and prints the `agent-os.yml` entry
- Then: delete declined optional sections; register the component in the managed sections of `copilot-instructions.md` (components, commands, structure), in `.agent-os/product/architecture.md`, and in `.github/agent-os.yml`
- **Without PowerShell:** do the same by hand: copy each `instructions/*` file to `.github/instructions/<component>.<file>`, replace `<component-path>` in `applyTo` and text, fill every placeholder of the profile's table, append Common issues, copy skills and templates
- **Verify:** none of the profile's placeholders remain (case-sensitive), no match for `<[a-z][a-z-]*>`, every `applyTo` is a valid glob, links resolve

Workflow templates (`ci.yml`, `run.yml`) are **not** activated here (initialization is documentation only); the component's skeleton spec copies them to `.github/workflows/`.

## Regenerating a pruned profile

1. Copy `_template/` to `stacks/<profile-id>/`
2. Fill it from its entry in `KEY-CHOICES.md`, `.github/playbooks/architecture/api-conventions.md`, and the installed versions in the component's manifest (check current documentation; don't rely on memory)
3. Show it to the developer for review, then activate it

## Adding a new profile

When no profile fits (for example Node/NestJS, Python/FastAPI without AI, Go), ask the developer, then:

1. Copy `_template/` to `stacks/<new-id>/` and fill every section, covering the same rule categories as the existing profiles (versions, async, security, dates, data access, resilience, logging and secrets, organization, testing, observability, definition of done)
2. HTTP APIs **must** implement `api-conventions.md`; security rules must cover `security.md`; flows and endpoints are tested by `automation`
3. Add a catalog row (with **Detect**) and a `KEY-CHOICES.md` entry
4. Show it to the developer for review before activating it
