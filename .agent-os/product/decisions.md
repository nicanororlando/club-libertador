# Product Decisions Log

> Override priority: highest. These decisions override conflicting preferences elsewhere.

## 2026-11-30: Product scope, plans and redemption model

**ID:** DEC-001 · **Status:** Accepted · **Category:** product

### Decision

Club Libertador is a local discount club for Libertador San Martín, built as an installable web app (PWA) with the user interface in Spanish (`es-AR`). The MVP keeps the scope of the previous application (members, plans, businesses with one active promotion each, promotion feed, administration) and adds what it lacked:

- **Paid subscriptions** with Mercado Pago (Cliente, Negocios, Premium; monthly, ARS, free trial months).
- **Real in-store redemption with a "live credential".** The member's home screen shows a rotating signed QR, renewed every 25 s, valid 45 s and usable once, plus a rotating two-word code (for example "manzana dorada") and a live animation. The shop employee scans the QR with the phone's normal camera on a counter device the owner paired once. The server checks that the membership is active, shows a large green or red screen, and records the redemption automatically. The QR identifies only the member: the promotion follows from the paired device, because each business has a single active promotion. The two words are the fallback, typed on the paired device.
- **No redemption limit.** Every valid redemption is recorded; per-promotion limits are a later option.
- **One active promotion per business, always.** A business has at most one active promotion at any time, whatever its plan (Negocios or Premium); this is enforced by the API (a unique index on the active promotion per business) and no plan, copy, admin action or feature may offer more.
- **Plans** (reference data read from configuration at startup, so a price change needs a restart, not a rebuild). The features below are the exact copy shown on the pricing page:

| Code | Name | Monthly price (ARS) | Free months | Features (Spanish copy) |
|---|---|---:|---:|---|
| `CUSTOMER` | Cliente | 5900 | 1 | Accedé a todas las promociones · Canjeá con tu credencial digital en comercios locales |
| `BUSINESS` | Negocios | 9900 | 2 | Publicá una promoción activa para tu comercio · Gestioná el perfil de tu comercio · Mirá visitas y canjes de tu promoción |
| `PREMIUM` | Premium | 13000 | 2 | Todo lo de Cliente y Negocios: tu comercio con una promoción activa y acceso a todas las promociones como socio |

Display names changed on 2026-12-03 to Cliente / Negocios / Premium (plan codes `CUSTOMER`, `BUSINESS`, `PREMIUM` are unchanged).

- **Free trial once per member:** the plan's free months apply only to a member's first paid subscription; later subscriptions and plan changes start charging at once.
- **Administrators don't touch Mercado Pago charges.** They grant complimentary access (1–24 months, with a plan, no payment) and can end it; paid subscriptions are changed only by the member.
- **Unpaired phones learn nothing.** A member's QR scanned by a phone that isn't a paired counter device shows "Este celular no está vinculado a un comercio", with no member data, and records nothing. Any active member can redeem at any participating business.

- **Sign-in** uses a managed identity provider (DEC-002): email + password, Google, and a passwordless email code.

### Context

The previous application (`club-libertador-old`) had the catalog and administration, but its "Canjear" button did nothing and its billing form sent nothing. Research on Argentine benefit clubs found visual checks only: Club La Nación asks for "credencial y DNI" and records nothing. Coupon platforms such as Bonda and MODO don't verify membership in the shop. The owner wants redemption to be effortless for the member and the employee and still prove an active membership.

### Alternatives Considered

- **Printed or static digital card checked by eye:** simplest; screenshots and expired members pass, and nothing is recorded.
- **Six-digit rotating code:** works, but the owner prefers words, which are easier to read aloud. Two words keep the number of combinations high.
- **Static QR at the counter scanned by the member:** easy for the shop, but can be copied and used remotely (`ideas.md` IDEA-002).
- **DNI lookup:** a DNI is not secret, so anyone can use another person's.
- **Google/Apple Wallet passes:** strong, but cost and complexity are high for an MVP (`ideas.md` IDEA-001).

### Consequences

- Members need a phone with internet at the counter; shops need a paired phone with a camera.
- Redemption data gives businesses real metrics and adds personal data to protect (`security.md` §3).
- The previous app's Premium copy ("promociones ilimitadas", "análisis avanzados", "soporte prioritario") is dropped: Premium is the union of Cliente and Negocios, never more promotions (IDEA-003, accepted).

## 2026-11-30: Modular monolith and SPA in a single repository

**ID:** DEC-002 · **Status:** Accepted · **Category:** technical

### Decision

The system is a modular monolith, `club-api` in `services/club-api`, with the modules `members`, `billing`, `catalog`, `redemption` and the technical module `shared`. A React SPA, `web` in `apps/web`, is served on the same origin, and Auth0 is the identity provider. All of it lives in a single repository, together with `automation/` and `infra/`. Modules talk only through public interfaces and outbox events, and NetArchTest enforces the boundaries. See `architecture.md`.

### Context

One developer, a minimal budget, lean environments, and thousands of members expected. The previous implementation had three deployables (a Spring Cloud Gateway "remote", a Spring Authorization Server and a club-service) plus five service modules, and its own rebuild analysis concluded that this cost about three times the memory and many ordered deploys without any need for independent scaling.

### Alternatives Considered

- **Microservices + BFF (`java-remote` + `net-services`):** independent deploys and scaling; several deployables, an internal token relay and much higher hosting and operations cost for one developer. Rejected.
- **Modular monolith on Java Spring Boot (like the previous app):** reuses the previous stack's knowledge; there is no profile for it in the framework, so one would have to be written and maintained. Not chosen.
- **Own authorization server (as before):** full control; credentials, signing keys and email flows to secure and operate ourselves. Replaced by Auth0.

### Consequences

- One API image and one database per environment. A module can be extracted into a service later, because it already owns its data and public interface.
- Entitlements are read from the database on every request (two point reads), so changes apply at once.
- Auth0 is an external dependency. Its free tier (25,000 monthly active users) is a scaling trigger.

## 2026-11-30: Stack profiles per component

**ID:** DEC-003 · **Status:** Accepted · **Category:** technical

### Decision

| Component | Path | Profile | Notes |
|---|---|---|---|
| web | `apps/web` | `web-react` 1.0.0 | Tailwind with the default clonify-based identity; Material UI not used (its optional rules removed); MSW kept |
| club-api | `services/club-api` | `net-services` 1.0.0 | .NET 10 LTS minimal APIs, MongoDB; browser-facing through the same origin; Redis rules removed (no cache); outbound HTTP rules kept (Mercado Pago, Cloudinary, Auth0) |
| automation | `automation` | `automation-playwright` 1.0.0 | UI + API, `TARGET_ENV` local, n2a, prod |
| infra | `infra` | `infra-terraform` 1.0.0 | Cloudflare, Azure, Atlas providers; HCP Terraform state |

The unused profiles `java-remote` and `ai-python-langgraph` are kept in `.github/stacks/` at the owner's request. They are not activated.

### Context

The framework's catalog covers each component. The owner chose the default visual identity over the previous app's MUI look.

### Alternatives Considered

- **MUI + Inter (the previous look):** familiar; the owner preferred the framework's identity with Tailwind.
- **A generated Java Spring MVC profile:** see DEC-002.

### Consequences

- Each component's rules are auto-applied under its folder (`.github/instructions/{component}.*`).
- The previous Java code is not reused. The product rules carry over through the product docs and specs.

## 2026-11-30: Lean environments, subdomains and promotion

**ID:** DEC-004 · **Status:** Accepted · **Category:** process

### Decision

- Lean environment mode: local, n2a, prod.
- Subdomains of one domain: `n2a.clublibertador.com` and `clublibertador.com`. The API is under `/api` on the same origin.
- One build per commit, deployed automatically to n2a on `main` and promoted unchanged to prod after approval by @nicanororlando.
- Lean start: the prod backend is applied only at go-live (`delivery.md`).
- Conventional Commits, pushed after each parent task. GitHub Actions. Automation runs per environment (`delivery.md`).

### Context

A solo developer, a tight budget, no production data yet, and only one domain to buy.

### Alternatives Considered

- **Standard mode with n1:** a UAT environment with anonymized data; there are no testers and no production data yet, so it would be extra cost without a user.
- **Separate domains:** stronger isolation between environments; costs a second domain. The same-site rules (`__Host-` cookies, per-environment `Origin` allowlist, separate tenants) are applied instead.

### Consequences

- Performance tests and UAT run on n2a.
- n2a and prod are same-site, so they never share cookies, identity tenants, secrets or data.

## 2026-11-30: Security baseline and CI gates

**ID:** DEC-005 · **Status:** Accepted · **Category:** security

### Decision

- **Baselines:** OWASP Top 10:2025, OWASP API Security Top 10:2023 and ASVS 5.0 Level 2.
- **Repository:** private with GitHub Code Security.
- **CI gates:** gitleaks, CodeQL `security-extended` (fails on high or critical), Dependency Review on PRs, osv-scanner with the default license allowlist, Trivy (filesystem, IaC, images), an SBOM and a build provenance attestation per artifact (verified before deploy), a ZAP baseline after each n2a deploy, and automation `@security` in every environment.
- **Accepted risk:** promotion images are not malware-scanned. They are images only, type- and size-checked, and re-encoded by Cloudinary on delivery. Owner: @nicanororlando. Review by 2027-11-30, or earlier if any non-image upload is added.

### Context

Payments, personal data and redemption records are in scope. The security model is in `security.md`.

### Alternatives Considered

- **Semgrep CE instead of CodeQL:** free for private repositories; GitHub Code Security is available, so CodeQL is used.

### Consequences

- High or critical findings block merge and promotion.
- `security.yml` must pass before every n2a deploy.

## 2026-11-30: Hosting and observability

**ID:** DEC-006 · **Status:** Accepted · **Category:** technical

### Decision

- **Edge:** Cloudflare free plan for DNS, TLS, WAF, Pages (serves `web`), a Worker that routes `/api/*` to the API and adds the origin secret, and Access with email PIN, which restricts n2a.
- **API:** Azure Container Apps in Brazil South, consumption plan. n2a scales to zero; prod keeps 1 replica minimum. Images come from GHCR.
- **Data:** MongoDB Atlas M0 in AWS São Paulo, one Atlas project per environment.
- **Images:** Cloudinary.
- **IaC:** Terraform (providers Cloudflare, Azure, Atlas, Auth0) with remote state in HCP Terraform.
- **Observability:** OpenTelemetry to Grafana Cloud (free tier), with alerts by email to the owner. SLOs: 99.9% availability and p95 < 500 ms, plus redemption verify p95 < 300 ms.
- **Estimated cost:** about USD 0/month while building, USD 10–25/month at go-live, USD 60–120/month at 10×. Scaling triggers are in `delivery.md`.

### Context

The budget is minimal (free tiers first), and users are in Argentina, so services sit in the nearest regions (São Paulo, Brazil South).

### Alternatives Considered

- **All Azure (Static Web Apps + Front Door + Container Apps):** a single vendor; Front Door adds about USD 35/month.
- **AWS (CloudFront + S3 + App Runner):** a mature option; App Runner has no scale to zero and its minimum cost is higher.
- **Railway or Render (as before):** simple; not in the framework's hosting contract (edge routing, non-production access, IaC), and the free tiers sleep.
- **Azure Monitor:** 5 GB free; ties observability to Azure. Grafana Cloud stays portable.

### Consequences

- Three platform providers (Cloudflare, Azure, Atlas) plus SaaS (Auth0, Mercado Pago, Cloudinary, Grafana), all managed through Terraform where providers exist.
- Workers' free quota and Atlas M0 are the first limits to watch.

## 2026-12-01: Atlas access list open to the internet (accepted risk)

**ID:** DEC-007 · **Status:** Accepted · **Category:** security

### Decision

The Atlas access list of each environment allows `0.0.0.0/0`. Owner: @nicanororlando. Expiry: 2027-06-01, or the go-live review in spec 23, whichever comes first.

### Context

Container Apps on the consumption plan have no static egress IP, and Atlas M0/Flex have no private endpoints.

### Alternatives Considered

- **Static egress (workload profile + NAT gateway) with an IP allowlist:** closes the gap; about USD 30/month.
- **Private endpoint:** needs Atlas M10 or higher.

### Consequences

- Mitigations: TLS only, a generated 32-character password scoped to `readWrite` on one database, Atlas alerts on authentication failures.
- **Note, 2026-12-03 (security review SR-05):** the third mitigation above does not exist. Atlas M0 and FLEX offer no alert on failed authentications (it needs M10 or higher, like private endpoints), and none was ever configured. What replaces it, as code: the database user's password is regenerated every calendar quarter with the other generated secrets (`infra/modules/data` › `password_rotation_period`, in-place update of the user, new `MONGODB_URI` in Key Vault and a new revision in the same apply). The risk stays accepted with the same owner and expiry; TLS, the single-database scope and the rotation are the mitigations, and failed authentications remain undetected until M10.

## 2026-12-01: Notifications module (amends DEC-002)

**ID:** DEC-008 · **Status:** Accepted · **Category:** technical

### Decision

Web push notifications live in a fifth module, `notifications` (spec 20), which depends on the public interfaces of `members` and `catalog`.

### Context

Putting them in `members` would create a cycle, because `catalog` already depends on `members` (owner business entitlement, spec 13).

### Consequences

- One more module to keep inside the boundary tests; no new deployable.

## 2026-12-01: License allowlist (amends DEC-005)

**ID:** DEC-009 · **Status:** Accepted · **Category:** security

### Decision

- The osv-scanner license allowlist adds three permissive licenses to the default list: `OFL-1.1` (the Geist fonts shipped by `web`), `BlueOak-1.0.0` (glob, minimatch and others in the web toolchain) and `CC-BY-4.0` (the caniuse-lite data used by the build).
- Overrides live in `osv-scanner.toml` at the repository root, each with a reason. The only one: `NetArchTest.Rules` (test only) is MIT upstream, but its package has no license metadata.
- The PWA icon generator (`@vite-pwa/assets-generator`) is not a dependency: `npm run icons` runs a pinned version through `npx`, so its image library (sharp, with LGPL-3.0 libvips binaries) stays out of the lockfile.
- Copyleft licenses (GPL, LGPL, AGPL) stay outside the allowlist; any exception needs a new decision.

### Context

The first license check of the web and API dependencies found these licenses outside the default allowlist. None restricts a closed-source web app: the fonts may be embedded and served, and the other two apply only to build tooling and data.

### Consequences

- The `licenses` job in `security.yml` passes with the extended list and the override file; the list can still be replaced with the `ALLOWED_LICENSES` repository variable.
- Regenerating the icons downloads the generator on demand (needs network access).

## 2026-12-02: Local development substitutes

**ID:** DEC-010 · **Status:** Accepted · **Category:** technical

### Decision

Local development runs the whole app without third-party accounts through substitutes inside `club-api`. They are enabled only by settings in `appsettings.Development.json`, and the API refuses to start when any of them is enabled outside the `Development` environment:

| Setting | Replaces | Local behavior |
|---|---|---|
| `DevAuth:Enabled` | Auth0 sign-in and the Management API | A local identity provider: email + password sign-up and sign-in, RS256 access tokens with the same claims the Auth0 Action adds, a session cookie for silent renewal. The web shows its own `/ingresar` page |
| `MercadoPago:Mode = Fake` | Mercado Pago checkout and subscription API | A fake gateway: checkout opens a local page with a test card already filled in; confirming authorizes the subscription through the same webhook processing path |
| `Media:Mode = Local` | Cloudinary uploads | Images are stored on disk (git-ignored) and served by the API |
| No `VAPID_PUBLIC_KEY` (Development only) | The environment's VAPID keys for web push | A P-256 pair is generated once and kept in `devVapidKeys`, so local browser subscriptions survive restarts; elsewhere push stays off until the keys are set |

The production paths stay the default: Auth0 Universal Login (email + password; Google prepared as a connection), Mercado Pago and Cloudinary. Substitute endpoints are excluded from the OpenAPI contract.

### Context

The owner creates the Auth0 tenant, the Mercado Pago account and Cloudinary later; meanwhile every feature must be usable and testable end to end on a laptop.

### Consequences

- Local sign-in, payments and uploads don't prove the real integrations; the n2a sandbox checks in each spec still apply.
- The startup guard and its tests are the safety net: a substitute can never run in n2a or prod.
- **2026-12-03 (security review):** the guard has a second condition, because the environment name alone is one setting away: even in `Development` it refuses when `DEPLOYMENT_ENVIRONMENT` isn't `local` or `ORIGIN_SHARED_SECRET` is set (both are always present on a deployed container). `appsettings.Development.json` is no longer published, so it never reaches the image.

## 2026-12-02: Runtime secrets in Key Vault, zone settings in the bootstrap

**ID:** DEC-011 · **Status:** Accepted (approved by @nicanororlando, 2026-12-03) · **Category:** technical

### Decision

- `club-api` reads its secrets from one Azure Key Vault per environment (`kv-clublib-<env>-<suffix>`, RBAC, purge protection in prod) through a user-assigned managed identity (`id-club-api-<env>`, Key Vault Secrets User on its resource group only). The Container App references the secrets; values are generated by Terraform (origin secret and credential signing key with quarterly rotation, MongoDB URI, Auth0 Management secret) or set once by the owner with `az keyvault secret set` (Mercado Pago, Cloudinary, VAPID private key, OTLP headers, GHCR pull token) over a write-only placeholder that Terraform never reads back. Amends DEC-006 and `security.md` › Secrets (adds Azure Key Vault to the stores).
- Zone-wide Cloudflare settings (SSL strict, HTTPS only, TLS minimum, HSTS, the `noindex` header rule for n2a and the Free Managed WAF ruleset) live in `infra/modules/zone`, applied only by `infra/bootstrap`, because a zone has one ruleset per phase and both environments are subdomains of the same zone.
- Repository settings (environments, reviewers, branch protection, non-secret variables) are Terraform in `infra/bootstrap`, applied by the owner; `infra/bootstrap/verify.ps1` is the `--check`.

### Context

Secrets that come from outside Terraform would otherwise have to be passed to every plan and apply (pull-request plans of prod can't read the prod environment's secrets), and pipeline-set Container App secrets would be removed by the next apply. The hosting contract asks for the platform's secret store with a managed identity. Zone rulesets can't be split between two Terraform roots.

### Alternatives Considered

- **Container App secrets set from GitHub environment secrets:** no extra resource; noisy or wrong plans whenever a secret isn't available to the job, and every secret duplicated in GitHub.
- **Zone rulesets owned by the prod root:** n2a would depend on prod promotions for its `noindex` and WAF.

### Consequences

- About USD 0.03 per 10,000 Key Vault operations (negligible); the vault keeps public network access with RBAC (no VNet on the consumption plan), recorded as a trivy ignore with its reason.
- Changing zone-wide settings needs the owner to re-apply `infra/bootstrap`.
