---
agent: 'agent'
description: 'Initialize a project with Agent OS: discovery, architecture decision, stacks, environments, security CI plan, product docs, and project-specific instructions (documentation only)'
---

# Initialize a Project

The result is `.agent-os/product/` filled in; the activated `.github/instructions/<component>.*` files; the rewritten managed sections; `.github/agent-os.yml`; and the unused stack profiles deleted. This is **documentation only**: never change existing code here. The Phase 0 roadmap items build or adapt code, pipelines, and CI later through `spec-and-execute`.

**Rules:** ask in small batches (3-5 questions, with the structured question tool when available) and never assume an answer. Stop at every **⏸** until the developer approves. Use today's date from context, LF line endings, and no AI attribution.

## 0. Preflight

- If the status line says `INITIALIZED` (not `UNINITIALIZED`), stop and offer `sync-instructions`. Re-initialize only on an explicit request, after confirming that it deletes the `.github/instructions/<component>.*` files and rewrites the product docs and managed sections
- **Mode:**
  - **greenfield:** nothing exists outside `.github/`
  - **brownfield:** code exists. Run `.github/prompts/analyze-product.prompt.md`, and use its findings to pre-fill (but still confirm) the answers below
  - **join:** this repository is one part of an existing polyrepo system. Copy the system's `architecture.md` and `delivery.md`, then only confirm this repository's components
- Note for Step 11: whether `.git/` exists, the current branch, `origin`, and any uncommitted changes
- **Existing `.github/` files** that aren't part of this framework (workflows, scripts, a previous `copilot-instructions.md`): keep them. List them for the developer; rules from an old `copilot-instructions.md` become project rules (Step 7) or Harden items, never silently dropped

## 1. Product

Collect: the main idea and product type; at least 3 key features; target users; constraints (deadline, budget, compliance or data residency, mandated technologies, hosting or cloud); clients (web, mobile, third parties); **UI languages** and the default locale; the **brand** (use the default identity adapted from clonify.com, or provide colors, fonts, or a Figma file; brownfield: the existing tokens); **identity** (identity provider such as Entra ID, Auth0, Cognito, Keycloak; user types; single- or multi-tenant); integrations; **AI features** (none, LLM calls, RAG over which data, agents with which actions; read `.github/playbooks/ai.md` if any); and the **app slug** `<app>` used in domains. Confirm the **environment mode** (standard: local, n2a, n1, prod; lean: no n1; `delivery.md` › Environment modes), the **domain layout** (separate domains or subdomains of the prod domain), and the resulting URLs.

## 2. Architecture ⏸

Read `.github/playbooks/architecture/README.md`. Ask its discovery questions that Step 1 didn't answer. Then recommend: the style (or hybrid) with each reason tied to an answer; the repo layout; the components table (name, path, kind, profile, owned data, talks to); with several backends, which one owns `/api` and which path prefix each other backend gets (`/api/{name}/...`); the strongest alternative and the tradeoffs; and the evolution path. Wait for approval. When the signals are weak, the default is a modular monolith.

## 3. Stacks ⏸

Read the **Catalog** of `.github/stacks/README.md` (match brownfield code by its **Detect** column). Pick a profile per component. Components live in folders (`apps/`, `services/`, `automation/`, `infra/`):

- **Brownfield app at the repository root:** don't move it during init. Activate it with `-RootPaths` (its own top-level folders and files, never `**`) so its rules don't overlap other components, and add an optional "Harden: relocate [component] to apps/[name]" roadmap item, recommended before adding another app component
- Add **`automation`** (`automation-playwright`) at `automation/` when the system has a UI or an HTTP API; in a polyrepo, only in the repository recorded as **Automation owner**
- Add **`infra`** (`infra-terraform`) when hosting is decided; if it's undecided, add the roadmap item "Decide hosting, then add infra (`sync-instructions`)" instead
- Add an AI component (`ai-python-langgraph`, usually `services/ai-<name>`) when Step 1 found AI features
- If no profile fits, propose one generated from `_template/`; if a profile was pruned, regenerate it

For each chosen profile, read its `profile.md` and collect every placeholder value and the developer's choice for each **optional section**. List the profiles that will be deleted. Wait for approval.

## 4. Delivery & security ⏸

Ask (read `hosting.md` to present the hosting options; open the other playbooks only if the developer wants the details):

1. The hosting option and region per component, or "undecided"
2. The observability backend (Azure Monitor, CloudWatch, Grafana Cloud, Datadog, ...) and who gets alerts; SLOs if they differ from 99.9% availability and p95 < 500 ms
3. The reviewers for the prod promotion (and n1 in standard mode); whether to start lean (lowest tiers, and optionally the prod backend only at go-live; `hosting.md` › Start small)
4. How people reach n2a (and n1) (SSO or IP allowlist at the edge; automation and ZAP use the edge access header)
5. Polyrepo only: which repository owns `automation`
6. Whether the repository is public, or has GitHub Code Security (decides CodeQL vs Semgrep, Dependency Review, and artifact attestations); the license allowlist if it differs from the default
7. AI only: model providers allowed, data classes that may be sent to them, monthly budget
8. The `origin` URL (or "local-only for now"), the framework source (git URL or path of the generic framework, for `upgrade-framework`), and project-wide rules (proxy, registry, tool versions)

Inform, don't ask: Conventional Commits, auto-push, GitHub Actions, build once and promote, the automation matrix, coverage gates (80% floor, 90% on changed lines), performance tests on n1 (n2a in lean mode), and the OWASP security gates.

## 5. Product docs

Read `.github/playbooks/delivery.md` (its output template), then run `.github/prompts/plan-product.prompt.md` with the collected answers. It writes `mission.md`, `mission-lite.md`, `tech-stack.md`, `architecture.md`, `delivery.md`, `roadmap.md`, `security.md`, `decisions.md` (DEC-001 product, DEC-002 architecture and layout, DEC-003 stacks, DEC-004 delivery and environments, DEC-005 security baseline and CI, DEC-006 hosting and observability, DEC-007 AI providers and data policy only if AI is in scope), and `ideas.md`. Profile templates are copied in Step 6.

## 6. Activate components

For each component run the activation script (`.github/stacks/README.md`, **Activation**), with `-Path` or, for a brownfield root app, `-RootPaths`. Then:

- Delete the optional sections the developer declined, and fix anything the script reports as unfilled
- **Brownfield:** add a `## Known deviations` section to `<component>.overview.instructions.md` listing where the existing code differs from the profile (from the analysis), each with its Harden roadmap item; replace copied product templates (for example `design-system.md`) with the project's real values
- Add the script's `agent-os.yml` line for the component (plus `options` for the optional sections), and set `source`, `initialized`, and `environments` in `.github/agent-os.yml`

## 7. Managed sections

In `.github/copilot-instructions.md`, replace only the content between the markers; keep the markers.

| Section | Content |
|---|---|
| `status` | One line: "> **Status: INITIALIZED** (date) · [style] · [layout]. Use `/agent sync-instructions` to add components or evolve the architecture." |
| `bootstrap` | Empty |
| `overview` | Purpose (the `mission-lite` pitch); architecture (style, one-line rationale, link to `architecture.md`); repository URL or "local-only" |
| `components` | One row per component: name, path (or "root: [paths]"), kind, profile |
| `environments` | One row per environment of the mode (four, or three in lean mode): env, web URL, API URL, how it's deployed (see `delivery.md`) |
| `commands` | Per component, `### <component> (<profile>), from <path>:` followed by its gate; greenfield: marked "after the skeleton spec"; brownfield: the commands that exist today |
| `critical-rules` | Project-wide rules from Steps 0 and 4 as bullets, or "None" |
| `structure` | A tree of the component folders, `packages/` and `infra/` if used, `.github/`, and `.agent-os/` |
| `common-issues` | Project-wide issues only (proxy, registry, tooling). Component issues stay in each `<component>.overview` |

Also fill the `project` section of `.github/README.md` with the component map and the next command.

## 8. Repository files

- `ai-disclosure.md` (if it's missing): "This repository is developed with the help of AI coding assistants (GitHub Copilot) driven by the Agent OS instructions in `.github/`. Developers review, test, and take responsibility for every change. Commits carry no per-commit AI attribution; this file is the single disclosure."
- `.gitattributes`: add `* text=auto eol=lf` as the first rule if it's missing; keep existing specific rules

## 9. Prune ⏸

Show the deletion list again, delete those `.github/stacks/<profile>/` folders (never `_template/`, `README.md`, `KEY-CHOICES.md`, or `activate.ps1`), and set their catalog **Status** to `removed (regenerate from Key choices)`.

## 10. Validate

- **Generated content only** (the activated `<component>.*` files, the managed sections, `.agent-os/product/`): no placeholder from the chosen profiles' **Placeholders** tables (case-sensitive), no match for `<[a-z][a-z-]*>` (illustrative names use `{braces}`), no `_Set by`, and no `UNINITIALIZED`. Core files, playbooks, templates, and stacks keep their generic placeholders
- Every generated file has LF line endings (`git ls-files --eol` shows no `w/crlf` after staging)
- The managed markers are balanced; every `applyTo` is a valid glob; links resolve; every file in each profile's **Files** table is activated; `.github/agent-os.yml` lists every component with its values

## 11. Commit

- **Greenfield:** `git init -b main`
- **Existing repository:** if the current branch isn't `main`, ask whether to commit there or on `agent-os-init`. Never switch branches over uncommitted work without asking
- Add `origin` if it was given
- Stage only the paths this workflow touched (`.github`, `.agent-os`, `ai-disclosure.md`, `.gitattributes`), never `git add -A`
- `git commit -m "docs: initialize project with agent os"`, then push the branch that holds the commit (no `origin`: local-only, no push; on failure, report it and keep the commit)

## 12. Summary

Report: the architecture and layout (DEC-002); components → profiles → paths; the environments and URLs; the planned security gates; the activated files; known deviations (brownfield); the pruned profiles; and the commit and push status. Next steps: `/agent spec-and-execute "what's next?"` (Phase 0), and optionally `/agent product-advisor`.

For a **polyrepo**, explain that each other repository needs the **original, uninitialized** framework and `project-init` in join mode.
