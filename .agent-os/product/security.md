# Security & Privacy

> Generic checklists: `.github/playbooks/security.md`. Specs cite sections of this file and add rows when they introduce a threat or control.

## 1. External threats

| Threat | Controls | Spec | Verified by |
|---|---|---|---|
| Account takeover (credential stuffing, brute force) | Auth0 Universal Login with brute-force protection and breached-password detection; passwordless codes expire and are single use; MFA for administrators; generic sign-in errors | Phase 1: Sign-in with Auth0 | Auth0 tenant config in IaC review; automation `@security` sign-in checks |
| Forged or replayed tokens (A07) | JWT bearer validation of issuer, audience, expiry, signature and an RS256-only allowlist; short-lived access tokens with refresh token rotation; tokens kept in memory, never in `localStorage` | Skeleton: club-api; Phase 1 | Integration tests: expired, wrong audience, wrong issuer, `alg: none` → 401 |
| Stale or escalated privileges | Plan, subscription status and admin role read from `members` on every request (never from token claims or client data); admin role granted only by another admin or the go-live bootstrap; an admin can't revoke their own role | Phase 1: Members and entitlements | Tests: a change applies on the next request; non-admin → 403 |
| Broken object-level access (BOLA/IDOR, A01, API1) | Owner filter on every business, promotion and device query; not-owned → 404; explicit request models (no mass assignment) | Phase 2: Business and promotion; Phase 3 | Integration tests per endpoint with a second owner |
| Redemption with a screenshot or a shared recording | QR carries a signed token valid 45 s (renewed every 25 s) with a unique id used once; live animation and clock on the credential screen; the server checks the subscription at scan time | Phase 3: Live credential | Unit tests (expiry, reuse, signature); automation flow with an expired token |
| Two-word code guessing | Two words (≥ 500,000 combinations), valid 45 s, entered only on a paired counter device, locked after 5 misses per device or 20 per business within 10 minutes | Phase 3: Fallback code | Tests: brute-force attempts hit 429 and are logged |
| A member lends their phone or account | Green screen shows the member's name (and optional photo) for the employee; redemptions per member visible to admins; accepted residual risk (same as card-based clubs) | Phase 3 | Admin report review |
| Stolen or rogue counter device | Pairing by the owner with a one-time code; device credential stored hashed, `__Host-` HttpOnly cookie, `SameSite=Strict`, `Origin` allowlist; owner can list and revoke devices; suspending a business revokes them | Phase 3: Counter devices | Tests: revoked or other-business device → 401/404; CSRF without `Origin` → 403 |
| Forged Mercado Pago webhooks or replays (A08) | `x-signature` HMAC verified in constant time with a timestamp tolerance; state re-read from the Mercado Pago API before acting; idempotent by event id | Phase 1: Mercado Pago subscriptions | Tests: bad signature → 401, duplicate event → no second change |
| Malicious image upload | Browser uploads directly to Cloudinary with a short-lived signed upload (single public id, type and size limits); the API confirms format, size and dimensions before attaching it; Cloudinary re-encodes on delivery; no malware scan (images only, re-encoded): accepted risk, see DEC-005 | Phase 2: Promotion image | Tests: wrong type, oversized, foreign public id → 400 |
| Scraping and resource abuse (API4, API6) | Paging limits (max 100), body limits, timeouts, rate limits per user and IP stored in MongoDB (shared across replicas), stricter limits on redemption and pairing; Cloudflare WAF and bot rules | Skeleton: club-api; Phase 2 | Tests: limit → 429 with `Retry-After`; k6 |
| Origin bypass (calling Container Apps directly) | Origin secret header added by the Cloudflare Worker, checked in constant time, rotated every 90 days | Infrastructure | Automation: direct origin call → 403 |
| Database reachable from the internet | Atlas access list `0.0.0.0/0` accepted (DEC-007): TLS, generated 32-character password scoped to one database and rotated every calendar quarter (Atlas M0 and FLEX can't alert on failed authentications; DEC-007 note of 2026-12-03); revisited at go-live | Infrastructure; Capacity and go-live | DEC-007 review in spec 23 |
| Deleted account recreated with a still-valid token | Subject tombstones (`deletedSubjects`) checked before creating a member | Account and legal | Integration test |
| Spoofed club emails | SPF, DKIM and DMARC for `no-reply@clublibertador.com` | Capacity and go-live | DNS check at go-live |
| XSS and clickjacking | CSP and header baseline (playbook) at the edge and in the API; React escaping; no raw HTML from user content | Skeleton: web; Delivery pipeline | Automation `@security` headers; ZAP baseline |
| Non-production exposure | Cloudflare Access on n2a, `noindex`, separate tenants, secrets and data, synthetic data only | Infrastructure | Automation `@security` on n2a |

## 2. Own security (how we build and operate)

- **Code:** every change passes its component gate and the security workflow (gitleaks, CodeQL `security-extended`, Dependency Review, osv-scanner with the license allowlist (DEC-009), Trivy fs/IaC/image); high or critical findings block merge and promotion.
- **Supply chain:** lockfiles committed; third-party actions pinned to a commit SHA; SBOM and build provenance attestation for each artifact, verified before deploy; images from GHCR only.
- **Secrets:** only in GitHub Environments, Azure Container Apps secrets and Cloudflare/Auth0/Atlas stores; OIDC federation from GitHub to Azure (no long-lived cloud keys); no secret in code, tests, logs or committed configuration.
- **Least privilege:** per-environment deploy identities; the Atlas database user of `club-api` has read/write on its database only; the Cloudflare token is scoped to the zone and Pages project.
- **Changes:** Conventional Commits; `main` protected once the delivery pipeline exists (required gates); prod promotion approved by @nicanororlando.
- **People and coding agents:** one maintainer with MFA on GitHub, Auth0, Azure, Cloudflare, Atlas, Mercado Pago and Cloudinary; coding agents follow `.github/instructions/` and never push secrets.
- **Privileged access:** platform administrators use the in-app admin role (MFA required); no direct database access to prod except break-glass by the owner, logged in `decisions.md`.
- **Resilience:** timeouts and the standard resilience handler on every outbound call; fail closed on authorization; idempotent webhooks and outbox handlers.
- **Observability and response:** audit log of sign-ins, denials, admin actions, pairing and redemptions (ids and correlation id only); alerts per `delivery.md`; incidents recorded in `decisions.md`.

## 3. Data protection & privacy

- **Data held:** account email, display name, Auth0 subject; plan and subscription state; Mercado Pago subscription and payment ids (no card data); business contact data; redemption history (member, business, time); counter-device names.
- **Encryption:** TLS everywhere outside local, HSTS; Atlas and Azure encrypt at rest; device credentials and pairing codes stored hashed.
- **Retention** (implemented by spec 22's nightly jobs):

| Data | Module | Period | Action |
|---|---|---|---|
| Members | members | while the account exists | deleted on account deletion (spec 10) |
| Billing subscriptions and payments | billing | 10 years after the payment (to confirm with an accountant) | delete |
| Mercado Pago notifications | billing | 180 days | TTL |
| Deleted or ended promotions and their images | catalog | 12 months | delete |
| Redemptions | redemption | 24 months | anonymize member id, name and credential id |
| Credentials, pairing codes, limit claims | redemption | minutes to the promotion's end | TTL |
| Revoked counter devices | redemption | 90 days | delete |
| Push subscriptions | notifications | until unsubscribed, 5 failures or 180 days idle | delete |
| Notification log | notifications | 30 days | TTL |
| Deletion records | members | 400 days after completion (the identity subject is removed at completion) | TTL |
| Image upload tickets and images never attached | catalog | 2 hours | Nightly retention job (`catalog-uploads`) |
| Logs and traces | platform | 30 days | platform retention |

- **Backups** (consistency with the table above): deleted or anonymized data stays in database backups until the last snapshot that holds it expires, never longer than **28 days**. n2a (M0, synthetic data only) has none; prod on Atlas FLEX keeps the last 8 daily snapshots (Atlas-managed; stored in Ireland for São Paulo clusters, EU, considered adequate under Ley 25.326); on M10 the `modules/data` › `backup` policy keeps a 2-day point-in-time window, 7 daily and 4 weekly snapshots, and its validation rejects anything beyond 28 days. Key Vault soft delete keeps deleted secrets 7 days (n2a) / 90 days with purge protection (prod); Log Analytics 30 days. A restore into prod must re-apply account deletions completed after the snapshot (`docs/runbooks/go-live.md` › Restore drill) before reopening; the privacy policy states the 28-day bound.

- **Member rights:** profile export and account deletion from `/cuenta` (spec 10); cancellation as easy as subscribing ("botón de baja").
- **Applicable law:** Argentina, Ley 25.326 (personal data) and its rules: database registration with the AAIP, consent and purpose in the privacy policy, access and deletion requests answered in time; consumer protection rules for subscriptions.
- **AI providers:** none.

## 4. Verification plan

| When | What |
|---|---|
| Every push and PR | Component gates, security workflow (secrets, SAST, dependencies, licenses, Trivy) |
| Every n2a deploy | Automation `@smoke @regression @security`, ZAP baseline |
| Every prod promotion and hourly | Automation `@readonly` (headers, health, version) |
| Each product phase release | `/agent security-review` of the phase's specs; k6 on n2a |
| Before go-live | Full security review, go-live checklist (`delivery.md`), restore test |
| Every 90 days | Rotate the origin secret and `CREDENTIAL_SIGNING_KEY` (current and previous accepted) and the database user's password (Terraform does the three at the first apply of each calendar quarter); review Auth0 and platform access |
