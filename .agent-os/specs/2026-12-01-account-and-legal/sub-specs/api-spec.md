# API Spec: Account and Legal

Conventions: `.github/playbooks/architecture/api-conventions.md`; policies from spec 07 (`Infrastructure/Auth/Policies.cs`). Every route can also return 429 `rate_limited` (with `Retry-After`); every non-anonymous route can return 401 `unauthorized`; routes with a policy can return 403 with the policy's failure code (spec 07).

| Method & path | Policy | Success | Errors |
|---|---|---|---|
| `GET /api/v1/users/me/export` | `MemberUnverified`, rate 3/hour per member | 200 JSON, `Content-Disposition: attachment; filename="club-libertador-datos.json"` | 401 · 429 |
| `DELETE /api/v1/users/me` | `MemberUnverified`, rate 3/hour | 202 | 400 `confirmation_required` (body `{ confirm: "ELIMINAR" }` missing) · 401 · 409 `deletion_in_progress` · 429 |
