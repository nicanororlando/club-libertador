# Technical Spec: Web Skeleton

## Requirements

- Follow `.github/stacks/web-react/profile.md` › Skeleton steps 1–11 and `web.overview.instructions.md`; skip the MUI parts of step 4 (DEC-003).
- Design: implement `.agent-os/product/design-system.md` (tokens, `theme.css`, `utilities.css`, primitives incl. `GlowPanel`) with `tokens.test.ts` parity.
- `lang="es-AR"`; all copy in `src/data/es-AR/*`; `src/lib/format.ts` with `Intl` formatters for `es-AR` dates (`America/Argentina/Buenos_Aires`) and ARS currency, unit-tested.
- Routing: `react-router` data router in `src/app/router.tsx`; every page is a lazy route chunk wrapped in a local `ErrorBoundary` + `Suspense`; `NotFound` for `*`.
- Data: `@tanstack/react-query` provider in `src/app/AppProviders.tsx` (queries `retry: 1`, never on 4xx; `refetchOnWindowFocus: false`).
- `src/services/http.ts`: relative URLs, `Accept: application/json`, parses the success envelope (`content`, `metadata`) and the error envelope (`errors[]`, `.github/playbooks/architecture/api-conventions.md`) into a typed `ApiError` with `status` and `code`; an `onUnauthorized` hook (used by spec 07). Unit tests cover success, 4xx envelope, 5xx, network error, non-JSON body.
- Runtime settings: `src/services/config.ts` loads `/config.json` once (`{ auth0Domain, auth0ClientId, auth0Audience, environment }`); `public/config.json` holds local defaults with empty Auth0 values; deploys overwrite it (spec 06). Build once: no `VITE_*` environment values except `VITE_USE_MOCKS`.
- PWA: `vite-plugin-pwa` with `registerType: 'prompt'` (an "Actualizar" toast), manifest (`name` "Club Libertador", `short_name` "Club", `lang` `es-AR`, `display` `standalone`, theme color = forest token), maskable icons 192/512 generated from a placeholder mark; Workbox precaches the built shell only, `navigateFallback` `/index.html` with `navigateFallbackDenylist` for `/api/` and `/r/`, never caches `/api/**` or `/config.json`.
- Headers: `public/_headers` (Cloudflare Pages) with the baseline of `.github/playbooks/security.md` › Security headers; CSP `default-src 'self'; script-src 'self'; style-src 'self'; img-src 'self' data: https://res.cloudinary.com; connect-src 'self'; font-src 'self'; frame-ancestors 'none'; base-uri 'self'; form-action 'self'; object-src 'none'; worker-src 'self'; manifest-src 'self'` (spec 07 adds the Auth0 domain). Fonts self-hosted.
- Vite dev proxy: `/api` → `http://localhost:5080`.
- `e2e/`: `shell.spec.ts` (home renders, skip link, 404 page, axe scan on desktop and mobile).
- `.github/workflows/web-ci.yml` from `.github/stacks/web-react/ci.yml`, `PATHS` = `apps/web/**`, Node from `.nvmrc` (current LTS).

## Affected Components

- web (web-react) at `apps/web`: created.

## Existing Pattern Reuse

- Searched the repository for `apps/web`, `package.json`: none (greenfield). The profile's Skeleton is the pattern. Routes are a recurring pattern (every page), so `router.tsx` exposes a route-definition helper with an `access` field (`public`, `session`, `subscriber`, `business`, `admin`, `device`) that spec 07 turns into guards.

## Instruction Impact

### After implementation

- Record measured gate durations and test counts in `web.overview.instructions.md` › Commands; add `react-router`, TanStack Query and `vite-plugin-pwa` to its Tech Stack table and `src/app/` to the layout tree.

## External Dependencies

- **react-router**: routing · standard data router · MIT · maintained.
- **@tanstack/react-query**: server state, cache invalidation · MIT · maintained.
- **vite-plugin-pwa**: manifest + Workbox service worker · MIT · maintained.
