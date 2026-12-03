---
applyTo: "<component-path>/**"
---

# Instructions - Definition of Done (<component>, `net-services`)

Git, branch, commit, and push rules are in the core `workflow.instructions.md`. This file only adds what "done" means for this stack.

## 🔧 Validation Gate

Run from `<component-path>`. Every command must pass before a commit:

```bash
dotnet build -warnaserror
dotnet test                          # integration tests need Docker (Testcontainers)
dotnet format --verify-no-changes
```

On failure, list the failing projects, tests, or files with the error summary, and fix what your change caused.

## ✅ Definition of Done

- [ ] Build (warnings as errors), tests, and format check pass
- [ ] Coverage: 80% floor in the gate, 90% on changed lines in PRs (`.github/playbooks/testing.md`)
- [ ] New endpoints, jobs, or integrations emit the spans, metrics, and logs listed in the spec (`.github/playbooks/observability.md`)
- [ ] New or changed endpoints have integration tests for success and **each** error status, including `401`/`403` and the not-owned `404` (`testing` instructions)
- [ ] Services and validators have unit tests for every rule
- [ ] Async all the way; `CancellationToken` passed through (`critical-rules` instructions)
- [ ] Every endpoint group has a policy; user-scoped queries filter by owner or tenant
- [ ] Every new filter and sort has an index; reads are bounded; racing updates use a version check
- [ ] Responses use the shared envelope with correct status codes and complete OpenAPI metadata (`.github/playbooks/architecture/api-conventions.md`)
- [ ] Timestamps come from `TimeProvider` and are stored as UTC BSON dates
- [ ] Logs use message templates and contain no tokens or personal data; `500` bodies are generic
- [ ] Schema changes are backward compatible, or come with a migration
- [ ] No secrets, commented-out code, unused usings, or unrelated formatting changes in the diff

## 🔍 Pull Request Call-outs

When a PR is requested, call out: authorization policies and new endpoints, schema or index changes (and whether a migration or index build must run before deploy), configuration or secret changes, new dependencies on other services, package upgrades, and any breaking change to the API contract.
