# Product Roadmap

## Phase 0: Foundation

- [ ] Skeleton: web (web-react) - per the profile's Skeleton section, plus the PWA manifest and the `/config.json` runtime settings `S`
- [ ] Skeleton: club-api (net-services) - per the profile's Skeleton section, as a modular monolith (`Modules/{Module}/Public`, NetArchTest boundaries, outbox), Auth0 JWT validation, `/api/health`, `.gitignore` (`dotnet new gitignore`) `S`
- [ ] Skeleton: automation (automation-playwright) - per the profile's Skeleton section `S`
- [ ] Infrastructure: infra (infra-terraform) - hosting per DEC-006 (Cloudflare edge and Pages, Azure Container Apps, Atlas), n2a environment applied, prod written and planned only (lean start) `M`
- [ ] Security CI - security.yml, dependabot.yml, .zap/rules.tsv from .github/templates/ `S`
- [ ] Delivery pipeline - deploy.yml + promote.yml from .github/templates/workflows/ (no n1 jobs), /api/health contract, repository settings (protected main, environments n2a and prod, automation-n2a and automation-prod), edge access for n2a, dashboards, SLO alerts, and runbooks per observability.md `M`

## Phase 1: Members and subscriptions

**Goal:** a resident can sign in, pay a plan with Mercado Pago and see an active membership. · **Success criteria:** a new user goes from the landing page to an active (trial or paid) subscription in under 3 minutes; subscription changes apply on the next request.

- [ ] Landing and plans - public landing page and plan cards with the prices, free months and exact feature copy of DEC-001 (Premium = Customer + Business, one active promotion) `S`
- [ ] Sign-in with Auth0 - email + password, Google and passwordless email code; sign-out; member profile created on first sign-in `M`
- [ ] Members and entitlements - plan, subscription status and admin role resolved per request; admin bootstrap at go-live `S`
- [ ] Mercado Pago subscriptions - checkout per plan with free trial months, signed webhooks, pause (1–12 months, a daily job ends expired pauses), cancel ("botón de baja") and reactivate, failed-payment handling `L`
- [ ] Membership page - status, plan, trial and pause dates, change plan, manage subscription `S`
- [ ] Account and legal - terms and privacy pages (Ley 25.326), profile data export and account deletion `S`
- [ ] Admin: members - member list, subscription override, free months, grant or revoke admin `M`

## Phase 2: Catalog and discovery

**Goal:** members find local promotions; businesses publish theirs. · **Success criteria:** a member finds a promotion in under 5 seconds; a promotion published by a business shows up in the feed immediately.

- [ ] Categories - default set (Supermercados, Restaurantes, Indumentaria, Salud, Servicios, Ferreterías, Belleza, Tecnología, Educación, Entretenimiento) and admin management (create, rename, reorder, delete only when unused) `S`
- [ ] Seed data - synthetic members, businesses, promotions and categories for local, automation and n2a demos (never in prod) `S`
- [ ] Business profile - registration (Business or Premium plan with an active subscription), profile edit, one business per owner `M`
- [ ] Promotion publishing - one active promotion per business with title, description, expiry and an image uploaded directly to Cloudinary (cropped to 16:9) `M`
- [ ] Promotion feed - image-first cards, category filter, server-side search (title or business name, accent-insensitive), paging `M`
- [ ] Promotion detail - full information, address, phone, hours, "present your credential" note, view counter `S`
- [ ] Admin: catalog moderation - edit, suspend or activate businesses (suspending hides their promotion), create a promotion on behalf of a business, edit or remove promotions and their images, dashboard stats `M`

## Phase 3: Live credential and redemption

**Goal:** redeeming takes seconds for the member and the employee and always proves an active membership. · **Success criteria:** a redemption from opening the app to the green screen takes under 10 seconds; no redemption is accepted for an inactive membership or an expired token.

- [ ] Live credential - home screen with a rotating signed QR (renewed every 25 s, valid 45 s, single use) and a rotating two-word code, live animation and clock `M`
- [ ] Counter devices - the owner pairs the shop's phones with a one-time code, lists and revokes them `S`
- [ ] Scan and verify - the employee scans with the native camera; a large green (member name, promotion) or red screen; the redemption is recorded automatically `M`
- [ ] Two-word fallback - the employee types the two words on the paired device to verify and record `S`
- [ ] Business analytics - views and redemptions of the active promotion `S`
- [ ] Admin: redemption report - list by date range and business, redemptions today on the dashboard `M`

## Phase 4: Engagement and scale

**Goal:** members come back and the platform holds thousands of members. · **Success criteria:** 30-day member retention ≥ 60%; k6 at 200 virtual users within the SLOs.

- [ ] Preferences - theme (light/dark), text size, favorite categories shown first in the feed filter `S`
- [ ] Notifications - web push (installed PWA) for new promotions in favorite categories, with opt-in `M`
- [ ] Per-promotion redemption limits - optional limit chosen by the business (for example once per day) `S`
- [ ] Data retention - anonymize redemptions older than 24 months, purge deleted accounts after 30 days (`security.md` §3) `S`
- [ ] Capacity hardening - k6 suite, Atlas tier upgrade per the scaling table, prod go-live checklist `M`
