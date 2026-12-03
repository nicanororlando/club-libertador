# Technical Spec: Capacity and Go-live

## Requirements

### Capacity

- Seed volume on n2a: a `capacity` seed contributor (admin seed endpoint, spec 12, parameter `profile=capacity`, n2a only) creating 10,000 members, 150 businesses, 140 promotions and 50,000 redemptions over 12 months.
- `automation/perf/suite.js` (k6) combining `discovery.js` (spec 15), `credential.js` (spec 17), `redemption.js` (spec 18) and `GET /users/me`, 200 VUs for 10 minutes with the mix: 60% feed/detail, 25% credential refresh, 10% me, 5% redemption; thresholds from `delivery.md` › Observability & performance.
- Tuning loop: when a threshold fails, check slow queries (Atlas profiler), indexes (`explain`), outbox lag and Container Apps CPU; fixes go in this spec with a test; results (p95 per scenario, error rate, CPU, Atlas ops/s) recorded in `delivery.md` › Capacity results and `architecture.md` › Capacity assumptions › Verified by.

### Production stack

- Atlas prod: **Flex** tier (continuous snapshots) instead of M0, decided here because M0 has no backups and the go-live checklist requires a restore test; update `delivery.md` › Progressive scaling (start Flex in prod; n2a stays M0).
- DEC-007 review: decide between keeping the open access list (with Flex) or a static egress (Container Apps workload profile + NAT gateway, about USD 30/month) with an IP allowlist; record the outcome in `decisions.md`.
- Apply `infra/envs/prod` through `promote.yml` (first apply with `PROD_BACKEND_ENABLED=true`), including the prod Auth0 tenant (spec 07 module) with:
  - a custom email provider for verification, reset and passwordless emails (Auth0's built-in provider is for testing only); provider chosen in this spec's first task with a free tier (for example Brevo or Resend), recorded as DEC-next, sender `no-reply@clublibertador.com` with SPF, DKIM and DMARC records in the Cloudflare `edge` module;
  - MFA for admins, breached-password detection, custom domain.
- Prod secrets entered in the `prod` environment: Mercado Pago production credentials and webhook secret (webhook URL registered in Mercado Pago), Cloudinary prod folder, VAPID keys, `BOOTSTRAP_ADMIN_EMAIL` (removed after the first admin exists).
- Automation prod account: an Auth0 user with complimentary CUSTOMER access granted by the first admin (spec 11), used by `@readonly` specs (discovery, credential).

### Go-live checklist (`delivery.md` › Prod go-live, executed and ticked in `tasks.md`)

1. Legal texts reviewed and the "Borrador" mark removed (spec 10); AAIP database registration filed; consumer "Botón de baja" visible.
2. Prod infra applied; `/api/health` reports the promoted SHA; headers and `@security` pass.
3. Real subscription with a real card at the lowest plan, refunded in Mercado Pago; webhook events visible in `billingEvents`.
4. Owner's test business pairs a device and redeems the owner's credential; then the test data is removed.
5. Rollback drill: promote the previous version and back.
6. Restore drill: Atlas snapshot restored into a scratch Flex cluster; record time to restore.
7. Alerts: trigger a test alert end to end.
8. `/agent security-review` on the whole repository and environments; high/critical findings fixed before announcing.

## Affected Components

- automation (perf suite, seed profile use), club-api (capacity seed contributor, tuning fixes), infra (prod apply, Atlas tier, email DNS), product docs.

## Existing Pattern Reuse

- k6 scripts from specs 15, 17, 18; seed contributors (spec 12); promotion workflow (spec 06); Auth0 module (spec 07).

## Security

- Cites `security.md` §2 and §4 (Before go-live). New control rows: email sender authentication (SPF/DKIM/DMARC); prod backups and restore tested.

## Delivery

- New names for `delivery.md`: `AUTH0_EMAIL_PROVIDER_API_KEY` (already listed), `PROD_BACKEND_ENABLED` set to `true`; Atlas Flex cost (≈ USD 8–30/month) in the cost estimate.

## Instruction Impact

### After implementation

- `delivery.md`: capacity results, restore time, go-live date; `architecture.md` › Capacity assumptions › Verified by; roadmap Phase 4 items ticked.

## Open Questions

- Email provider choice (owner decides in the first task).
- The capacity seed volume assumes the 12-month target in `architecture.md`; adjust if the owner expects more.
