# API Spec: Sign-in and Members

Conventions: `.github/playbooks/architecture/api-conventions.md`; policies from spec 07 (`Infrastructure/Auth/Policies.cs`). Every route can also return 429 `rate_limited` (with `Retry-After`); every non-anonymous route can return 401 `unauthorized`; routes with a policy can return 403 with the policy's failure code (spec 07).

| Method & path | Policy | Success | Errors |
|---|---|---|---|
| `GET /api/v1/users/me` | `MemberUnverified` | 200 `MeResponse` | 401 |
| `POST /api/v1/users/me/verification-email` | `MemberUnverified`, rate 1/min per member | 202 | 401 · 409 `email_already_verified` · 429 · 503 `identity_unavailable` |
| `POST /api/v1/client-errors` | anonymous, rate 10/min per IP, body ≤ 4 KB | 202 | 400 `invalid_field` · 413 · 429 |

`MeResponse`: `{ id, email, emailVerified, displayName, isAdmin, plan, entitled, trialAvailable (= !trialUsed), subscription: { status, plan, trialEndsAt, pausedUntil, paidThrough, accessUntil } | null, complimentary: { plan, until } | null }`.

Client errors: `{ message ≤ 500, stack ≤ 2000, path ≤ 200, release ≤ 40 }`, logged as a warning with the correlation id; query strings and anything after `#` stripped from `path`. Registered in `AnonymousEndpoints.cs` (spec 02) with its reason.
