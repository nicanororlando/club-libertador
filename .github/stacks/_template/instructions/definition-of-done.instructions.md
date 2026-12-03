---
applyTo: "<component-path>/**"
---

# Instructions - Definition of Done (<component>, `<profile-id>`)

Git, branch, and commit rules are in the core `workflow.instructions.md`. This file only adds what "done" means for this stack.

## 🔧 Validation Gate

Run from `<component-path>`. Every command must pass before a commit:

```bash
[lint]
[typecheck / compile]
[format check]
[test]
[build]
```

## ✅ Definition of Done

- [ ] Validation gate passes
- [ ] Coverage: 80% floor in the gate, 90% on changed lines in PRs (`.github/playbooks/testing.md`)
- [ ] New endpoints, jobs, or integrations emit the spans, metrics, and logs listed in the spec (`.github/playbooks/observability.md`)
- [ ] [Required tests per change type, from the testing instructions]
- [ ] [Stack-specific checks: authorization, indexes, OpenAPI rendered, accessibility, ...]
- [ ] No secrets, commented-out code, unused imports, or unrelated formatting changes in the diff

## 🔍 Pull Request Call-outs

When a PR is requested, call out: [security configuration, schema/index changes, new dependencies, contract changes, configuration or secret changes].
