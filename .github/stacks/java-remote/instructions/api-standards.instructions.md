---
applyTo: "<component-path>/**/*.java"
---

# API Standards (<component>, `java-remote`)

The contract is `.github/playbooks/architecture/api-conventions.md` (routes, verbs, status codes, envelope, pagination, headers). Read it before adding or changing a route; if this file and the contract disagree, the contract wins. Below is how this stack implements it.

- **Routes:** `/api/v{major}/{plural-resource}/...`, declared only in `routes/*Router` beans. Keep the prefix in configuration or a shared constant, never hard-coded per router
- **Envelope:** build responses only with `ApiResponse.of(...)` and the `ApiErrors.*` helpers in `common/`. `5xx` descriptions are generic; never `e.getMessage()`
- **Pass-through:** when a downstream returns the shared envelope, return its body unchanged. Never wrap a serialized envelope in another one
- **Downstream status:** propagate a meaningful downstream `4xx` (`404`, `409`) and map unavailable, timed-out, or open-circuit downstreams to `503`
- **Pagination:** validate `offset`, `limit`, and `sort` in the handler (`400` on invalid values). When aggregating downstream pages, stream them or cap them; never load an unbounded number of pages
- **Headers:** `Cache-Control: no-store` on authenticated responses; read `X-Correlation-Id` (or generate one), put it in the MDC, forward it downstream, and return it
- **Sensitive data:** list routes return summary DTOs; sensitive fields only on single-resource routes behind an explicit authorization check, masked by default
- **OpenAPI:** document every route inline with `SpringdocRouteBuilder`: `tag`, a unique camelCase `operationId`, `description`, every parameter, the request body, and **every** response code (`400`, `401`, `403`, `404`, `503`, ...). Check that Swagger UI renders it
