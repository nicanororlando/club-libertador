# Technical Spec: Plans and Landing

## Requirements

### club-api (members module, feature `Plans`)

- Options `Plans` (`appsettings.json`, overridable by environment variables `Plans__0__PriceArs`, …) with the rows of DEC-001 exactly: `code`, `displayName`, `priceArs` (integer pesos), `freeMonths`, `features` (Spanish strings), `highlighted` (BUSINESS), `sortOrder`. Validated on start (three codes, price > 0, freeMonths 0–12).
- Collection `plans`: see `database-schema.md`; upserted by `code` at startup under a job lock; plans missing from configuration are never deleted (they may back existing subscriptions) but flagged `active: false`.
- `Members.Public.IPlanCatalog`: `GetAsync(code)` → plan (price, freeMonths, displayName) for billing (spec 09).

Routes: see `api-spec.md`.

### web

- `/` for anonymous visitors (signed-in members get the member home from spec 15; until then a placeholder with their membership status): sections hero (`GlowPanel`, "Los beneficios de tu pueblo, en tu celular"), "Cómo funciona" (Suscribite · Encontrá promociones · Mostrá tu credencial), categories preview (the default category names of spec 12, static copy), plans teaser (from `GET /plans`), businesses call to action ("¿Tenés un comercio?"), footer with legal links (spec 10 adds the pages) and "Botón de baja" (spec 09).
- `/planes`: plan cards (price formatted ARS without decimals, highlighted badge on BUSINESS); the free months appear as "1 mes gratis" / "2 meses gratis" for visitors and for members with `trialAvailable: true`, otherwise hidden; "Elegir plan" → anonymous: `loginWithRedirect({ appState: { returnTo: '/planes?plan=CODE' } })`; signed in: starts checkout (spec 09 wires the call; until then disabled with "Próximamente").
- Copy in `src/data/es-AR/landing.ts` and `plans.ts`; plan features come from the API (single source).
- SEO: per-route `<title>`/meta description, Open Graph image (static, 1200×630), `public/robots.txt` allowing all; n2a gets `noindex` from the edge header (spec 04).
- **Pre-launch mode**: `config.json` gains `launchMode: "PRELAUNCH" | "LIVE"` (local and n2a `LIVE`; prod `PRELAUNCH` until go-live, written by `promote.yml`, spec 06). In `PRELAUNCH` the router exposes only `/` (landing with the plans teaser from static copy in `src/data/es-AR/plans.ts`, "Muy pronto" instead of "Ingresar", and a contact link), `/terminos`, `/privacidad` (once spec 10 adds them) and the 404 page, and never calls `/api`. A unit test covers both modes.
- MSW handlers for `/api/v1/plans`; unit tests for each page state (loading, error, list); mocked e2e for landing → plans → sign-in redirect.

### Automation

- `ui/landing.spec.ts` (`@smoke @readonly`): landing renders (in prod pre-launch too). `ui/plans.spec.ts` (`@smoke @readonly @backend`): plans page with three plans, axe. `api/plans.spec.ts` (`@smoke @readonly @backend`): three plans, cache header.

## Affected Components

- club-api (members module), web (landing, plans pages), automation.

## Existing Pattern Reuse

- Reference data upserted by code at startup is new and recurring (categories in spec 12), so `Infrastructure/Mongo/ReferenceDataSeeder<T>` is generic.

## Delivery

- Prices are configuration per environment (`Plans__{i}__PriceArs`), documented in `delivery.md`; defaults in `appsettings.json` are DEC-001's.
