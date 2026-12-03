# Spec: Security CI

> Created: 2026-12-01 · Status: Planning · Order: 05 · Model: per task (standard: 1 · light: 2, 3, 4) · Roadmap: Phase 0 › Security CI

## Overview

Add the security gates of DEC-005 to the repository: `security.yml`, Dependabot, the ZAP rules file and the API contract breaking-change check.

## User Stories

### Nothing vulnerable ships

As the owner, I want every push and PR scanned for secrets, code flaws, vulnerable or badly licensed dependencies and misconfigurations, so that nothing insecure reaches n2a or prod.

## Scope

1. **security.yml** - from `.github/templates/workflows/security.yml` with CodeQL (`csharp`, `javascript-typescript`) and Dependency Review.
2. **Dependabot** - from `.github/templates/dependabot.yml` for every ecosystem in the repository.
3. **ZAP rules** - `.zap/rules.tsv` from `.github/templates/zap-rules.tsv`.
4. **Contract check** - `oasdiff breaking` on `services/club-api/openapi/v1.json` in `club-api-ci.yml`.

## Out of Scope

- Branch protection and required checks (spec 06), the ZAP run itself (spec 06).

## Expected Deliverable

1. On a PR, the `security / ...` jobs run and pass on the current tree; a test commit with a fake secret on a scratch PR fails `security / secrets` (then reverted).
2. Dependabot opens update PRs for npm, NuGet, GitHub Actions, Terraform and Docker.
3. A PR that removes a field from the committed OpenAPI document fails `club-api gate` with an `oasdiff` breaking-change error.
