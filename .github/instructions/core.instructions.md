---
applyTo: "**"
---

# Core Rules

Apply to every component. A component's own `<component>.*.instructions.md` adds stack detail and may be stricter, never weaker.

## Changing code

- Make the smallest change that completes the task. Don't refactor, rename, reformat, or restructure unrelated code unless asked ("refactor", "clean up", "improve", ...); mention problems you notice instead
- A bug fix touches only the bug and its immediate cause. Existing code that looks wrong may carry context you can't see: finish the task with the existing pattern and point it out; when in doubt, do less
- Follow the existing pattern of the same feature or module. New code may use a better pattern only if existing code stays untouched
- Search the component for existing code, types, and helpers before writing new ones; extract real duplication into the nearest common module. Across modules or services share contracts, never business logic
- Check installed versions in the component's manifest before using an API; read the installed types or docs when unsure

## Design

- SOLID; small, focused functions (about 20 lines) and classes; at most 3 nesting levels; names that reveal intent; comments explain why, not what
- Keep business logic separate from I/O (HTTP, database, UI); inject dependencies so code is testable
- Avoid god classes, long parameter lists, switches on type, and changes that ripple across many files
- Extend behavior by composition (new functions, components, decorators) rather than adding flags or branches to working code

## Architecture

- `.agent-os/product/architecture.md` is the source of truth. Read it before adding a module or component or changing how parts communicate; style rules live in `.github/playbooks/architecture/<style>.md`
- Put code in the component and module that owns the capability. Never import another module's internals or touch another module's or service's data; use its public API or events
- HTTP APIs follow `.github/playbooks/architecture/api-conventions.md`. Published contracts (APIs, events, module interfaces) change additively or through a new version
- A new component, module, data store, broker, technology, environment, or communication path, or a style change, needs an approved ADR in `.agent-os/product/decisions.md`, an `architecture.md` update, and an instruction sync

## Reliability

- Await or return every async operation and handle its failure. Never block on async code, fire and forget, swallow errors, or use exceptions for control flow
- Every remote call has a timeout; retry only idempotent operations, with bounded backoff. Optional parts (widgets, optional data) fail locally without taking down the whole
- Timestamps are UTC and ISO 8601 on the wire; "now" comes from an injectable clock; convert to local time only for display
- Release resources deterministically (`try/finally`, `using`, cancellation)

## Security (checklist: `.github/playbooks/security.md`)

- Default deny: endpoints require authentication, with an explicit allowlist (health probes, public content). Authorize every resource access (owner or tenant), not just the route. Identity comes only from the validated token or session
- Validate and bound all input at trust boundaries. Parameterize queries, encode output, and never build queries, commands, file paths, URLs, or HTML from raw input
- No secrets in code, config, tests, client bundles, logs, or docs; use environment variables or a secret store. Least privilege for every identity and workflow
- Structured logs with a correlation id. Log opaque ids, never personal data, tokens, or bodies. Clients get generic errors (the envelope in `api-conventions.md`), never stack traces or internals
- New dependencies must be maintained and license-compatible, with no known high or critical vulnerabilities; commit lockfiles
- Collect and expose only the personal data a feature needs

## Tests

New or changed behavior gets tests first (TDD in specs): success, every error path, and edge cases, of the kinds the component requires. Coverage: 80% floor, 90% on changed lines; contracts, performance, and test data follow `.github/playbooks/testing.md`. Unit and integration tests never call real third-party services or shared databases; only the `automation` suite targets deployed environments (our own systems under test). No test sleeps or depends on wall-clock time.

## Push back

When a request breaks these rules, a component's rules, or `architecture.md`, explain why and propose the compliant alternative. Typical triggers: crossing a boundary, secrets in config, untested behavior, a missing authorization check, fabricated testimonials, logos, or metrics, and AI-attribution trailers. The developer decides once the tradeoff is clear.
