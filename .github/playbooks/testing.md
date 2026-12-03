# Playbook: Testing

Read when planning a spec's tests, setting up a component's skeleton, or when a gate, coverage, contract, or performance check fails. The always-on rule is in `core.instructions.md` (Tests); each stack's `testing`/`definition-of-done` files say *how* in that stack.

## Layers and where they run

| Layer | Purpose | Lives in | Runs |
|---|---|---|---|
| Unit | Business rules, mapping, validation, pure UI states | Each component | Gate (every push/PR) |
| Integration | HTTP + real infrastructure in containers (DB, broker) | Each backend component | Gate |
| Component e2e (mocked) | UI flows in a real browser, API mocked | `web-react` `e2e/` | Gate |
| Contract | APIs and events stay compatible with consumers | Provider + `packages/contracts/` | Gate (PR) |
| Environment e2e | UI + API against a deployed environment | `automation` | After every deploy, schedules |
| Performance | Latency and error rate under load | `automation/perf/` (k6) | n1 after promotion (lean mode: n2a, on demand); never prod |
| Security | SAST, deps, secrets, DAST, headers | CI + `automation` `@security` | See `security.md` |
| AI evals | Quality of LLM answers and retrieval | AI component `evals/` | See `ai.md` |

Prefer the lowest layer that can prove the behavior; push only real cross-component behavior up.

## Coverage

- Each component's gate enforces a **global floor of 80% lines** (and branches where the tool supports it) through its coverage tool's threshold config
- On PRs, **changed lines need ≥ 90% coverage**: the component CI runs `diff-cover <report> --compare-branch=origin/main --fail-under=90` on its Cobertura/JaCoCo/LCOV report
- Coverage never decreases on a touched file; exclusions (generated code, `Program`/`main` bootstrapping) are listed in the tool config, never sprinkled in code
- Coverage is a floor, not the goal: every rule, branch, and error path still needs an asserting test

## Contracts

- **Contract-first:** a provider's OpenAPI document (and event schemas) is committed (`packages/contracts/` or the provider repo) and generated or checked in its gate, so code and contract can't drift
- **Breaking-change check:** on PRs, `oasdiff breaking <base-spec> <new-spec> --fail-on ERR` fails unless the path's major version changed (see `api-conventions.md`)
- **Consumers** validate stubbed responses against the provider's schema in their client tests (no hand-written fake shapes)
- **Provider conformance:** run Schemathesis (`schemathesis run <spec> --url <local|n2a>`, read-only checks in n2a) to fuzz the implementation against its own contract
- Add consumer-driven contracts (Pact) only when provider and consumer are owned by different teams and release independently

## Performance

- `automation/perf/<flow>.js` k6 scripts with explicit `thresholds` (default: `http_req_failed` < 1%, `http_req_duration` p95 < 500 ms for APIs, adjust per endpoint in `delivery.md`)
- Run in `promote.yml` after `verify-n1` (`@perf` stage) with modest load (realistic peak × 1.5); never against prod; never against n2a during other runs
- A spec that adds or changes a hot endpoint adds or updates its k6 script; regressions block promotion to prod
- Frontend: Lighthouse/Core Web Vitals budget checked in the web component (LCP < 2.5 s, INP < 200 ms, CLS < 0.1) when the page changes

## Test data

- Synthetic only: builders/factories in code, unique ids per test (`auto-` prefix in environments), no shared mutable fixtures
- Local and n2a: seed scripts in the component (`seed`/`reset`), idempotent, never run against prod
- n1 (standard mode): production-like **anonymized** data; the anonymization job is code-reviewed and documented in `delivery.md`
- Never commit real personal data, production dumps, or secrets in fixtures; generated fake data uses a fixed seed for reproducibility
- Time and randomness are injected (fake clock, seeded RNG) so tests are deterministic

## Flaky tests

A flaky test is a bug. Quarantine it only with a linked issue (`test.fixme`/`@Disabled`/`Skip` + issue URL), fix within the current phase, and never "fix" by adding sleeps or retries outside e2e. CI retries are allowed only for environment e2e (`retries: 2`).

## Optional (decide per project in `decisions.md`)

Mutation testing on critical domain modules (Stryker, PIT, Stryker.NET, mutmut) nightly; visual regression (Playwright screenshots) for design-heavy UIs.
