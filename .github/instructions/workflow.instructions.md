---
applyTo: "**"
---

# Workflow: Gate, Git, Delivery

## Validation gate

- Before every commit, run the gate of every component the change touches. The commands are under **Build & Validation** in `copilot-instructions.md`; the full checklist is in `<component>.definition-of-done.instructions.md`
- A change to a shared path (`packages/`, contracts, root config) runs the gate of every dependent component; each component's CI `PATHS` pattern lists the shared paths it depends on
- Never commit with failing tests or with lint, type, or format errors. Fix what you broke; report failures that were already there

## Definition of done

The gate passes; the required tests exist; the component checklist is met; architecture and security rules hold; docs and instructions are updated; the diff has no secrets, commented-out code, unused imports, or unrelated formatting; visible UI was smoke-tested at mobile and desktop widths with the keyboard and no console errors.

## Git

- **Branch:** one per spec, named after the spec folder without its date (`2026-11-23-contact-form` → `contact-form`). On `main`, `development`, or `staging`, create the branch and push it. On another feature branch, ask first. Not a repository yet: ask for the remote URL, then `git init -b main`
- **Commits:** Conventional Commits, `<type>[(<component>)]: <description>`, where type is one of `feat fix docs style refactor test build chore`. One commit per completed parent task; changes to instructions or docs use `docs:`
- **Push** right after each commit (`git push -u origin <branch>`); a local-only project (no `origin`, recorded in `copilot-instructions.md`) skips pushing without reporting it. If the push fails, keep the commit, record `⚠️ Push failed: <reason>` (in `tasks.md` during a spec), report it, and continue. Never work around network or security controls
- **Never:** `Co-authored-by` or other AI-attribution trailers, or AI-generation header comments (`ai-disclosure.md` is the single disclosure); force-push, history rewrites, or branch deletion unless explicitly asked; pull requests unless asked
- **Merging:** `main` is protected. The developer merges spec branches through a PR (the agent opens one only when asked). A PR targets `main`, needs green required checks, and describes the goal, the changes per component, the tests, how to verify, and the call-outs from each component's definition of done

## Delivery

Each merge to `main` builds once and deploys to **n2a** (`deploy.yml`, after the security gates). **n1** (standard mode only) and **prod** are approved promotions of the same artifact (`promote.yml`), and automation verifies every environment (`.github/playbooks/delivery.md`). Never deploy, or change environment configuration or secrets, outside the pipeline.

## Instructions are code

Keep the instructions true. When a change adds or removes a component, stack, data store, command, folder convention, CI workflow, environment, or recurring issue, propose the instruction update (`.github/playbooks/self-maintenance.md`) and apply it only after approval. Never weaken a rule to make a change pass.
