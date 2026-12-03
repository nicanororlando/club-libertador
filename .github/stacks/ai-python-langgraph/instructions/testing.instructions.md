---
applyTo: "<component-path>/tests/**"
---

# Testing (<component>, `ai-python-langgraph`)

## What every change needs

| Change | Required tests |
|---|---|
| Graph / node logic | Unit tests with a fake chat model: each branch, step limit, interrupt before approval-required tools, error paths |
| Tool | Unit tests: argument validation, authorization with another user's identity (denied), destination allowlist, idempotency |
| Retrieval | Testcontainers Postgres + pgvector: tenant/ACL filtering (cross-tenant returns nothing), ranking sanity, deletion propagation |
| Endpoint | `httpx.AsyncClient` against the app: success, `400`, `401`, `403`, `429` (rate limit), `503` (provider down), envelope shape, SSE stream format |
| Guards | Redaction, injection heuristics, output-schema rejection |
| Prompt / model / retrieval change | Eval suite results meet `evals/thresholds.yaml` |

## Fake models (deterministic, no network)

```python
from langchain_core.language_models.fake_chat_models import GenericFakeChatModel
from langchain_core.messages import AIMessage

def test_answer_cites_sources(monkeypatch):
    fake = GenericFakeChatModel(messages=iter([AIMessage(content='{"text": "...", "citations": ["doc-1"]}')]))
    monkeypatch.setattr(gateway, "chat_model", lambda task: fake)
    ...
```

Check the installed `langchain_core` for the fake model classes and structured-output support of the version in `uv.lock`.

## Evals

- `evals/datasets/{capability}.jsonl`: `{ "id", "input", "expected", "expected_sources", "tags": ["golden"|"adversarial"|"cross-tenant"] }`
- Metrics per suite: recall@k, faithfulness, answer correctness/relevance, refusal correctness, format validity, p95 latency, tokens and cost per case
- `thresholds.yaml` sets minimums per metric and suite; the runner exits non-zero below them and writes a summary for the PR
- Suites: `smoke` (≈10-30 cases, CI on AI changes), `full` (nightly on n1). Pinned judge model, `temperature=0` for evaluated paths
- Every production incident or bad answer becomes a new eval case

## Conventions

- `tests/unit` never touches the network (a fixture fails any real HTTP call); `tests/retrieval` and `tests/api` use containers
- Factories for users, tenants, and documents; no shared mutable state; tests are independent and order-free
