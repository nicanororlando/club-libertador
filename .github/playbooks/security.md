# Playbook: Security

Read when a spec touches authentication, authorization, personal data, input handling, files, external calls, payments, secrets, dependencies, CI, or infrastructure; when running `security-review`; and before setting up the security CI. Always-on essentials are in `core.instructions.md`.

**Baselines:** OWASP Top 10:2025 · OWASP API Security Top 10:2023 · OWASP ASVS 5.0 Level 2 (target) · OWASP Top 10 for LLM Applications 2026 and for Agentic Applications 2026 (AI components) · OWASP Cheat Sheet Series for implementation detail.

## Threat model (in the technical spec)

For a spec with security impact, add a **Security** section with the assets (data, money, accounts), entry points, trust boundaries, abuse cases ("as an attacker I ..."), and a mitigation for each, tagged with OWASP ids. Every abuse case gets a test.

## Checklist: OWASP Top 10:2025

| Id | Risk | Required controls |
|---|---|---|
| A01 | Broken Access Control | Deny by default. Every query is filtered by owner or tenant (BOLA/IDOR); not-owned resources return `404`. Function-level checks on admin and privileged actions. **Permissions per area or module** (`{area}:read|write|delete`) mapped from roles in one shared fixture used by every layer, with optional per-tenant overrides; sensitive areas (finance, people) are off by default for basic roles. Explicit request models (no mass assignment). No CORS needed with same-origin `/api`; otherwise an explicit allowlist. SSRF: allowlist outbound hosts and block private ranges and metadata IPs |
| A02 | Security Misconfiguration | Security headers (below). No default credentials, debug pages, or verbose errors outside local. Least-privilege IAM. Non-production environments access-restricted and `noindex`. Minimal `permissions:` in every workflow |
| A03 | Software Supply Chain Failures | Lockfiles committed; dependencies maintained; licenses on the allowlist (`ALLOWED_LICENSES`). Dependabot on; scanners fail on high or critical. Third-party actions pinned to a commit SHA. Deploy only pipeline-built artifacts, each with an SBOM and build provenance, verified before deploy. Container images and IaC scanned. No `curl \| sh` |
| A04 | Cryptographic Failures | TLS everywhere except local, plus HSTS. No custom cryptography; secure random only. Passwords are handled by a managed identity provider (OIDC); if stored, Argon2id or bcrypt. Data encrypted at rest by the platform; secrets in a secret store |
| A05 | Injection | Parameterized queries and typed filters; no string-built queries, `eval`, or shell commands (use argument arrays). Framework auto-escaping; no raw HTML from untrusted data. Paths normalized and allowlisted. Structured logs (no log injection) |
| A06 | Insecure Design | Threat model per sensitive spec. Rate limits and quotas on sensitive business flows (login, signup, password reset, checkout). Idempotency keys on retried writes. Abuse cases tested |
| A07 | Authentication Failures | OIDC/OAuth2 with a managed identity provider. Validate issuer, audience, expiry, signature, and an algorithm allowlist. Short-lived access tokens with rotating refresh tokens. MFA for admins. Cookies `Secure; HttpOnly; SameSite=Lax` (or `Strict`) with the `__Host-` prefix (required when environments share a parent domain), plus CSRF protection for cookie auth (`Origin` allowlist per environment). Generic login errors with throttling |
| A08 | Software or Data Integrity Failures | Verify webhook signatures. Never deserialize untrusted types. Self-host third-party scripts, or use SRI. Signed and versioned artifacts promoted unchanged |
| A09 | Security Logging and Alerting Failures | Log authentication events, access denials, validation failures, and admin actions with a correlation id, and no personal data or secrets. Alert on spikes. Set a retention period |
| A10 | Mishandling of Exceptional Conditions | Fail closed. A global error handler returns generic errors. Timeouts everywhere. No partial state (transactions or outbox). Resources are released on every path |

## API additions (API Security Top 10:2023)

- **API3/API5:** object-property and function-level authorization; response models expose only allowed fields
- **API4 Unrestricted Resource Consumption:** maximum page size, body-size limits, timeouts, rate limits per client **shared across replicas** (a store, not per-instance memory) plus a per-tenant quota so one tenant can't starve the others
- **API6 Sensitive Business Flows:** anti-automation on flows worth abusing (quotas, step-up checks)
- **API9 Improper Inventory Management:** an OpenAPI document per environment; no undocumented or stale versions left exposed
- **API10 Unsafe Consumption of APIs:** validate and bound downstream responses; set timeouts; treat partners as untrusted

- **Identity and tenant headers to downstream services** are set by the BFF or gateway from the validated session or token; any client-supplied copy is stripped. Downstream services still verify membership

## File uploads

- The browser uploads **directly to object storage** with a short-lived (≤ 10 min), write-only, single-object signed URL (user delegation or equivalent, no account keys); bodies never cross the API or edge
- A **confirm** step checks the real size and the magic bytes against an allowlist of types before the file is usable; mismatches are deleted
- Files stay `PENDING_SCAN` until a malware scan marks them clean (a managed scanner or an internal one, ADR)
- Downloads go through the API with ownership checks, `Content-Disposition: attachment`, the stored content type, and `X-Content-Type-Options: nosniff`; storage is private, with one prefix per tenant
- A cleanup job removes abandoned and rejected uploads; tests cover polyglot, oversized, wrong-type, expired-URL, and cross-tenant cases

## Privileged and support access

- **No standing access** to tenant data for staff. Platform roles (support, admin) are assigned only through infrastructure code, never from the app, never to automation identities in prod, and always with MFA
- **Consent:** staff enter a tenant only while its owner has an active, time-limited, revocable **support grant** (read or read-write); staff can request one. Break-glass access, if any, needs an ADR with a second approver and an immediate tenant notification
- **Support sessions ("act as"):** step-up sign-in, a reason, a short maximum (for example 60 minutes), a visible banner; the session acts as a chosen tenant role **intersected** with the grant scope. Revocation takes effect within seconds
- **Default deny per endpoint:** every tenant endpoint declares its support access (read, write, or denied), checked by an architecture test. Always denied: deletions, members and roles, tenant configuration, money movements, exports, credentials and MFA, and AI agents
- **Accountability:** writes are attributed to the support actor (not impersonating a person), every request in a session goes to an append-only log (no bodies) copied to immutable storage, and the product owner is alerted on each prod session. Whether tenants see the log is a product decision (ADR); the grant itself is always visible to them

## AI additions (LLM Top 10 2026 · Agentic Top 10 2026)

Apply to any component that calls a model (details and patterns in `ai.md`):

| Ids | Risk | Required controls |
|---|---|---|
| LLM01, ASI01 | Prompt injection / goal hijack | Treat user input **and retrieved or tool content** as untrusted data; separate system instructions from data; never let content grant permissions; adversarial cases in evals |
| LLM02, LLM08 | Sensitive information disclosure / hidden context exposure | Redact secrets and personal data before prompts; no secrets or authorization logic in system prompts (assume they leak); per-tenant isolation of context and memory |
| LLM03, ASI02, ASI03 | Excessive agency / tool misuse / privilege abuse | Minimal tool set with typed, validated arguments; tools act **with the end user's identity and permissions**, never a superuser; allowlisted destinations; human approval for irreversible actions; step and call limits |
| LLM04, ASI04 | Supply chain | Models, providers, embeddings, MCP servers, and agent tools are pinned, reviewed dependencies (ADR); verify sources and licenses |
| LLM05, ASI06 | Data, model, and memory poisoning | Ingest only from trusted, versioned sources; provenance metadata on chunks; review memory writes; ability to purge |
| LLM06 | Unbounded consumption | Token, step, time, and cost limits per request; rate limits and quotas per user and tenant; budget alerts |
| LLM07, ASI09 | Misinformation / over-trust | Grounding with citations, "I don't know" when unsupported, faithfulness evals, clear AI labeling, human review for high-stakes outputs |
| LLM09 | Vector and embedding weaknesses | Tenant/ACL filters inside the vector query; no cross-tenant indexes without filtering; deletion propagates to the index |
| LLM10, ASI05 | Improper output handling / unexpected code execution | Model output is untrusted: schema-validate, encode before rendering (no raw HTML/Markdown links to arbitrary URLs), never execute it (no `eval`, shell, or SQL from output); sandbox any code-execution tool |
| ASI07, ASI08, ASI10 | Inter-agent communication, cascading failures, rogue agents | Authenticated, schema-checked hand-offs between agents; timeouts and circuit breakers per agent/tool; kill switch and full tracing of agent actions

## Security headers baseline (checked by automation `@security` in every environment)

| Header | Value |
|---|---|
| `Strict-Transport-Security` | `max-age=31536000; includeSubDomains` (not on local) |
| `Content-Security-Policy` | `default-src 'self'; script-src 'self'; style-src 'self'; img-src 'self' data:; connect-src 'self'; frame-ancestors 'none'; base-uri 'self'; form-action 'self'; object-src 'none'` (adjust per app; CSS-in-JS needs a nonce, or `'unsafe-inline'` for styles only, recorded as an accepted risk) |
| `X-Content-Type-Options` | `nosniff` |
| `Referrer-Policy` | `strict-origin-when-cross-origin` |
| `Permissions-Policy` | Deny unused features, for example `camera=(), microphone=(), geolocation=()` |
| `Cross-Origin-Opener-Policy` | `same-origin` |
| `X-Frame-Options` | `DENY` (legacy backup for `frame-ancestors`) |
| `Cache-Control` (authenticated API) | `no-store` |
| `Server`, `X-Powered-By` | Absent, or without version information |
| `X-Robots-Tag` (n2a, and n1 in standard mode) | `noindex, nofollow` |

## CI security gates

Created from `.github/templates/workflows/security.yml`, `.github/templates/dependabot.yml`, and `.github/templates/zap-rules.tsv` (→ `.zap/rules.tsv`) by the Phase 0 "Security CI" roadmap item. `deploy.yml` calls `security.yml`, so n2a deploys only after it passes; ZAP runs after the n2a deploy. The `security / ...` jobs are required checks on `main`.

| Check | Tool | When | Blocks on |
|---|---|---|---|
| Secret scan | gitleaks (container) | Every push and PR | Any finding |
| SAST | CodeQL `security-extended` (public repos, or private repos with GitHub Code Security), with a step that fails on open critical/high alerts; otherwise Semgrep CE (`p/owasp-top-ten`) | Push, PR, weekly, before deploy | High or critical |
| Dependencies | osv-scanner (every push, free); Dependency Review on PRs (when available); Dependabot alerts and weekly updates | Push, PR, weekly | High or critical |
| Licenses | osv-scanner `--licenses=$ALLOWED_LICENSES` (repository variable, SPDX ids; default `MIT,Apache-2.0,BSD-2-Clause,BSD-3-Clause,ISC,0BSD,MPL-2.0,Unlicense,CC0-1.0,Python-2.0`) | Push, PR | Any dependency outside the allowlist (exceptions via ADR + osv-scanner config override) |
| Filesystem & IaC | Trivy `fs` (vulnerabilities, misconfiguration incl. Dockerfiles and `infra/`) | Push, PR | High or critical |
| Images & SBOM | Trivy `image` on every built image; SBOM (SPDX) per artifact; build provenance attestation | `deploy.yml` build | High or critical; deploy verifies the attestation |
| DAST | OWASP ZAP baseline (passive) | After each n2a deploy | Rules set to FAIL in `.zap/rules.tsv` |
| Headers & cookies | Automation `@security` | After every deploy, all environments | Any missing or weak header |

ZAP and automation pass the n2a/n1 access restriction with the edge access header from the `automation-<env>` environments; confirm that the scan reached the app, not the access gate.

## Severity & response

| Severity | Action |
|---|---|
| Critical / High | Blocks merge and promotion; fix before release |
| Medium | Fix within the current roadmap phase, or record an accepted-risk ADR with an expiry date |
| Low | Backlog item |

Accepted risks are recorded in `decisions.md` with an owner and an expiry date. Never disable a rule or scanner to make a build pass.

## Review procedure

`.github/prompts/security-review.prompt.md` (`/agent security-review`): scope, automated evidence, manual review against this checklist, a report in `.agent-os/security/`, and fixes through a spec.
