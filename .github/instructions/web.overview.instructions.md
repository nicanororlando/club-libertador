---
applyTo: "apps/web/**"
---

# web — Stack Overview (`web-react`)

Trust these instructions. Search the code only when something here is missing, fails, or no longer matches the code.

## What This Component Is

The `Club Libertador` web frontend: a static single-page application built with React and Vite. User-facing copy is in `Spanish` (default `es-AR`). It owns no data. It calls the backend described in `.agent-os/product/architecture.md` (if any) through `src/services`, always with **relative** `/api/...` URLs (same origin in every environment; the Vite dev server proxies `/api` to `http://localhost:5080`; with several backends, one proxy entry per `/api/{name}` prefix, longest first). There are no per-environment API URLs in the build.

## ⚠️ Critical Setup Rules

- **Add dependencies with `npm install --save` (or `--save -D`).** A user-level npm config may set `save=false`, in which case a plain `npm install {package}` silently skips `package.json`
- **Keep LF line endings.** `.gitattributes` and Prettier enforce LF; never convert files to CRLF
- **Change design tokens in pairs:** every token edit goes into both `src/styles/tokens.ts` and `src/styles/theme.css`, or `tokens.test.ts` fails
- **Every new API endpoint needs an MSW handler** in `src/mocks/handlers.ts` (unit tests fail on unhandled requests) **and** a `page.route()` mock in its e2e spec (MSW doesn't run in e2e)
- **The project `.npmrc` pins the public npm registry.** Never remove `registry=https://registry.npmjs.org/` or commit a lockfile that resolves packages from a private registry
- **Keep `include=optional` in `.npmrc`.** A user-level config may omit optional dependencies, which drops the native bindings of oxlint, Rollup, Tailwind, and Lightning CSS
- **Install the Playwright browser once** with `npx playwright install chromium` before running `npm run test:e2e`

## Tech Stack

| Area | Choice |
|---|---|
| UI framework | React (`react`, `react-dom`) |
| Build / dev server | Vite with `@vitejs/plugin-react` and `@tailwindcss/vite` |
| Language | TypeScript, strict mode, `tsc -b` for type-checking |
| Styling | Tailwind CSS 4+ (tokens in `src/styles/theme.css`) plus custom components |
| Icons | `lucide-react` |
| Fonts | Geist and Geist Mono, self-hosted (`@fontsource-variable/*`, imported in `main.tsx`) |
| Routing | `react-router` data router (`src/app/router.tsx`): every page is a lazy chunk in a local `ErrorBoundary` + `Suspense` and declares an `access` level |
| Server state | TanStack Query (`@tanstack/react-query`, client in `src/app/queryClient.ts`: one retry, never on 4xx, no refetch on focus) |
| Error boundaries | `react-error-boundary`; failures go to `reportError` in `src/services/telemetry.ts` (console only until the sign-in spec) |
| PWA | `vite-plugin-pwa` with `injectManifest` (options in `pwa.config.ts`; our own service worker `src/sw.ts`, typed by `tsconfig.sw.json`, with `workbox-precaching`/`workbox-routing`; `registerType: 'prompt'` with `UpdateToast`); icons generated from `public/logo.svg` by `@vite-pwa/assets-generator` run through `npx` (not a dependency, DEC-009; config in `pwa-assets.config.ts`) |
| Sign-in | Auth0 (`@auth0/auth0-react`, Universal Login, PKCE, refresh-token rotation, tokens in memory only); its own lazy chunk, loaded only where sign-in runs. Locally (`identityProvider: "local"` in `public/config.json`) the API's local identity provider instead (DEC-010): `LocalSessionProvider` (its own lazy chunk) and the `/ingresar` page |
| API types | Generated from `services/club-api/openapi/v1.json` by `npm run gen:api` into `src/services/api-schema.generated.ts`; `src/services/api-types.ts` names them (hand-written only for routes excluded from the contract: `/api/dev-auth/*` and the other Development-only routes) |
| Image crop | `react-easy-crop` (16:9 photo crop, lazy `ImageCropper` chunk; stubbed by `src/test/cropperStub.tsx` in unit tests) |
| QR codes | `uqr` (MIT, no dependencies): the credential's QR, drawn as SVG by `QrCode`; only in the `/credencial` page chunk (`check:bundle`) |
| Web vitals | `web-vitals` (`startWebVitals` in `src/services/telemetry.ts`) |
| Lint / format | oxlint (`.oxlintrc.json`), Prettier 3 + `prettier-plugin-tailwindcss` |
| Unit tests | Vitest, React Testing Library, user-event, jest-dom, jsdom |
| Accessibility tests | `vitest-axe` (matchers registered in `src/test/setup.ts`) |
| E2E tests | Playwright + `@axe-core/playwright` (`e2e/`, desktop and mobile Chromium, against the production build) |
| Coverage | `@vitest/coverage-v8` |
| API mocking | MSW (`src/mocks/`): Node server in tests; browser worker only in `npm run dev:mock`, served from `mock-public/` (never copied to `dist/`) |

Always check `package.json` for exact installed versions before using a library API.

## Commands

Run from `apps/web`. Durations were measured on 2026-12-01 (sign-in spec) on a Windows laptop; use them to spot a hung command, not as limits.

```bash
npm install              # Add packages with --save / --save -D
npm run dev              # Vite dev server on :5173 against the real API (/api proxy); use this for local automation
npm run dev:mock         # Same, with the MSW browser worker answering the API (.env.mock sets VITE_USE_MOCKS=true)
npm run build            # ~11 s. tsc -b && vite build -> dist/ (also generates sw.js and manifest.webmanifest)
npm run check:bundle     # <1 s, after build. Fails if the entry chunk (dist/assets/index-*.js) contains Auth0 code, the local identity provider (/api/dev-auth), the local checkout (/api/dev/mercado-pago) or the QR encoder (uqr); prints its size
npm run preview          # Serve the production build on :4173 with the headers of public/_headers
npm run lint             # ~3 s. oxlint --deny-warnings
npm run typecheck        # ~3 s. tsc -b, including e2e/ via tsconfig.e2e.json
npm run format:check     # ~4 s. Prettier check; npm run format to fix
npm test                 # ~55-90 s. Vitest, single run: 548 tests in 59 files (measured 2026-12-03, security fixes)
npm run test:watch       # Vitest, watch mode
npm run test:coverage    # ~45 s. Vitest with V8 coverage -> coverage/ (80% floor; 93% statements, 89% branches)
npm run test:e2e         # ~3.1 min. Playwright: builds, serves on :4173, runs desktop + mobile (159 passed, 1 skipped)
npm run test:e2e:ui      # Interactive Playwright UI
npm run test:e2e:report  # Open the last Playwright HTML report
npm run icons            # Regenerate the PWA icons from public/logo.svg
npm run gen:api          # Regenerate src/services/api-schema.generated.ts from services/club-api/openapi/v1.json
```

The full validation gate takes about 3 minutes (measured 2026-12-02, admin members spec). The entry chunk is 398.62 kB (126.31 kB gzip, Vite's figures; measured 2026-12-03, landing examples); the home page chunk (landing and member home) is 36.92 kB (12.01 kB gzip); the Auth0 chunk adds 237.29 kB (66.56 kB gzip) only where Auth0 sign-in runs, the local provider 3.33 kB (1.49 kB gzip) only locally; the photo cropper (`react-easy-crop`) 26.29 kB (7.80 kB gzip) only once an owner picks a photo.

## Project Layout

```
src/
  sw.ts                 The service worker (injectManifest): precache of the built shell, navigation fallback, push
                        and notificationclick (handlers in serviceWorker/, unit-tested); relative imports only
  main.tsx              Entry point: fonts, styles, MSW worker only when VITE_USE_MOCKS=true, /config.json, then
                        loadSessionProvider (Auth0 chunk or anonymous) before createRoot, then web vitals
  App.tsx               Root component (AppProviders + RouterProvider + UpdateToast); takes config and sessionProvider
  app/                  router.tsx (definePage, pageRoutes, access levels), RouteBoundary, AppProviders, queryClient,
                        runtimeConfig (RuntimeConfigContext, useIsPrelaunch)
  features/
    session/            Sign-in: SessionProvider.tsx (loadSessionProvider), Auth0SessionProvider and LocalSessionProvider
                        (lazy chunks, both with HttpSessionBridge), AnonymousSessionProvider, sessionContext (useSession),
                        localSignIn (the /ingresar page's context), useMe/useViewer, access.ts (resolveAccess) +
                        RequireAccess (route guards), navigation per role, sign-in UI
    preferences/        Spec 20: usePreferences/useSavePreferences, PreferencesSync (applies theme and text size),
                        uiPreferences (the first-paint cache, mirrored by public/theme-init.js), favoritesFirst,
                        usePushNotifications + pushSupport (the push opt-in)
  components/
    layout/             Site chrome: AppLayout, FullScreenLayout (pages without chrome), Header, MobileNav, Footer, SkipLink,
                        Logo, UpdateToast, PageError, PageLoading
    ui/                 Reusable primitives: Button, ButtonLink, Card, Badge, Container, Section, Heading, TextField,
                        SelectField, Tabs, DataTable (every admin list), Drawer, ConfirmDialog, GlowPanel
    sections/           Page sections; section-only sub-components and hooks live beside their section (admin/: the admin
                        area's navigation, DashboardCard, ListFooter, RowActionButton, members/, categories/, businesses/ (with the
                        BusinessPicker) and promotions/ with their tables, drawers and dialogs;
                        membership/: subscription state, actions, payments and the checkout return; business/: the shared
                        business form and summary; promotion/: the promotion fields, editor, crop and upload (useSaveWithImage,
                        shared with the admins); discovery/: the member feed, cards and promotion detail; credential/: the live
                        credential (QrCode, CredentialView, useLiveCredential, CredentialShortcut); counter/: the paired
                        phone's result screens, words form and pairing; devices/: the owner's paired phones; analytics/: the
                        owner's numbers; admin/redemptions/: the redemption report; member/: the member home and its
                        welcome card; welcome/: the welcome and its walkthrough, a lazy chunk)
  pages/                One folder per page (Home/, NotFound/, SignIn/, Membership/, Business/, Promotion/, Credential/, Counter/, DevCheckout/, Admin/ with
                        AdminLayout + one page per section);
                        each page is the default export of its lazy chunk
  data/                 types.ts, sectionIds.ts, and the copy in data/es-AR/ (uiLabels, navigation, home, notFound, footer)
  hooks/                Shared custom hooks (useCategories, useNow, useWakeLock, usePrefersReducedMotion, ...)
  lib/                  Framework-agnostic helpers (cn, format: es-AR dates in Buenos Aires time and ARS amounts,
                        sameOrigin: origin checks by parsing)
  services/             http.ts (the only fetch: envelope, ApiError, auth modes, onUnauthorized), config.ts
                        (/config.json, launchMode), telemetry.ts, api-types.ts + api-schema.generated.ts, one file per resource
  mocks/                MSW handlers, browser worker, Node server
  styles/               tokens.ts (source of truth), theme.css, utilities.css, index.css
  test/                 Vitest setup, renderApp (signInAs, sessionProviderFor; preloads every page chunk per test file), the
                        Auth0 mock, the virtual:pwa-register stub
e2e/                    Playwright specs, shared fixtures (fixtures.ts), page.route() mocks (mocks.ts) and page checks (pageChecks.ts: layout shift, sideways scroll, settled entry animations)
public/                 Static assets: config.json (runtime settings), _headers (CSP and security headers), theme-init.js
                        (first-paint theme, the only classic script), logo.svg and the
                        generated icons
mock-public/            mockServiceWorker.js (MSW `workerDirectory`, updated by msw on install); served only by
                        `npm run dev:mock`, never part of dist/
scripts/                check-bundle.mjs (npm run check:bundle)
pwa.config.ts           vite-plugin-pwa options (manifest, Workbox precache rules)
```

## Key Conventions

- Import from `src` with the `@/` alias (for example `@/components/ui/Button`)
- **Design tokens:** `src/styles/tokens.ts` is the source of truth; `theme.css` mirrors it for Tailwind; `tokens.test.ts` enforces parity
- **Copy:** all user-facing text lives in `src/data/*`, never hard-coded in components
- **Several languages:** `src/data/{locale}/*` with identical keys (a unit test enforces key parity); the active locale drives `lang`, `Intl`, and the `/{locale}/...` routes; a language switcher is keyboard-accessible; critical flows run in e2e for each locale
- **Class names:** combine with `cn()` from `@/lib/cn`
- **Pages:** add one with `definePage({ path, access, load })` to `pageRoutes` in `src/app/router.tsx`; `access` is one of `public`, `session`, `subscriber`, `business`, `admin`, `device`. `RequireAccess` applies `resolveAccess` (`features/session/access.ts`): `public`/`device` always render; otherwise visitors get the sign-in prompt, unverified members go to `/verificar-email`, members without the right membership to `/planes` (admin pages to `/`). The API enforces the same rules; the guard is only UX. `fullScreen: true` renders the page in `FullScreenLayout` (no header, navigation or footer; today `/credencial` and the counter pages)
- **Session:** read it with `useSession()` (`status` is `loading`/`anonymous`/`authenticated`) and the member with `useMe()`/`useViewer()`. Render the loading state while `status === 'loading'`, never visitor UI that fires API calls (the home page shows `PageLoading`, not the landing)
- **Lazy Auth0:** only `features/session/Auth0SessionProvider.tsx` imports `@auth0/*`, and only `loadSessionProvider` imports it, with a dynamic `import()`, when `launchMode === 'LIVE'` and `isSignInConfigured(config)`. `main.tsx` resolves the provider before `createRoot` and passes it through `App` → `AppProviders`, so `HttpSessionBridge` sets the token provider before any page asks for data. `npm run check:bundle` (CI, after the build) fails if Auth0 code reaches the entry chunk
- **Identity provider:** `/config.json` `identityProvider` is `auth0` (default when missing) or `local` (only the local `public/config.json`, DEC-010). `local` loads `LocalSessionProvider` the same lazy way: it restores the session with `POST /api/dev-auth/session` (HttpOnly cookie), keeps the access token in memory, renews it a minute before expiry and once on a 401, and `signIn` goes to `/ingresar?returnTo=...` (email + password, "Crear cuenta", Google shown disabled). With Auth0, `/ingresar` just starts Universal Login, and `signIn(returnTo, { connection: 'google-oauth2' })` goes straight to a connection. E2E specs get a signed-out Auth0 config by default (`e2e/fixtures.ts`); `mockLocalIdentity` mocks the local provider
- **Admin area:** `/admin` is a layout route (`AdminLayout` chunk, `admin` access) with one child page per section (`defineIndexPage` for the dashboard, `definePage` for the rest) and `adminNavigation` in `data/es-AR/navigation.ts`. Dashboard cards are `DashboardCard`s (own `ErrorBoundary` + `Suspense`, `useSuspenseQuery` inside); lists use `DataTable` with server-side sort and "Cargar más"; admin query keys start with `'admin'` (`adminKeys`), so a change can refresh the area with one invalidation. Dialogs shown only while open (category create/edit/delete) mount on demand and open themselves with `useOpenOnMount`. Nested `<dialog>`s inside the `Drawer` are fine: it ignores the `close` events React propagates from them. Catalog moderation (spec 16): `/admin/comercios` (drawer with suspend-with-reason / reactivate and the shared `BusinessForm` with admin error wording) and `/admin/promociones` (create on behalf with `BusinessPicker`, edit, delete; same `PromotionFields` and image flow as the owner, photo optional), plus the "Catálogo" card; the owner's promotion shows "Editada por la administración" while `lastEditedByAdmin`
- **Subscriptions (spec 09):** "Elegir plan" posts the checkout and leaves with `browserLocation.assign(checkoutUrl)` (only this origin, for the local checkout, or Mercado Pago's checkout origins: `isAllowedCheckoutUrl`). Billing answers actions at once, but `GET /users/me` catches up a few seconds later (outbox): `useMembershipChange` shows billing's answer and re-reads `me` every 3 s for up to 30 s until it matches. Billing's answer is kept in the query cache (`billingKeys.pendingChange`, written by every billing mutation through `recordBillingChange`), so another page opened right after a change (for example "Ir a Mi membresía" after `/membresia/baja`) keeps showing it until `me` catches up; `/membresia?checkout={id}` first calls `sync`. `/membresia/baja` ("Botón de baja", footer) cancels in two steps
- **Promotions (specs 14, 15):** the owner's `/comercio/promocion` saves the content, then uploads the photo: ticket → `uploadForm` (`http.ts`, XMLHttpRequest for upload progress; same-origin with the token, Cloudinary without it and only to `api.cloudinary.com`) → confirm. Photos are cropped to 16:9 and re-encoded as JPEG in the browser (`lib/cropImage.ts`, `ImageCropper` lazy chunk; the cropper's CSS is imported because the CSP blocks injected `<style>`), so the CSP allows `blob:` images and `https://api.cloudinary.com` in `connect-src`. The member home (`/` for verified members with access, or admins) is the feed: filters in the URL (`?q=` debounced 300 ms, `?categoria=`), `useInfiniteQuery` with "Cargar más", cards with `srcset` 600/1200 (`lib/imageSources.ts`), the first image `fetchpriority="high"`, the second eager, the rest lazy; `/promociones/:promotionId` is `subscriber`. A 403 `subscription_required` shows "Ver planes". `main` is at least a screen tall so the footer never shifts (CLS); `e2e/discovery.spec.ts` checks LCP < 2.5 s and CLS < 0.1 on the member home
- **Live credential (spec 17):** `/credencial` (`session` access, full screen) shows a notice instead when `me` isn't entitled or verified (or the API answers 403). `useLiveCredential` is a `useQuery` over `POST /users/me/credential` (`gcTime: 0`): renewed every `refreshAfterSeconds` while visible, on becoming visible (`staleTime` 10 s) and on reconnecting; a failed or paused renewal keeps the last credential until `expiresAt`, then "Sin conexión" (offline) or an error with retry. The QR is SVG from `uqr` (error correction M, quiet zone 4), the ring is the `credential-ring` utility (motion only with `prefers-reduced-motion: no-preference`; with reduced motion a ticking bar), and `useWakeLock` keeps the screen on while visible. The member home (`CredentialShortcut`), the promotion detail and the "Credencial" navigation item (audience `entitled`) link it
- **Counter devices and redemption (spec 18):** the owner pairs phones on `/comercio/dispositivos` (one-time code with a 10-minute countdown; the list polls every 5 s while a code is valid; `Desvincular` with confirmation). The shop phone is a `device` page without a member session, full screen: `/mostrador/vincular` (code + name; the API sets the `__Host-cl_device` cookie), `/mostrador` (`GET /devices/me`; 401 → pairing; the two-word form; `Desvincular este celular`) and `/r/:token` (the credential QR's link: `useRedeemToken` posts once, guarded by a ref against strict mode, then `history.replaceState` puts `/mostrador` in the address bar). Results are `RedemptionResultScreen` (green `bg-primary` with the member's name and the promotion, `navigator.vibrate(100)`; red `bg-error` with the message of `redemptionErrors.ts`, never member data; 401 links to pairing). Counter calls use `auth: 'device'`
- **Member welcome:** on `/`, a signed-in member without access (or unverified) gets `MemberWelcome` (its own lazy chunk, `loadMemberWelcome`, in a local `ErrorBoundary` + `Suspense` that falls back to the plain greeting): "¡Hola, {nombre}!", the CTA (`Empezar con un mes gratis` only while `me.trialAvailable`, else `Ver planes`; `Verificar email` first when unverified), the "Cómo funciona" walkthrough and a short FAQ. `WelcomeTour` is a carousel (modern-web-guidance `carousel`): a native scroll-snap track with `aria-roledescription` slides, Pause/Play first (label changes, no `aria-pressed`), finite Previous/Next (focus moves to the other one at the ends), step markers with `aria-current="step"` and an underline; it advances every 6 s (`useAutoAdvance`, the `welcome-progress` bar fills in the same 6 s) and never by default with reduced motion, and waits while hidden, hovered or focused; navigating by hand or swiping stops it. Illustrations are HTML/CSS/SVG examples labelled "Ejemplo" (real category names from `GET /categories`, the landing's defaults if they fail; no business names). Members with access see the dismissible "¡Ya sos socio!" card above the feed (replacing `CredentialShortcut` until closed), remembered per member in `localStorage` (`club-libertador:welcome-card-dismissed:{memberId}`)
- **Landing:** visitors get `Landing` on `/` (static copy in `data/es-AR/landing.ts`; only the plans teaser calls the API, and nothing does in pre-launch mode). Sections, in order: hero (`GlowPanel`; an example credential in a `PhoneFrame`, decorative and only from `lg`), "Cómo funciona", the redemption demo (`sections/landing/demo`), the categories explorer, the plans teaser, the businesses panel, the FAQ (`FaqList`) and the closing panel. The demo is a simulation that never leaves the browser (`useRedemptionDemo`): "Simular escaneo" or the credential's two words (compared without accents, case or extra spaces) show the counter's green screen, the example credential is marked as used, and "Probar de nuevo" renews it with other words; focus follows the screen that replaces the controls, and an `<output>` announces the result. Its counter strings repeat the real ones without importing `redemption.ts` (`landing.test.ts` keeps them equal). The categories explorer shows one generic example promotion per category (`ToggleChip` in a `fieldset`, the example in an `aria-live` region); examples are labelled "Ejemplo" and never name a business. Motion follows `design-system.md` › Examples and motion utilities: nothing on the landing moves for more than five seconds
- **Insights (spec 19) and limits (spec 21):** `/comercio` shows `BusinessAnalyticsSection` (own query and error state; the 30-day chart is SVG with attributes, because the CSP blocks inline styles, plus a "Ver datos" table); `/admin/canjes` filters by club days (default last 7, from ≤ to, < 366 days, else no request) and business, and downloads the CSV; the dashboard has a "Canjes de hoy" card. Promotion forms have `Límite por socio` (`redemptionLimit`); the detail and the owner's promotion show its badge
- **Local stand-ins (DEC-010):** `localPageRoutes` (today `/dev/checkout/:id`, the fake Mercado Pago checkout) are routed only when `/config.json` `environment` is `local`; they call `/api/dev/...` with `auth: 'bearer'` (`http.ts` defaults non-`/api/v1` paths to `none`) and stay out of the entry chunk (`check:bundle`). The bundle carries the local `public/config.json`; every deploy replaces it and `infra/scripts/deploy-web.sh` refuses `environment` or `identityProvider` `local` (automation `security/config.spec.ts` checks the served file on n2a and prod)
- **Launch mode:** `/config.json` sets `launchMode`: `LIVE`, or `PRELAUNCH`, which exposes only the landing, the legal pages and the 404 page (`prelaunchPageRoutes`), runs without sign-in and never calls `/api`. Read it with `useIsPrelaunch()`
- **API calls:** only through `src/services` → `http.ts`, with an auth mode per call: `bearer` (default for `/api/v1/**`: sends the member's access token; a 401, or a 403 `mfa_required`, sends the member to sign in again through `onUnauthorized`, and a 401 `account_deleted` signs out to `/cuenta/eliminada`), `device` (paired-device cookie only), `none` (anonymous routes; 401 is a plain error). Responses the API lets the browser cache (`GET /api/v1/categories`, 5 min) are read with `cache: 'no-cache'` where a change must show at once (admin pages). Request and response types come from `api-types.ts` (aliases of the generated schema; nullable request fields narrowed with `Complete<>`); run `npm run gen:api` after the contract changes
- **Same-origin checks:** decide whether a URL or path stays on this origin with `sameOriginPath` / `isSameOrigin` (`src/lib/sameOrigin.ts`): they parse with `new URL(candidate, base)`, compare origins and reject opaque (`"null"`) ones (modern-web-guidance `validate-origins`, its `new URL()` fallback because the `Origin` API isn't Baseline). Never use `startsWith` or a regular expression: `"/\t/evil.example"` passes them and leaves the site. `safeReturnTo`, the push handlers and `http.ts` (which fetches the resolved path) use the helper
- **Runtime settings:** read them with `loadConfig()` from `@/services/config` (`/config.json`, written per environment at deploy). Never add `VITE_*` values other than `VITE_USE_MOCKS`; the build is the same in every environment
- **Service worker:** `src/sw.ts` (injectManifest) precaches the built shell only (globs in `pwa.config.ts` › `injectManifest`) and registers no runtime caching. Never precache or runtime-cache `/api/**` or `/config.json`; `src/app/pwa.test.ts` and `e2e/shell.spec.ts` check it. It also shows push notifications (payload `{ title, body, url }`, same-origin paths only) and focuses or opens their page on click
- **Preferences and push (spec 20):** `/cuenta` › Preferencias saves each change at once (`PUT`, optimistic, serialized). Theme: `data-theme` on `<html>` (none = follow the system, `light`, `dark`; `theme.css` holds the dark palette, `tokens.darkColors`) and `data-text-size="large"` (112.5% root); `public/theme-init.js` applies the cached choice before the first paint. Surfaces that must not change (GlowPanel, QR code, counter results, logo, update toast) carry `data-theme="light"`. Favorites go first in the feed chips. Push: permission only on the toggle (the request starts in the click handler), subscribe with `GET /push/public-key` (503 `push_unavailable` shows "no disponibles"), then `POST /users/me/push-subscriptions` and the flag; iOS outside the installed app gets the install hint. E2E fake the permission and the push service (`fakePushService`); `mockAuth0`/`mockLocalIdentity` mock the preferences routes and categories (`mockPreferencesApi`)
- **Headers:** `public/_headers` holds the CSP and security headers; `npm run preview` (and so every e2e test) serves them, and the e2e fixture fails on console errors such as CSP violations
- **CSS layers:** the order (`theme, base, components, utilities`) is declared in `src/styles/index.css`. No Material UI (DEC-003)
- **Design:** the visual identity (adapted from the clonify.com reference), tokens, and resolution ladder are in `.agent-os/product/design-system.md`. Never guess a color, spacing, or type value
- **Modern web APIs:** for HTML/CSS/client-side JS work, use the `modern-web-guidance` skill before writing ad-hoc solutions

## Spec & Task Requirements

When a spec touches this component:

- **UI work:** resolve every visual value (color, spacing, type, radius, shadow, icon, layout pattern) through the ladder in `design-system.md` (token → utility/primitive → sibling component → ask). Record unresolved values as open questions; never substitute a "closest" value
- **Tests:** accessibility tests per visual state (`frontend-standards`) and mocked Playwright specs for new or changed flows (`e2e-testing`)
- **API calls:** go through `src/services` with relative `/api` URLs, with MSW handlers for unit tests and `page.route()` mocks for mocked e2e, covering success and failure
- **Cross-environment:** new or changed flows also get `automation` specs (`ui/`, tagged `@regression`, plus `@smoke` for the critical path)
- **Copy:** new strings go into `src/data/*`; e2e specs import them instead of hard-coding them
- **Expected deliverables** are browser-testable, with steps for desktop and mobile widths, and name the environments to check

## Common Issues & Workarounds

| Symptom | Cause | Fix |
|---|---|---|
| `npm install {package}` doesn't update `package.json` | A user-level npm config sets `save=false` | `npm install --save {package}` (or `--save -D`) |
| `Cannot find native binding` (oxlint) or `Cannot find module @rollup/rollup-win32-x64-msvc` | Optional dependencies were skipped | Keep `include=optional` in `.npmrc`; run `npm install --include=optional` |
| `npm ci` fails with `EPERM ... unlink ... .node` on Windows | A running `vite` dev or preview server holds a native module open | Stop that `node` process (by PID), then rerun |
| MSW option `onUnhandledRequest` doesn't type-check | MSW 3 renamed it | Use `onUnhandledFrame` (`'error'` in tests, `'bypass'` in the browser worker) |
| `npm run check:bundle` fails with "contains the Auth0 SDK" | A module in the entry graph imports `@auth0/*` or `Auth0SessionProvider` statically | Keep the only import in `loadSessionProvider` (dynamic `import()`); type-only imports are fine |
| `npm run check:bundle` fails with "contains the local identity provider" | A module in the entry graph imports `LocalSessionProvider` or `services/devAuth` statically | Same fix: only `loadSessionProvider` imports it, dynamically; pages use `useLocalSignIn()` (`localSignIn.ts`) |
| An e2e option like `allowedConsoleErrors: [/a/, /b/]` behaves oddly | Playwright reads a two-item array option as `[value, fixture options]` | Use one pattern (`/a|b/`) |
| `dev:mock` logs "Failed to register a ServiceWorker" | `mock-public/mockServiceWorker.js` is missing or stale | `npx msw init mock-public/ --save` |
| Prettier fails on line endings | A file was saved with CRLF | `npm run format`; keep the editor on LF |
| Unit test fails with "unhandled request" | The MSW test server errors on unhandled requests | Add a handler in `src/mocks/handlers.ts` or a per-test `server.use(...)` |
| A unit test needs scrolling, canvas, or contrast | jsdom has none of these (the first two are stubbed in `src/test/setup.ts`) | Assert the call in the unit test; cover real behavior and contrast in an e2e spec |
| `npx playwright install chromium` fails with `UNABLE_TO_GET_ISSUER_CERT_LOCALLY` | A TLS-inspecting corporate proxy | Trust the OS store for that command only: `$env:NODE_OPTIONS='--use-system-ca'; npx playwright install chromium` (Node 22.15+). Never disable TLS verification |
| `npm run test:e2e` fails with "Executable doesn't exist" | Browser missing, or `@playwright/test` upgraded | `npx playwright install chromium` |
| E2E results don't reflect the latest change | A stale server on port 4173 is reused locally | Stop it and rerun `npm run test:e2e` |
| `npm run test:e2e` fails with "Found another Vite preview process for this project" | Vite 8 refuses a second `vite preview` of the same project (for example one serving a snapshot on another port) | Leave the other one running: start `npx vite preview --bypass-lock --port 4173 --strictPort` after `npm run build`, run `npx playwright test` (it reuses that server locally), then stop it by PID |
| Passes locally, fails in CI | Different Node version, `npm install` instead of `npm ci`, timing-dependent assertions | Use the CI Node version and `npm ci`, use web-first assertions, inspect the `playwright-report` artifact |

## Agent Behavior

Push back, and propose the compliant alternative, when a request would:

- Use raw hex colors or arbitrary Tailwind values (`bg-[#123456]`, `p-[13px]`) where a design token exists
- Hard-code user-facing copy in a component instead of `src/data`
- Leave promises unhandled, or mix `.then()` chains with `await`
- Add lazy or optional async UI without a local `ErrorBoundary` + `Suspense`
- Ship fabricated testimonials, client logos, or results
