# Playbook: Serverless

Small functions triggered by HTTP requests, queues, schedules, or storage events, running on a managed platform (Azure Functions, AWS Lambda, Google Cloud Functions, Vercel/Netlify functions) and backed by managed services.

## When it fits

Spiky or rare traffic, glue and integration work, scheduled jobs, form handlers for a static site, and teams that want minimal infrastructure to operate.

## Layout

`services/<function-app>/` per group of functions that share a deployment and configuration; `infra/` for the platform resources (infrastructure as code). One function per trigger, with handlers kept thin.

## Rules

- ✅ Handlers are thin adapters: parse and validate the trigger, call plain application code, map the result. Business logic is testable without the platform runtime
- ✅ Stateless: no in-memory state between invocations; use managed storage or caches
- ✅ Idempotent: triggers can fire more than once (see [event-driven.md](event-driven.md))
- ✅ Bounded: set timeouts, memory, and concurrency limits per function; long work goes to queues or durable workflows
- ✅ Least privilege: one identity per function app with only the permissions it needs; secrets come from the platform's secret store
- ✅ Cold starts are measured and acceptable for the use case; keep dependencies small
- ✅ HTTP functions follow [api-conventions.md](api-conventions.md)
- ❌ No function calling another function synchronously over HTTP in a chain; use queues or orchestration

## Testing focus

Unit tests for application code, handler tests with fake triggers, and integration tests against local emulators or containers (Azurite, LocalStack) for storage and queues.

## Anti-patterns

- A single "mega-function" routing everything
- Business logic inside platform-specific handler signatures
- Unbounded fan-out that exhausts downstream rate limits
