# Technical Spec: Security CI

## Requirements

- Copy `.github/templates/workflows/security.yml` → `.github/workflows/security.yml`: CodeQL matrix `[csharp, javascript-typescript]` (`security-extended`, fails on open critical/high alerts), gitleaks, osv-scanner (dependencies and licenses with `ALLOWED_LICENSES` default), Trivy fs (vulnerabilities and misconfiguration incl. `services/club-api/Dockerfile` and `infra/`), Dependency Review on PRs; third-party actions pinned to a commit SHA; minimal `permissions:`; `workflow_call` enabled for `deploy.yml`.
- Repository variables: `CODEQL_ENABLED=true`, `GHAS_ENABLED=true` (GitHub Code Security, DEC-005); `ALLOWED_LICENSES` unset (default list).
- `.github/dependabot.yml` from the template: `npm` (`/apps/web`, `/automation`), `nuget` (`/services/club-api`), `github-actions` (`/`), `terraform` (`/infra/envs/n2a`, `/infra/envs/prod`, `/infra/bootstrap`), `docker` (`/services/club-api`); weekly, grouped minor/patch.
- `.zap/rules.tsv` from `.github/templates/zap-rules.tsv` unchanged.
- `club-api-ci.yml`: a step after the gate on PRs runs `oasdiff breaking origin/main:services/club-api/openapi/v1.json services/club-api/openapi/v1.json --fail-on ERR` (skipped when the base file doesn't exist).
- `gitleaks` config `.gitleaks.toml` allowlisting only `.env.example` placeholder values.

## Affected Components

- Repository CI (`.github/`), club-api CI workflow.

## Existing Pattern Reuse

- The templates in `.github/templates/` are the pattern; no other workflows exist besides the component gates from specs 01–04.

## Delivery

- Verification baseline: record the first run's durations and findings (expected: none high/critical) in the spec's tasks.

## Instruction Impact

### After implementation

- `copilot-instructions.md` › Build & Validation: note the `security / ...` jobs and the contract check; `.github/README.md` project section unchanged.
