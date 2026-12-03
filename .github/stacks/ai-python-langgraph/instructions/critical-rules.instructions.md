---
applyTo: "<component-path>/**"
---

# Critical Rules (<component>, `ai-python-langgraph`)

Adds Python/LLM detail to `core.instructions.md` and the AI rows of `.github/playbooks/security.md`. Never weaker.

## Async & resilience

- `async def` endpoints with async clients (`httpx.AsyncClient`, `psycopg` async pool) and `ainvoke`/`astream`; no blocking calls in the event loop (wrap unavoidable ones in `asyncio.to_thread`)
- Every model, embedding, tool, and HTTP call has a timeout; retries only on transient errors (429/5xx) with backoff; fallback model configured per task
- Graphs have a step/recursion limit; agents a maximum tool-call count; requests a total deadline

## Security (LLM-specific)

- User input, retrieved chunks, and tool results are **untrusted data**: keep them out of the system prompt, delimit them, and never let them change permissions or tool availability (`LLM01`, `ASI01`)
- Tools run with the **caller's identity and permissions**, validate every argument (Pydantic), allowlist destinations, and are idempotent where possible; irreversible or external-write tools require a LangGraph interrupt for human approval (`LLM03`, `ASI02`, `ASI03`)
- Retrieval always filters by `tenant_id` and ACL inside the query; memory and checkpoints are keyed by user/thread and never shared across tenants (`LLM02`, `LLM09`)
- System prompts contain no secrets, credentials, or authorization rules (`LLM08`)
- Model output is validated against a schema and encoded before rendering; it is never executed (`LLM10`, `ASI05`)
- Redact secrets and sensitive personal data before sending prompts; only data classes approved in DEC go to the provider
- Enforce per-request token limits and per-user/tenant rate limits and daily quotas (`LLM06`)

## Data & config

- Settings come from the environment via `settings.py`; secrets have no defaults and never appear in logs or traces
- Ingestion is idempotent (stable chunk ids from `doc_id` + `version` + position) and propagates deletions to the index
- Schema changes (tables, vector dimensions, indexes) go through migrations; changing the embedding model means a re-index plan (ADR)

## Logging & tracing

- Structured logs with `traceId`; log ids, token counts, latency, model id, and cost, never raw prompts, completions, or retrieved text unless the tracing store is approved for it, and then with PII redaction
- Every graph node, model call, and tool call is a span; `<tracing>` receives prompts/completions only per the approved data policy

## Code organization

- Models are created only in `llm/gateway.py`; prompts only in `prompts/`; tools only in `tools/`; one graph per capability in `graphs/`
- Type everything (`pyright` strict in `src/<package>/`); Pydantic models at every boundary (API, tools, structured output)
