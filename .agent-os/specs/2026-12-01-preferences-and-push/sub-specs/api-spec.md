# API Spec: Preferences and Push Notifications

Conventions: `.github/playbooks/architecture/api-conventions.md`; policies from spec 07 (`Infrastructure/Auth/Policies.cs`). Every route can also return 429 `rate_limited` (with `Retry-After`); every non-anonymous route can return 401 `unauthorized`; routes with a policy can return 403 with the policy's failure code (spec 07).

| Method & path | Policy | Body | Success | Errors |
|---|---|---|---|---|
| `GET /api/v1/users/me/preferences` | `Member` | — | 200 `Preferences` | 401 |
| `PUT /api/v1/users/me/preferences` | `Member` | `Preferences` | 200 | 400 · 401 |

| Method & path | Policy | Body | Success | Errors |
|---|---|---|---|---|
| `GET /api/v1/push/public-key` | anonymous | — | 200 `{ publicKey }` | — |
| `POST /api/v1/users/me/push-subscriptions` | `Member`, rate 10/hour | `{ endpoint, keys: { p256dh, auth } }` | 201 (upsert by endpoint, reassigned to the caller) | 400 · 401 |
| `DELETE /api/v1/users/me/push-subscriptions` | `Member` | `{ endpoint }` | 204 | 401 · 404 |
