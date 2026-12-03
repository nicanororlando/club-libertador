---
applyTo: "<component-path>/**/*.cs"
---

# API Standards (<component>, `net-services`)

The contract is `.github/playbooks/architecture/api-conventions.md` (routes, verbs, status codes, envelope, pagination, headers). Read it before adding or changing an endpoint; if this file and the contract disagree, the contract wins. Below is how this stack implements it.

- **Route groups:** one `MapGroup("/api/v1/{plural-resource}")` per feature with `.WithTags(...)` and `.RequireAuthorization({policy})`. Use route constraints only for format (`{orderId:guid}`); business validation belongs in validators
- **JSON:** `System.Text.Json` with camelCase properties and enums as strings (`JsonStringEnumConverter`). Expose public ids only, never `ObjectId`/`_id`. Response models are separate types from documents
- **Results:** handlers return `Results<...>` unions with `TypedResults` (`Created` with `Location` for creates). Creates that may be retried accept `Idempotency-Key` and return the original result for a repeated key
- **Envelope:** use `ApiResponse.Of(...)` and `ApiErrors.*` in `Common/`, with error codes as constants. The validation filter turns FluentValidation failures into one error per field (camelCase path). Don't use `ProblemDetails`; the global exception handler returns a generic `500` envelope
- **Status:** not owned → `404`; version conflict or unique-index violation → `409`; dependency unavailable → `503`
- **Pagination:** validate `offset`, `limit`, and `sort` against an allowlist mapped to indexed fields; always append a unique field to the sort. `total` comes from `CountDocumentsAsync` with the same filter (document it if it's omitted for huge collections)
- **Headers:** `Cache-Control: no-store` on authenticated responses; read `X-Correlation-Id` (or generate one), put it in the logging scope, forward it on outbound calls, and return it
- **OpenAPI:** every endpoint gets `.WithName("camelCaseOperationId")` (unique) and `.WithSummary(...)`. For error statuses not in the `Results<...>` union (`400`, `401`, `403`, `409`, `503`), add `.Produces<ApiErrorResponse>(...)`. Check `/openapi/v1.json`
