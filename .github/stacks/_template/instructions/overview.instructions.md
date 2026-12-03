---
applyTo: "<component-path>/**"
---

# <component> — Stack Overview (`<profile-id>`)

Trust these instructions. Search the code only when something here is missing, fails, or no longer matches the code.

## What This Component Is

[One paragraph: role in the system (see `.agent-os/product/architecture.md`), who calls it, what it owns, and what it must NOT do (for example "owns no database")]

## Tech Stack

| Area | Choice |
|---|---|
| Language / runtime | [...] |
| Framework | [...] |
| Data | [...] |
| Auth | [...] |
| Validation | [...] |
| Logging | [...] |
| Tests | [...] |
| Quality | [Linter, formatter, analyzers] |
| Build / packages | [...] |

Always check [the manifest file(s)] for exact versions before using a library API.

## Commands

Run from `<component-path>`.

```bash
[install]
[run locally]
[lint]
[typecheck / compile]
[format check]   [format fix]
[test]           [test with coverage]
[build]
```

## Project Layout

```
[Folder tree with one line per folder explaining what goes there]
```

## Request / Data Flow

```
[Entry point → layer → layer → data store / downstream]
```

[Status mapping, following `.github/playbooks/architecture/api-conventions.md`]

## Core Patterns

[One short, compilable example per key building block: entry point, service, data access or client]

## What NOT to Use

| Don't use | Use instead |
|---|---|
| [...] | [...] |

## Spec & Task Requirements

Read by `create-spec` and `execute-task` when a spec touches this component:

- [Tests each kind of change must include]
- [Sub-specs required (API spec, schema) and the conventions they follow]
- [Stack-specific checks, for example "new queries need an index"]
- Cross-environment: new or changed flows and endpoints get `automation` specs with the right tags (`@smoke`, `@regression`, `@readonly`)

## Agent Behavior

Push back when a request would break a rule here (list the typical triggers) and propose the compliant alternative. Prefer the existing pattern in the same feature over a new approach.
