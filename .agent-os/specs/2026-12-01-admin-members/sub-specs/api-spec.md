# API Spec: Admin Members

Conventions: `.github/playbooks/architecture/api-conventions.md`; policies from spec 07 (`Infrastructure/Auth/Policies.cs`). Every route can also return 429 `rate_limited` (with `Retry-After`); every non-anonymous route can return 401 `unauthorized`; routes with a policy can return 403 with the policy's failure code (spec 07).

| Method & path | Body / query | Success | Errors |
|---|---|---|---|
| `GET /api/v1/admin/members` | `offset`, `limit` ≤ 100, `q` ≤ 100 (prefix of email or name, case/accent-insensitive), `status` ∈ {NONE, ACTIVE, PAST_DUE, PAUSED, CANCELLED, COMPLIMENTARY}, sort `-createdAt` (default), `email` | 200 paged `AdminMemberSummary` | 400 |
| `GET /api/v1/admin/members/{memberId}` | — | 200 `AdminMemberDetail` | 404 `member_not_found` |
| `POST /api/v1/admin/members/{memberId}/complimentary` | `{ months: 1..24, plan }` | 200 `AdminMemberDetail` | 400 · 404 · 409 `concurrent_update` |
| `DELETE /api/v1/admin/members/{memberId}/complimentary` | — | 204 | 404 (member or no complimentary access) |
| `PUT /api/v1/admin/members/{memberId}/roles/admin` | — | 204 | 404 |
| `DELETE /api/v1/admin/members/{memberId}/roles/admin` | — | 204 | 404 · 409 `cannot_revoke_own_admin` |
| `GET /api/v1/admin/stats/members` | — | 200 `{ totalMembers, entitledMembers, payingMembers, complimentaryMembers }` | — |
