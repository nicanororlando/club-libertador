# Playbook: Layered Monolith

One deployable application with one database, organized in technical layers. This is the fastest way to ship a small domain with one team.

## Shape

```
Client → [ Presentation / API → Application services → Domain → Data access ] → Database
```

## Layout

`apps/api/` for the monolith, plus `apps/web/` when the frontend is a separate SPA, and `automation/`.

## Rules

- Dependencies point inward: presentation → application → domain; data access implements interfaces the application defines
- Business rules live in application or domain code, never in controllers, handlers, or SQL views
- One database owned by the monolith; schema changes go through versioned migrations
- Keep features cohesive: even in a layered layout, group files of one feature together where the stack allows (vertical slices inside layers)
- Every endpoint follows [api-conventions.md](api-conventions.md)

## Testing focus

Unit tests for business rules, integration tests over HTTP against a real (containerized) database, and e2e tests for critical user flows when there is a UI.

## Evolution

When a second or third bounded context appears, or features start reaching into each other's tables, move to a [modular monolith](modular-monolith.md): group code by module and add boundary rules. Record it as an ADR.

## Anti-patterns

- "Big ball of mud": any code calling any other code or table
- Business logic duplicated between UI and API
- A shared `utils` module that slowly becomes the domain
