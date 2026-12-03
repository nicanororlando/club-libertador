---
applyTo: "<component-path>/**"
---

# Instructions - Definition of Done (<component>, `java-remote`)

Git, branch, commit, and push rules are in the core `workflow.instructions.md`. This file only adds what "done" means for this stack.

## 🔧 Validation Gate

Run from `<component-path>`. Every command must pass before a commit:

```bash
./gradlew build                                  # compile + tests
./gradlew checkstyleMain pmdMain spotbugsMain    # nothing new in the touched code
```

On failure, list the failing tasks and files with the error summary, and fix what your change caused.

## ✅ Definition of Done

- [ ] The validation gate passes; static analysis is clean for touched code
- [ ] Coverage: 80% floor in the gate, 90% on changed lines in PRs (`.github/playbooks/testing.md`)
- [ ] New endpoints, jobs, or integrations emit the spans, metrics, and logs listed in the spec (`.github/playbooks/observability.md`)
- [ ] New or changed routes have router/handler, service, and client tests for success and **each** error path, plus `401`/`403` security tests (`testing` instructions)
- [ ] The reactive contract holds: no blocking calls, no `.subscribe()` in request code (`critical-rules` instructions)
- [ ] Every handler resolves identity and checks authorization on the specific resource
- [ ] Every downstream call has a timeout, a circuit breaker, and mapped errors
- [ ] Responses use the shared envelope with correct status codes (`.github/playbooks/architecture/api-conventions.md`)
- [ ] New timestamps are `Instant`/`OffsetDateTime` in UTC
- [ ] Logs are structured and contain no tokens or personal data; `5xx` bodies are generic
- [ ] Security configuration is updated when a new route needs a specific rule
- [ ] Swagger UI renders the new or changed route
- [ ] No secrets, commented-out code, unused imports, or unrelated formatting changes in the diff

## 🔍 Pull Request Call-outs

When a PR is requested, call out: security configuration, new or changed routes and their access rules, new downstream dependencies or URLs, configuration or secret changes, dependency upgrades, and any breaking change to the API contract.
