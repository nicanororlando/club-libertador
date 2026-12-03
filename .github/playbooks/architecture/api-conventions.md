# Cross-Stack API Conventions

The HTTP contract every API in the system follows, whatever the stack: BFFs, services, monoliths, and serverless HTTP functions. Because every layer uses the same envelope and pagination format, any layer can pass another layer's responses through unchanged. Stack profiles implement this contract in their `api-standards` instructions and may add stack-specific rules, but must not contradict it. Changing this contract is an architecture decision (ADR) and needs a coordinated release of every consumer.

## Routes

```
/api/v{major}/{resource}/{id?}/{sub-resource?}/{sub-id?}

/api/v1/orders
/api/v1/orders/{orderId}
/api/v1/orders/{orderId}/items/{itemId}
```

- Plural nouns for collections; singular sub-paths only for singletons (`/api/v1/users/me/preferences`)
- Path segments in `kebab-case`, JSON properties in `camelCase`, enum values as `UPPER_SNAKE_CASE` strings
- Major version in the path; a breaking change (removed or renamed field, changed type or meaning) needs a new major version or a coordinated release with every consumer
- Identifiers are opaque public ids (string or UUID); **never expose internal database keys**

## Verbs

| Verb | Use | Idempotent | Success |
|---|---|---|---|
| `GET` | Read | Yes | `200` |
| `POST` | Create, or a non-idempotent action (`/orders/{id}/cancel`) | No | `201` + `Location`, or `200`/`202` for actions |
| `PUT` | Replace a whole resource | Yes | `200` or `204` |
| `PATCH` | Partial update | Should be | `200` or `204` |
| `DELETE` | Remove | Yes | `204` |

Creation endpoints that may be retried accept an `Idempotency-Key` header and return the original result for a repeated key.

## Status codes

| Situation | Status |
|---|---|
| Invalid path, query, or body | `400` |
| Missing or invalid token | `401` |
| Authenticated but not allowed | `403` |
| Not found, or not visible to the caller (don't reveal existence) | `404` |
| Conflict with current state (duplicate, version mismatch) | `409` |
| Unsupported `Accept` / `Content-Type` | `406` / `415` |
| Rate limited | `429` with `Retry-After` |
| A dependency is unavailable, timed out, or its circuit is open | `503` |
| Unexpected failure | `500` |

Propagate a meaningful downstream `4xx` (such as `404` or `409`) instead of flattening it to `500`.

## Response envelope

Success:

```json
{
  "content": { "...": "..." },
  "metadata": { "contentItemCount": 1 },
  "links": []
}
```

Error (every `4xx` and `5xx`):

```json
{
  "errors": [
    { "code": "invalid_field", "description": "limit must be between 1 and 100", "field": "limit", "detail": { "max": 100 } }
  ]
}
```

| Field | Required | Rules |
|---|---|---|
| `code` | yes | Stable `snake_case` identifier that clients branch on; documented per route |
| `description` | yes | Short and developer-facing. Generic for `5xx` |
| `field` | no | The request field (`camelCase` path, for example `items[2].quantity`) |
| `detail` | no | Structured, non-sensitive extra data (limits, allowed values) |

- Build both shapes with shared helpers; never hand-roll JSON
- ❌ **NEVER** include stack traces, exception messages, internal URLs, database details, tokens, or personal data in `errors`
- Use this envelope instead of RFC 9457 `ProblemDetails`, so every layer has one error format
- **Pass-through:** when a downstream already returns this envelope, return its body as-is. Never wrap a serialized envelope inside another envelope

## Pagination & sorting

```
GET /api/v1/orders?offset=0&limit=20&sort=-createdAt,status
```

| Parameter | Default | Rules |
|---|---|---|
| `offset` | `0` | Zero-based; `400` if negative |
| `limit` | Route-specific, usually `20` | `400` if `< 1` or above the route maximum (usually `100`) |
| `sort` | Route-specific | Comma-separated **allowlisted** fields; `-` prefix for descending; `400` for unknown fields |

```json
{
  "content": [],
  "metadata": { "contentItemCount": 20, "pagination": { "offset": 0, "limit": 20, "total": 153 } },
  "links": [
    { "rel": "self", "href": "/api/v1/orders?offset=0&limit=20" },
    { "rel": "next", "href": "/api/v1/orders?offset=20&limit=20" }
  ]
}
```

- Every route that returns an unbounded collection is paginated
- Omit `prev` on the first page and `next` on the last
- Sorts end on a unique field so pages are stable; document whether `total` is exact or omitted for very large collections

## Headers & caching

- JSON in UTF-8; `406` for unsupported `Accept`, `415` for unsupported `Content-Type`
- Authenticated responses send `Cache-Control: no-store`
- Accept a correlation id header (`X-Correlation-Id`), generate one when it's missing, include it in logs, forward it on outbound calls, and return it in the response

## Sensitive data

- List endpoints return summary fields only; sensitive fields appear only on single-resource endpoints, behind an explicit authorization check
- Mask sensitive values by default (`***-**-1234`) unless the route's purpose is to reveal them
- Response models are separate types from persistence models

## Documentation

Every API publishes an OpenAPI document that lists every route, parameter, request body, and **every** response code it can return, with the error envelope as the error schema. In a microservices system the documents are also published to `packages/contracts/` (single repo) or to a shared location recorded in `architecture.md` (polyrepo). Each environment exposes its document (API9).
