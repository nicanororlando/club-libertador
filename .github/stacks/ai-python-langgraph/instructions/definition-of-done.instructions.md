---
applyTo: "<component-path>/**"
---

# Definition of Done (<component>, `ai-python-langgraph`)

**Gate** (from `<component-path>`): `uv sync --locked`, `ruff check`, `ruff format --check`, `pyright`, `pytest --cov-fail-under=80`; on PRs, changed-lines coverage ≥ 90% and the `smoke` eval suite when `prompts/`, `graphs/`, `retrieval/`, `tools/`, or model settings changed.

- [ ] Fake-model unit tests cover every new branch, tool, and guard; retrieval tests prove tenant isolation
- [ ] Eval thresholds met; new adversarial cases added for new tools or data sources
- [ ] Token, step, time, and cost limits configured; rate limits and quotas in place
- [ ] Tools use the caller's identity; irreversible tools require approval
- [ ] No model ids, keys, or prompts hard-coded outside `settings.py`/`prompts/`
- [ ] Spans, token and cost metrics emitted; no raw prompts in logs
- [ ] Data sent to the provider matches the approved data classes

**PR call-outs:** prompt or model changes (with eval deltas), new tools and their permissions, new data sources, cost impact.
