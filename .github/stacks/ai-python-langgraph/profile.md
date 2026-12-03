# Stack Profile: `ai-python-langgraph`

| Field | Value |
|---|---|
| Id | `ai-python-langgraph` |
| Version | 1.0.0 |
| Kind | ai-service |
| Summary | Python AI service: FastAPI + LangChain (`create_agent`, model and tool integrations) + LangGraph (stateful workflows, checkpoints, human-in-the-loop), RAG on pgvector, evals as a gate, OpenTelemetry + LLM tracing |
| Fits | Any architecture that needs LLM features (`.github/playbooks/ai.md`): a service behind the BFF/API, or the backend of an AI-first product |
| Detect (existing code) | `pyproject.toml` with `langgraph` or `langchain` |

## Placeholders

| Placeholder | Meaning | Example |
|---|---|---|
| `<component>` | Component name | `ai-assistant` |
| `<component-path>` | Folder | `services/ai-assistant` |
| `<package>` | Python package name (snake_case) | `ai_assistant` |
| `<port>` | Local port | `8090` |
| `<tracing>` | LLM tracing backend | `langfuse (self-hosted)` |

## Files

| Source (`instructions/`) | `applyTo` | Purpose |
|---|---|---|
| `overview.instructions.md` | `<component-path>/**` | Stack, commands, layout, patterns, spec requirements |
| `critical-rules.instructions.md` | `<component-path>/**` | Async, security for LLMs and tools, cost limits, data, logging |
| `testing.instructions.md` | `<component-path>/tests/**` | Unit (fake model), API, retrieval, and eval tests |
| `definition-of-done.instructions.md` | `<component-path>/**` | Gate, eval thresholds, checklist |

## Validation gate

```bash
uv sync --locked && uv run ruff check . && uv run ruff format --check . && uv run pyright && uv run pytest --cov=<package> --cov-report=xml --cov-fail-under=80
```

Evals (`uv run python -m evals.run --suite smoke`) run in CI when AI behavior changes; see the overview.

## Skeleton (first spec for this component)

1. `uv init --package <component-path>` with a `.python-version` on the current stable Python; add `fastapi`, `uvicorn`, `pydantic-settings`, `langchain`, `langgraph`, the provider integration(s) chosen in DEC, `langgraph-checkpoint-postgres`, `psycopg[binary,pool]`, `pgvector`, `httpx`, `opentelemetry-distro`, `opentelemetry-instrumentation-fastapi`, `opentelemetry-instrumentation-httpx`, the `<tracing>` SDK; dev: `ruff`, `pyright`, `pytest`, `pytest-asyncio`, `pytest-cov`, `testcontainers[postgres]`
2. Create the layout from the overview; `settings.py` (pydantic-settings) with model ids, limits, and URLs from the environment; `llm/gateway.py` as the only place that builds models
3. Add `/api/health` (`{ status, version }`), one `/api/v1/...` endpoint with streaming (SSE), the envelope (`api-conventions.md`), JWT validation, and per-user rate limits
4. Add a minimal RAG graph (retrieve → generate with citations) on pgvector with tenant/ACL filters, the ingestion job, and the fake-model unit tests
5. Add `evals/` with a smoke dataset (≥ 10 cases including injection and cross-tenant probes), `thresholds.yaml`, and the runner
6. Copy `ci.yml` to `.github/workflows/<component>-ci.yml`; add a `@smoke @readonly` question to `automation` (`api/`)
7. Run the gate and the smoke evals; record results and token/cost per request in the overview

## Common issues

| Symptom | Cause | Fix |
|---|---|---|
| Evals flaky between runs | Non-zero temperature or unpinned judge | `temperature=0` for evaluated paths, pinned model versions, compare against thresholds with tolerance |
| `pgvector` type not found in tests | Extension not created in the test container | `CREATE EXTENSION IF NOT EXISTS vector` in the migration, run it in the fixture |
