---
applyTo: "<component-path>/[tests-folder]/**"
---

# Instructions - Testing (<component>, `<profile-id>`)

## 🎯 What Every Change Needs

| Change | Required tests |
|---|---|
| [New or changed endpoint / UI / handler] | [...] |
| [Business logic] | [...] |
| [Data access] | [Against real infrastructure in a container, never a mocked driver] |
| [Outbound client] | [Against a mock server: success, 4xx, 5xx, timeout, malformed body] |
| [Authorization rule] | [Forbidden case returns 403/404 and touches nothing downstream] |

Never call a real external service or a shared database from a test. Never reduce coverage on changed code.

## 🧪 Patterns

[One short example per test kind]

## ✍️ Conventions

- [Location and naming]
- [Test data builders]
- No sleeps, no wall-clock time, no ordering dependencies

## 🔍 Code Review Checklist

- ✅ [...]
