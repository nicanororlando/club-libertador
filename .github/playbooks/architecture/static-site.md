# Playbook: Static Site / JAMstack

A pre-built frontend (SPA or static-generated pages) served from a CDN or static host. There is no backend of its own; dynamic needs go to third-party services or a few serverless functions.

## Shape

```
Browser → CDN / static host (HTML, JS, CSS, assets)
        → third-party or serverless endpoints (forms, search, analytics)
```

## Layout

`apps/web/` (for example a `web-react` profile) plus `automation/`. When serverless functions are added, put them in `services/<fn-group>/` and add the [serverless](serverless.md) playbook.

## Rules

- Everything shipped to the browser is public: no secrets, tokens, or private keys in client code or build-time environment variables
- Every external call has a user-visible failure state and a timeout
- Content, copy, and configuration live in typed data modules, not hard-coded in components
- Accessibility and performance (Core Web Vitals) are part of the definition of done
- Mock every external endpoint in unit tests and e2e tests; tests never call real services

## Testing focus

Component and accessibility tests for every UI state, e2e tests for user flows on desktop and mobile, and a production build in CI.

## Evolution

When the site needs its own users, sessions, or business data, add a backend: a [layered monolith](monolith.md) or [modular monolith](modular-monolith.md) for one team, or a BFF plus services when joining an existing landscape. Record the change as an ADR and run `sync-instructions`.

## Anti-patterns

- Calling a private API with a key embedded in the bundle
- A "temporary" backend hidden inside build scripts
- Dynamic content fetched without loading, error, and empty states
