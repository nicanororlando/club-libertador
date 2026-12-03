# API Spec: Live Credential

Conventions: `.github/playbooks/architecture/api-conventions.md`; policies from spec 07 (`Infrastructure/Auth/Policies.cs`). Every route can also return 429 `rate_limited` (with `Retry-After`); every non-anonymous route can return 401 `unauthorized`; routes with a policy can return 403 with the policy's failure code (spec 07).

| Method & path | Policy | Success | Errors |
|---|---|---|---|
| `POST /api/v1/users/me/credential` | `Entitled`, rate 12/min per member | 201 `CredentialResponse` | 401 · 403 `subscription_required` / `email_not_verified` · 429 · 503 `credential_unavailable` (word allocation failed) |

`CredentialResponse`: `{ qrUrl, words: [noun, adjective], expiresAt, refreshAfterSeconds: 25, memberDisplayName, plan }`.

Implementation notes (club-api, 2026-12-02): `qrUrl` = `{APP_PUBLIC_URL}/r/v1.{jti}.{expUnix}.{sig}` (59-character token); `words` = `[noun, adjective]` with accents, the adjective in the noun's gender; `expiresAt` = issue time (whole seconds) + 45 s; `plan` is the member's effective plan, read from `members` per request (nullable in the schema; always set for an entitled member); no `Location` header (a credential has no resource to read back). Rate limit policy `credentials` (12 per minute per member, fails closed → 503 `dependency_unavailable` if the limiter is down).