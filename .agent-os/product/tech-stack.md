# Technical Stack

Versions are the current stable releases when each component's skeleton spec runs; they are pinned in the component's manifest and lockfile (`package-lock.json`, `Directory.Packages.props`, `.terraform.lock.hcl`) and updated by Dependabot. Check the manifest, never memory, before using a feature.

## web (`apps/web`, profile `web-react`)

- **Language and runtime:** TypeScript (strict), Node.js current LTS with npm
- **Framework:** React 19 single-page app, built with Vite; installable PWA (web app manifest and a service worker for the app shell)
- **Styling:** Tailwind CSS with the design tokens of `.agent-os/product/design-system.md` (default identity adapted from clonify.com); no Material UI
- **Sign-in:** Auth0 SPA SDK (`@auth0/auth0-react`): Universal Login, Authorization Code + PKCE, tokens in memory, refresh token rotation
- **Data:** calls `club-api` on the same origin under `/api` (Vite dev proxy locally); API types generated from the committed OpenAPI document
- **Key libraries:** a QR renderer for the live credential; the native camera is used by employees (no in-app scanner needed); image crop before upload
- **Tests:** Vitest + Testing Library + user-event + jest-dom + `vitest-axe`, MSW for API mocks, Playwright (mocked e2e, desktop and mobile Chromium) with axe scans
- **Lint and format:** oxlint, Prettier (`prettier-plugin-tailwindcss`), `tsc --noEmit`
- **Hosting:** local Vite dev server (5173); n2a and prod on Cloudflare Pages behind the Cloudflare edge

## club-api (`services/club-api`, profile `net-services`)

- **Language and runtime:** C# on .NET 10 (LTS)
- **Framework:** ASP.NET Core minimal APIs (`MapGroup` + `TypedResults`), one deployable organized as a modular monolith (`Modules/{Module}/Public`)
- **Data store:** MongoDB (official `MongoDB.Driver`), one database per environment, collections owned by one module each
- **Authentication:** JWT bearer tokens issued by Auth0 (issuer, audience, signature and algorithm validated); roles and entitlements (plan, subscription status, admin) resolved from the database on every request
- **Integrations:** Mercado Pago subscriptions (preapproval API and signed webhooks), Cloudinary (signed direct uploads, image delivery), Auth0 (identity provider)
- **Key libraries:** FluentValidation, `Microsoft.Extensions.Http.Resilience`, OpenAPI, OpenTelemetry (ASP.NET Core, HttpClient, MongoDB instrumentation, OTLP exporter), `TimeProvider`
- **Tests:** xUnit, NSubstitute, `WebApplicationFactory`, Testcontainers (MongoDB), `FakeTimeProvider`, NetArchTest for module boundaries, coverlet (80% line floor)
- **Lint and format:** `-warnaserror`, .NET analyzers (`latest-recommended`), `dotnet format`
- **Hosting:** local `dotnet run` (5080) with MongoDB in Docker; n2a and prod on Azure Container Apps (consumption), image in GitHub Container Registry

## automation (`automation`, profile `automation-playwright`)

- **Language:** TypeScript (strict) on Node.js current LTS
- **Framework:** Playwright (UI and API projects, `TARGET_ENV` = local, n2a, prod), `@axe-core/playwright`, k6 for performance
- **Lint and format:** oxlint, Prettier, `tsc --noEmit`
- **Runs:** locally against the dev stack; in GitHub Actions after every deploy and on schedules (`delivery.md`)

## infra (`infra`, profile `infra-terraform`)

- **Tool:** Terraform (OpenTofu compatible), providers `cloudflare`, `azurerm`, `mongodbatlas`, `auth0` (tenant, applications, connections, MFA)
- **State:** HCP Terraform (free tier), one workspace per environment, with locking
- **Layout:** `modules/` + `envs/{n2a,prod}` (lean mode: no `n1`)
- **Checks:** `terraform fmt`, `tflint`, `terraform validate`, Trivy config scan

## Project

- **Architecture:** modular monolith (`club-api`) + SPA (`web`) on one origin; see `architecture.md` (DEC-002)
- **Repository layout:** single repository; `apps/`, `services/`, `automation/`, `infra/`
- **Identity:** Auth0 (free tier up to 25,000 monthly active users): email + password, Google, passwordless email code; MFA for administrators
- **Payments:** Mercado Pago subscriptions (ARS)
- **Images:** Cloudinary (free tier)
- **Database:** MongoDB Atlas, M0 (free) in AWS São Paulo (`sa-east-1`) per environment to start
- **Hosting and edge:** Cloudflare (DNS, TLS, WAF, Pages, a Worker routing `/api/*`, Access for n2a) + Azure Container Apps in Brazil South; IaC with Terraform (DEC-006)
- **Observability:** OpenTelemetry → Grafana Cloud (free tier); alerts by email to the owner (DEC-006)
- **CI/CD:** GitHub Actions; one build per commit promoted n2a → prod (DEC-004); security gates per DEC-005 (GitHub Code Security: CodeQL, Dependency Review, artifact attestations)
- **AI:** none
- **Repository URL:** https://github.com/nicanororlando/club-libertador
