# Playbook: Observability

Read when building a component's skeleton, adding an endpoint, job, or integration, defining SLOs/alerts, or investigating an incident. Backend choice (Azure Monitor, CloudWatch/X-Ray, Grafana Cloud, Datadog, ...) is decided per project and recorded in `delivery.md`; instrumentation is always **OpenTelemetry** so the backend can change.

## Signals

| Signal | Standard |
|---|---|
| **Logs** | Structured JSON to stdout; fields `timestamp` (UTC ISO 8601), `level`, `service`, `version`, `env`, `traceId`, `spanId`, `message`, plus labeled values. No personal data, tokens, or bodies (`core.instructions.md`) |
| **Traces** | W3C `traceparent` propagated edge → web → BFF → services → DB/broker/LLM. Spans for every inbound request, outbound call, query, message, and LLM/tool call. `X-Correlation-Id` is kept and also set as a span attribute |
| **Metrics** | RED per endpoint (request rate, error rate, duration histogram), resource saturation, queue depth/lag, and business KPIs named in `mission.md`. AI components add tokens, cost, and eval scores (`ai.md`) |
| **Frontend (RUM)** | Core Web Vitals and unhandled JS errors, with consent when required; no personal data in URLs or payloads |

Resource attributes on every signal: `service.name` = component, `service.version` = commit SHA, `deployment.environment` = `local|n2a|n1|prod`.

## Instrumentation per stack

- **Java (Spring Boot):** Micrometer Observation + OpenTelemetry bridge, OTLP exporter; `WebClient` built from the injected builder so spans propagate
- **.NET:** `OpenTelemetry.Extensions.Hosting` with ASP.NET Core, HttpClient, and MongoDB instrumentation; OTLP exporter; `ILogger` exported via OTel
- **Web (React):** `web-vitals` + an error reporter called from error boundaries; sent to `/api/telemetry` or the RUM SDK of the chosen backend
- **Python (FastAPI/LangGraph):** `opentelemetry-instrumentation-fastapi`/`-httpx`, plus LLM tracing (`ai.md`)
- Export to an OpenTelemetry Collector (or the platform's agent) via OTLP; endpoints and keys come from environment configuration, never code

## Sampling and retention

| Env | Traces | Logs | Retention |
|---|---|---|---|
| local | 100%, console exporter | debug | n/a |
| n2a | 100% | info | 7 days |
| n1 | 50% | info | 14 days |
| prod | 10% head sampling + 100% of errors and slow requests (tail sampling in the collector) | info | 30 days (longer only if compliance requires) |

## SLOs and alerts (prod; n1 alerts go to the team channel only)

- Default SLOs per user-facing API (adjust in `delivery.md`): **availability 99.9%** (non-5xx / total over 30 days), **latency p95 < 500 ms**
- Alert on **error-budget burn rate** (multi-window: 14.4× over 1 h and 6× over 6 h → page; 1× over 3 days → ticket), not on single spikes
- Also alert on: hourly prod `@readonly` automation failing, `/api/health` down from outside, auth-failure or 403 spikes (security signal), dependency circuit open > 5 min, queue lag above threshold, AI cost/day above budget
- Every alert links a **runbook** (`docs/runbooks/<alert>.md`: meaning, dashboards, first checks, rollback via `promote.yml`) and has an owner listed in `delivery.md`

## Dashboards

One per service (RED + saturation + dependencies + version), one system overview (SLOs, error budget, deploy markers), one for AI components when present. Dashboards and alert rules are code in `infra/` (`hosting.md`).

## Spec requirements

A spec that adds an endpoint, job, queue, or integration states its spans, metrics, log events, and any new alert in `technical-spec.md` → **Delivery**. Skeleton specs wire OpenTelemetry, the resource attributes, and the `/api/health` version.
