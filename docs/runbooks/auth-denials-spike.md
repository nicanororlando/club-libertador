# Alert: auth-denials-spike

**Meaning:** more than 200 responses with 401, 403 or 429 within 10 minutes. It can be an attack (credential stuffing, token replay, scraping, code guessing at counters) or a broken release (tokens rejected for everyone). Severity: ticket, treated as a security signal.

**Dashboard:** `club-api (<env>)` → "401 / 403 / 429" and "Denials by code" (`club_api.auth.denied`: `email_not_verified`, `subscription_required`, `business_plan_required`, `admin_required`, `mfa_required`, `account_deleted`, …).

## First checks

1. Which code dominates?
   - 401 for everyone after a deploy or an Auth0 change → token validation (issuer/audience/custom domain) broke: [rollback](rollback.md) or fix the Auth0 settings.
   - 403 `origin_forbidden` → requests bypassing the edge, or the origin secret rotated without the Container App reading it (restart the revision).
   - 429 → rate limits hit: one IP or many? Cloudflare → Security → Events for the same window.
   - `mfa_required` / `admin_required` → admin sessions without MFA or someone probing admin routes.
2. Auth0 → Monitoring → Logs: failed logins, brute-force or suspicious-IP blocks.
3. Cloudflare → Security → Events: block or challenge the source at the edge (WAF custom rule) if it's abusive.

## Mitigation

Block at the edge, keep the API's own limits, and record the incident (no personal data) in the issue. If a real account looks compromised, block the user in Auth0 and revoke its sessions.
