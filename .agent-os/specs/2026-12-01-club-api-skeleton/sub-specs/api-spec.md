# API Spec: Club API Skeleton

Conventions: `.github/playbooks/architecture/api-conventions.md`. The health routes follow the delivery health contract (`.github/playbooks/delivery.md`): a bare JSON object, not the envelope.

| Method & path | Access | Success | Errors |
|---|---|---|---|
| `GET /api/health` | anonymous (origin secret required when configured) | 200 `{ "status": "UP", "version": "<commit sha>" }` (`local` when not built by CI) | 403 `origin_forbidden` · 503 `{ "status": "DOWN", "version" }` when the MongoDB ping fails |
| `GET /api/health/live` | anonymous, origin secret exempt (platform liveness probe) | 200 `{ "status": "UP" }` (no dependencies) | — |
| `GET /api/health/ready` | anonymous, origin secret exempt (platform readiness probe) | 200 `{ "status": "UP" }` | 503 `{ "status": "DOWN" }` |
| any other `/api/**` without a valid token | — | — | 401 `unauthorized` (envelope) |

`version` comes from the `SourceRevisionId` build property (`--build-arg SOURCE_REVISION`, spec 06). All responses carry `Cache-Control: no-store`, the security headers and `X-Correlation-Id`.
