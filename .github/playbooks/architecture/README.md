# Architecture Decision Guide

Read on demand by `project-init` (and by `sync-instructions` when the architecture evolves). It is **not** auto-loaded. The chosen architecture is recorded in `.agent-os/product/architecture.md` and as an ADR in `.agent-os/product/decisions.md`. That record, not this guide, governs the project.

## How the decision is made

1. **Discover.** Ask the discovery questions below, a few at a time. Skip anything the developer already answered and make no assumptions.
2. **Score.** Map the answers to the signals table and shortlist one to three candidate styles. Hybrids are allowed, for example a static site with serverless functions, or a modular monolith with a BFF.
3. **Recommend.** Present the recommendation with its rationale (which answers drove it), the strongest alternative, and the tradeoffs. Include the repo layout, the components, and a stack profile per component.
4. **Approve.** Wait for explicit approval. The developer may pick a different option. Record the result in `architecture.md` and as an ADR, whichever option is chosen.

**Default bias:** when signals are weak or conflicting, recommend a **modular monolith**. It is the cheapest structure to change later: well-bounded modules can be extracted into services once there is evidence they need to be.

## Discovery questions

| # | Topic | Question | Why it matters |
|---|---|---|---|
| 1 | Product shape | Is it mostly content (marketing, docs), an interactive app, an API or platform, or data/batch processing? | Content points to static; data points to event-driven or batch |
| 2 | Backend need | Does it need server-side logic, persistence, or authentication of its own? | No means static site |
| 3 | Domain complexity | How many distinct business areas (bounded contexts) are there, such as orders, billing, and catalog? | One or two means monolith; several clear ones means modular monolith or services |
| 4 | Teams | How many teams will build it in the next 12 months, and must they release independently? | One team rarely justifies microservices |
| 5 | Scaling | Do some parts have very different load or scaling needs from the rest? | Uneven load favors extracting those parts |
| 6 | Deployment | Must parts be deployed, versioned, or rolled back independently? | Independent deployment is the main payoff of services |
| 7 | Data | Is data shared across areas or clearly owned by one? What consistency is required (strong vs eventual)? | Strong cross-area consistency favors a monolith |
| 8 | Integration | Which external systems, consumers, or existing services must it work with? Is there an existing system it joins? | Joining an existing service landscape often fixes the style |
| 9 | Async work | Are there long-running jobs, workflows, notifications, or fan-out to several consumers? | Favors queues and events |
| 10 | Traffic profile | Is traffic steady, spiky, or rare? Is cold-start latency acceptable? | Spiky or rare traffic favors serverless |
| 11 | Clients | Which clients exist (web, mobile, third parties), and do they need tailored APIs? | Several distinct clients favor a BFF per client |
| 12 | Ops maturity | Is there a platform for containers, observability, and CI/CD per service, and who runs it? | Without one, services multiply operational risk |
| 13 | Constraints | What are the hosting, cloud, compliance, data residency, budget, and deadline constraints? Are there mandated languages or frameworks? | Hard constraints override preferences |
| 14 | Lifespan | Is this a prototype, an MVP, or a long-lived product? | Prototypes optimize for speed |
| 15 | AI | Does it need LLM features (answers over our data, agents acting on systems)? Which data may leave to a model provider? | Adds an AI component and `.github/playbooks/ai.md` rules |

## Signals → styles

| Style | Choose when | Avoid when | Playbook |
|---|---|---|---|
| **Static site / JAMstack** | Content-first, no own persistence or auth; forms and integrations go to third-party or serverless endpoints | Users, sessions, or business data of its own | [static-site.md](static-site.md) |
| **Layered monolith** | Small domain (one or two areas), one team, prototype or MVP, simple CRUD | Several bounded contexts expected to grow | [monolith.md](monolith.md) |
| **Modular monolith** *(default)* | Several bounded contexts, one or a few teams, strong consistency, unclear future scaling | Parts need independent deployment or scaling **now** | [modular-monolith.md](modular-monolith.md) |
| **Microservices (+ BFF)** | Several teams that release independently; clearly owned data; uneven scaling; joining an existing service landscape | One team, no platform or ops maturity, tightly coupled data | [microservices.md](microservices.md) |
| **Event-driven** | Workflows across areas, fan-out, integration with many consumers, audit or replay needs | Simple request/response CRUD; a team new to eventual consistency | [event-driven.md](event-driven.md) |
| **Serverless** | Spiky or rare traffic, small independent functions, managed-services-first, minimal ops | Steady high throughput, long-running work, strict latency, heavy local state | [serverless.md](serverless.md) |

Event-driven and serverless are often **combined** with another style (for example a modular monolith that publishes events, or microservices that run some workers as functions). Record each part.

## Repo layout

| Layout | Choose when |
|---|---|
| **Single repo** (default) | One team, or components that change together: shared contracts, atomic changes, one CI. Even a single deployable gets a folder, because `automation/` is always a second component |
| **Polyrepo** | Components owned by different teams, with independent release cadences or access rules, or joining an existing landscape that is already polyrepo |

**Folders:** `apps/<name>/` for anything with a UI or a client-facing edge (web apps, BFFs/remotes), `services/<name>/` for backend services that own data, `packages/<name>/` for shared contracts and libraries, `infra/` for infrastructure as code. Component names are kebab-case and match their folder name. **No component ever sits at the repo root**, so folder-scoped instructions never overlap.

**Polyrepo:** each repository gets its own `.github/` and runs `project-init` in **join** mode, pointing at the system's `architecture.md` and `delivery.md`. Automation lives in the frontend's repository, or in a dedicated `<app>-automation` repository. Repeat the system map (all repos and their contracts) in every repo's `architecture.md`.

## Components and stack profiles

Each deployable unit is a **component**, with a name, a path, a kind (`frontend`, `bff`, `service`, `ai-service`, `worker`, `function`, `library`, `automation`, `infra`), and a **stack profile** from `.github/stacks/`. See [the catalog](../../stacks/README.md). When no profile fits, generate one from `.github/stacks/_template/` (ask the developer first).

## Cross-cutting contracts

Every HTTP API in the system follows [api-conventions.md](api-conventions.md) (envelope, errors, pagination, versioning, headers), so any layer can pass another layer's responses through unchanged. Events follow the envelope in [event-driven.md](event-driven.md).

## Output: `.agent-os/product/architecture.md`

```markdown
# Architecture

> Style: [STYLE (+ HYBRID PARTS)]
> Repo layout: [single repo | polyrepo] · Automation owner: [this repo | repo URL]
> Decided: [YYYY-MM-DD] (DEC-[NNN])

## Why this style

[2-4 bullets linking discovery answers to the choice]

## Components

| Component | Path | Kind | Stack profile | Owns data | Talks to |
|---|---|---|---|---|---|
| [name] | [path or repo URL] | [kind] | [profile id] | [store or none] | [components / external systems] |

## Boundaries & communication

- [Module or service boundaries and the rule that protects them]
- [Sync calls (HTTP) vs async (events/queues), and which contracts apply]

## Data ownership

- [Which component owns which data; no shared databases across services]

## Capacity assumptions

- **Sized for:** [tenants, users, peak concurrency → requests per second, data growth per year, open long-lived connections]
- **Watch:** [the first limits to hit: database tier, connections, AI cost and quota, latency to the region]
- **Verified by:** [the capacity test: tool, dataset, thresholds, when it runs]
- **Next step up:** [what changes at 10× (tiers, a split, a dedicated service)]

## Evolution path

- [What would trigger the next step, for example "extract billing into a service when it needs independent scaling"]
```
