# Alert: prod-smoke-failed

**Meaning:** the hourly `@readonly` automation run against prod (`.github/workflows/automation.yml`, schedule `0 * * * *`) failed. GitHub emails the owner about failed scheduled runs (the account that last changed the schedule). The check is from outside, through the edge, so it also covers "`/api/health` down from outside" once the backend is live.

**Where:** GitHub Actions → `automation` → the failed run → the log of the "Run suite" step (the failed test, its error and its retries). Prod runs keep no report, trace or screenshot: the repository's artifacts are public and those files hold the automation account's credentials. To see more, reproduce it from your machine (`TARGET_ENV=prod npx playwright test --grep @readonly` in `automation/`, with the account in `.env.local`; never upload its report).

## First checks

1. Which test failed? `@security` header checks, the home page, `/api/health` (status and version), sign-in (`@backend`, after go-live)?
2. Re-run the job once: a single transient failure (network, Auth0 hiccup) that passes on retry needs no action beyond noting it.
3. Persistent failure:
   - Web down or wrong content → Cloudflare Pages deployment of `clublibertador-prod` (Pages → Deployments); redeploy the last good version with [rollback](rollback.md).
   - `/api/health` failing or wrong version → see [slo-burn-rate-fast](slo-burn-rate-fast.md).
   - Headers changed → `apps/web/public/_headers`, the zone settings (`infra/modules/zone`) or the Worker.
   - Sign-in failing → Auth0 tenant status and the automation account ([automation-accounts.md](automation-accounts.md); its password may have been rotated without updating the secret).

## Mitigation

Roll back if a release caused it; otherwise fix forward. Never make the prod suite write data to "fix" a test: prod automation is read-only by design.
