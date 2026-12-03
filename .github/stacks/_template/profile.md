# Stack Profile: `<profile-id>`

> Copy this folder to `stacks/<profile-id>/`, replace every `[...]` guidance block, and delete what doesn't apply. See `../README.md` for activation.

| Field | Value |
|---|---|
| Id | `<profile-id>` |
| Version | 1.0.0 (bump on every change: major = breaking for activated projects) |
| Kind | [frontend \| bff \| service \| worker \| function \| library] |
| Summary | [One sentence: language, framework, data store, purpose] |
| Fits | [Architecture styles and roles this profile suits] |
| Detect (existing code) | [Files or dependencies that identify this stack, for example `pyproject.toml` with `fastapi`] |

## Placeholders

| Placeholder | Meaning | Example |
|---|---|---|
| `<component>` | Component name (kebab-case) | `orders-svc` |
| `<component-path>` | Folder of the component (never the repo root) | `services/orders-svc` |
| [`<other>`] | [...] | [...] |

## Files

| Source (`instructions/`) | `applyTo` | Purpose |
|---|---|---|
| `overview.instructions.md` | `<component-path>/**` | Stack, commands, layout, flow, patterns, "don't use", spec & task requirements |
| `critical-rules.instructions.md` | `<component-path>/**` | Non-negotiable rules |
| `testing.instructions.md` | `<component-path>/[tests]/**` | What every change must test, and how |
| `definition-of-done.instructions.md` | `<component-path>/**` | Validation gate and checklist |
| [`api-standards.instructions.md`] | [`<component-path>/**/*.[ext]`] | [How this stack implements `.github/playbooks/architecture/api-conventions.md`] |

## Validation gate

Commands, run from `<component-path>`, that must pass before every commit. They are copied into the **Commands** section of `.github/copilot-instructions.md` on activation.

```bash
[install] [lint] [typecheck/compile] [format check] [test] [build]
```

## Skeleton (first spec for this component)

Steps the component's first spec implements (initialization is documentation only):

1. [Scaffold command with pinned versions, for example `npm create vite@latest`, `dotnet new web`, a Spring Initializr URL]
2. [Linters, formatter, test runner with coverage (80% floor, report diff-cover can read), and the scripts or tasks behind the validation gate]
3. [OpenTelemetry instrumentation and resource attributes (`.github/playbooks/observability.md`); `/api/health` returning `{ status, version }` for backends]
4. [Folder layout from the overview]
5. [A health check or smoke test, plus one passing test of each kind]
6. Copy `ci.yml` to `.github/workflows/<component>-ci.yml`, fill its placeholders, and add the shared paths it depends on (`packages/...`, root config) to its `PATHS` pattern
7. Run the validation gate, then update the overview's commands and measured durations

## Common issues

| Symptom | Cause | Fix |
|---|---|---|
| [...] | [...] | [...] |
