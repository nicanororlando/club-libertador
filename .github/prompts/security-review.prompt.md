---
agent: 'agent'
description: 'Security review (OWASP Top 10:2025, API Top 10, ASVS) of the repo, a component, a spec, a branch, or an environment URL, with a findings report'
---

# Security Review

Input: a scope, which is the whole repository (default), a component, a spec folder, a branch or diff, or an environment (`local`, `n2a`, `n1`; `prod` only with passive and read-only checks).

**Rules:** review only systems this repository owns, and only environments you're authorized to test. No active scans or attacks against prod; no exploit code beyond a minimal proof. Never print secrets you find; give the location and type, redacted.

## 1. Context

Read `.github/playbooks/security.md`, `architecture.md` (trust boundaries, data ownership), `delivery.md`, and the critical rules and API standards of each component in scope.

## 2. Automated evidence

Run what's available, and record anything that couldn't run and why:

| Check | Command (from the repo root or the component) |
|---|---|
| Secrets | `gitleaks detect --source . --redact` (or its container) |
| Dependencies & licenses | `osv-scanner scan source -r .` (and `--licenses=<allowlist>`); `npm audit --omit=dev`; `dotnet list package --vulnerable --include-transitive`; `uv run pip-audit`; Gradle dependency-check, if configured |
| Filesystem, images, IaC | `trivy fs --scanners vuln,misconfig .`; `trivy image <image>`; `trivy config infra/` |
| SAST | `semgrep scan --config p/owasp-top-ten`, or the CodeQL results on GitHub |
| Headers (environment) | From `automation/`: `TARGET_ENV=<env> npx playwright test --project=security` |
| CI | Workflow `permissions:`, unpinned third-party actions, secrets in logs |

## 3. Manual review

Go through the checklist in `security.md` (A01-A10 and the API additions), plus the AI table for components that call models, focusing on: authentication and authorization on every endpoint and resource (BOLA/BFLA); prompt injection paths, tool permissions, and tenant isolation in retrieval (AI); input validation and injection sinks; secrets and configuration; error handling and logging (no personal data); headers, CSP, and cookies; SSRF and outbound calls; file handling; dependencies; CI/CD and infrastructure permissions; and non-production exposure.

## 4. Report

Write `.agent-os/security/YYYY-MM-DD-<scope>.md`. If the repository is public, keep a report with unfixed High/Critical findings out of git and in a private tracker instead.

```markdown
# Security Review: [scope]
> Date · Reviewer: agent · Baselines: OWASP Top 10:2025, API Top 10:2023, ASVS 5.0 L2
## Summary
[Risk posture in 2-3 sentences; counts per severity]
## Findings
| ID | Severity | OWASP | Location | Evidence | Fix |
|---|---|---|---|---|---|
## Passed checks
## Not checked (and why)
```

## 5. Follow-up ⏸

- Offer a fix spec for Critical/High findings: `/agent spec-and-execute "fix security findings SR-..."`. Fixes include regression tests
- Medium findings go into the roadmap, or become an accepted-risk ADR (owner and expiry date) if the developer chooses
- Commit the report (`docs: add security review [scope]`) and push, unless the public-repository rule applies
