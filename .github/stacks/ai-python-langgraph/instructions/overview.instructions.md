---
applyTo: "<component-path>/**"
---

# <component> — Stack Overview (`ai-python-langgraph`)

AI service for the patterns chosen in `.github/playbooks/ai.md`. It exposes `/api/...` like any backend (`api-conventions.md`) and owns its prompts, graphs, retrieval, and evals. Model ids and limits come from configuration (`.agent-os/product/delivery.md`).

## Tech Stack

| Area | Choice |
|---|---|
| Runtime / packages | Python (`.python-version`), `uv` with `uv.lock` |
| API | FastAPI + Uvicorn, Pydantic v2 models, SSE for streaming |
| LLM | LangChain models/tools (`provider:model` ids), `create_agent` for tool-calling agents |
| Orchestration | LangGraph `StateGraph`, Postgres checkpointer, interrupts for human approval |
| Retrieval | PostgreSQL + `pgvector` by default, or the vector store recorded in DEC (`ai.md`) |
| Quality | `ruff` (lint + format), `pyright` (strict for `src/<package>/`) |
| Tests | `pytest`, `pytest-asyncio`, fake chat models, Testcontainers Postgres, evals in `evals/` |
| Observability | OpenTelemetry (FastAPI, httpx) + `<tracing>` for prompts, tool calls, tokens, cost |

Check `pyproject.toml`/`uv.lock` for versions; LangChain/LangGraph APIs change between majors, so read the installed version's docs before using an API.

## Commands

Run from `<component-path>`.

```bash
uv sync                                        # install (uv sync --locked in CI)
uv run uvicorn <package>.main:app --reload --port <port>
uv run ruff check . && uv run ruff format --check . && uv run pyright
uv run pytest --cov=<package> --cov-fail-under=80
uv run python -m evals.run --suite smoke       # real model; needs provider keys in .env.local
uv run python -m <package>.ingest --source {source}   # ingestion job (idempotent)
```

## Layout

```
src/<package>/
  main.py            FastAPI app, routers, health, middleware (auth, rate limit, correlation id)
  settings.py        Typed settings from the environment (models, limits, URLs); no defaults for secrets
  api/               Routers + request/response models (envelope from api-conventions.md)
  llm/gateway.py     The ONLY place that creates chat/embedding models: timeouts, retries, fallbacks, token accounting
  prompts/           Versioned prompt files ({name}.v{N}.md) + typed loaders
  graphs/            LangGraph graphs (one module per capability), state schemas, nodes
  tools/             Tool functions: typed args, validation, authorization with the caller's identity
  retrieval/         Ingestion (load, chunk, embed, upsert) and retrievers (tenant/ACL filtered)
  guards/            Input/output checks (PII redaction, injection heuristics, output schema validation)
evals/               datasets/*.jsonl, thresholds.yaml, run.py (suites: smoke, full)
tests/               unit/ (fake model), api/, retrieval/ (Testcontainers)
```

## Core Patterns

```python
# llm/gateway.py — model construction lives here only
from langchain.chat_models import init_chat_model

def chat_model(task: str):
    cfg = settings.models[task]            # e.g. {"id": "provider:model", "max_tokens": 800, "timeout": 30}
    return init_chat_model(cfg.id, max_tokens=cfg.max_tokens, timeout=cfg.timeout, max_retries=2, temperature=cfg.temperature)
```

```python
# graphs/answer.py — RAG as an explicit graph
from langgraph.graph import StateGraph, START, END

class AnswerState(TypedDict):
    question: str
    user: UserContext          # tenant + permissions from the validated token
    docs: list[Chunk]
    answer: Answer             # Pydantic: text + citations

def retrieve(state: AnswerState) -> dict:
    return {"docs": retriever.search(state["question"], tenant=state["user"].tenant, acl=state["user"].groups, k=6)}

def generate(state: AnswerState) -> dict:
    model = chat_model("answer").with_structured_output(Answer)
    return {"answer": model.invoke(prompts.answer_v1(question=state["question"], docs=state["docs"]))}

graph = StateGraph(AnswerState)
graph.add_node(retrieve)
graph.add_node(generate)
graph.add_edge(START, "retrieve")
graph.add_edge("retrieve", "generate")
graph.add_edge("generate", END)
answer_graph = graph.compile(checkpointer=checkpointer)
```

Tool-calling agents: `create_agent(model=chat_model("agent"), tools=[lookup_order, search_manuals], system_prompt=prompts.agent_v1())` with a recursion/step limit, tools from `tools/`, and an interrupt before any tool marked `requires_approval`.

## What NOT to Use

| Don't use | Use instead |
|---|---|
| Model ids, keys, or `temperature` literals in graphs/routers | `llm/gateway.py` + `settings.py` |
| Prompt strings inline in code | Versioned files in `prompts/` |
| Parsing free text the code depends on | `with_structured_output(PydanticModel)` |
| Filtering retrieved docs by tenant after generation | Tenant/ACL filters inside the vector query |
| `eval`, `exec`, shell, or SQL built from model output | Typed tools with validated arguments |
| Sync I/O in request handlers | `async` endpoints, async clients, `ainvoke`/`astream` |
| Calling a real model in unit tests | Fake chat models; real models only in `evals/` |

## Spec & Task Requirements

- Every AI spec states: the pattern (from `ai.md`), model per task, token/step/cost limits, data sent to the provider, tools and their permissions, and the eval cases added (including adversarial ones) with thresholds
- Security section maps risks to `LLMxx`/`ASIxx` controls (`security.md`)
- New prompts or graph changes ship with eval results in the PR (smoke suite at least) and unit tests with fake models
- New endpoints get `automation` API specs; a `@smoke @readonly` question with a bounded answer runs in every environment
- **Expected deliverables** name the eval metrics and thresholds that must pass on n1
