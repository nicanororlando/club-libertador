---
applyTo: "<component-path>/**"
---

# <component> — Stack Overview (`web-react`)

Trust these instructions. Search the code only when something here is missing, fails, or no longer matches the code.

## What This Component Is

The `<app-name>` web frontend: a static single-page application built with React and Vite. User-facing copy is in `<ui-languages>` (default `<default-locale>`). It owns no data. It calls the backend described in `.agent-os/product/architecture.md` (if any) through `src/services`, always with **relative** `/api/...` URLs (same origin in every environment; the Vite dev server proxies `/api` to `<api-dev-target>`; with several backends, one proxy entry per `/api/{name}` prefix, longest first). There are no per-environment API URLs in the build.

## ⚠️ Critical Setup Rules

- **Add dependencies with `npm install --save` (or `--save -D`).** A user-level npm config may set `save=false`, in which case a plain `npm install {package}` silently skips `package.json`
- **Keep LF line endings.** `.gitattributes` and Prettier enforce LF; never convert files to CRLF
- **Change design tokens in pairs:** every token edit goes into both `src/styles/tokens.ts` and `src/styles/theme.css`, or `tokens.test.ts` fails
- **Every new API endpoint needs an MSW handler** in `src/mocks/handlers.ts` (unit tests fail on unhandled requests) **and** a `page.route()` mock in its e2e spec (MSW doesn't run in e2e)
- **The project `.npmrc` pins the public npm registry.** Never remove `registry=https://registry.npmjs.org/` or commit a lockfile that resolves packages from a private registry
- **Install the Playwright browser once** with `npx playwright install chromium` before running `npm run test:e2e`

## Tech Stack

| Area | Choice |
|---|---|
| UI framework | React (`react`, `react-dom`) |
| Build / dev server | Vite with `@vitejs/plugin-react` and `@tailwindcss/vite` |
| Language | TypeScript, strict mode, `tsc -b` for type-checking |
| Styling | Tailwind CSS 4+ (tokens in `src/styles/theme.css`) plus custom components |
| Component library *(optional)* | Material UI (`@mui/material`, Emotion), styled only via `src/styles/muiTheme.ts` |
| Icons | `lucide-react` |
| Lint / format | oxlint (`.oxlintrc.json`), Prettier 3 + `prettier-plugin-tailwindcss` |
| Unit tests | Vitest, React Testing Library, user-event, jest-dom, jsdom |
| Accessibility tests | `vitest-axe` (matchers registered in `src/test/setup.ts`) |
| E2E tests | Playwright + `@axe-core/playwright` (`e2e/`, desktop and mobile Chromium, against the production build) |
| Coverage | `@vitest/coverage-v8` |
| API mocking | MSW (`src/mocks/`): Node server in tests; browser worker only in `npm run dev:mock` |

Always check `package.json` for exact installed versions before using a library API.

## Commands

Run from `<component-path>`. Durations are approximate; use them to spot a hung command, not as limits. The skeleton spec records measured values here.

```bash
npm install              # Add packages with --save / --save -D
npm run dev              # Vite dev server against the real API (/api proxy); use this for local automation
npm run build            # tsc -b && vite build -> dist/
npm run preview          # Serve the production build locally
npm run lint             # oxlint
npm run typecheck        # tsc -b, including e2e/ via tsconfig.e2e.json
npm run format:check     # Prettier check; npm run format to fix
npm test                 # Vitest, single run
npm run test:watch       # Vitest, watch mode
npm run test:coverage    # Vitest with V8 coverage -> coverage/
npm run test:e2e         # Playwright: builds, serves on :4173, runs desktop + mobile
npm run test:e2e:ui      # Interactive Playwright UI
npm run test:e2e:report  # Open the last Playwright HTML report
```

## Project Layout

```
src/
  main.tsx              Entry point (renders App; starts the MSW worker only when VITE_USE_MOCKS=true)
  App.tsx               Root component (providers + layout + page)
  components/
    layout/             Site chrome: SiteLayout, Header, MobileNav, Footer, SkipLink, Logo
    ui/                 Reusable primitives: Button, Card, Badge, Container, Section, SectionHeader, Heading, TextField, GlowPanel
    sections/           Page sections; section-only sub-components and hooks live beside their section
  pages/                Page compositions
  data/                 Typed copy and ids (types.ts holds shared content types); per locale in data/{locale}/ when there are several languages
  hooks/                Shared custom hooks
  lib/                  Framework-agnostic helpers (cn, ...)
  services/             API client abstractions (the only place that calls fetch)
  mocks/                MSW handlers, browser worker, Node server
  styles/               tokens.ts (source of truth), theme.css, utilities.css, index.css, muiTheme.ts, AppProviders.tsx
  test/                 Vitest setup and test typings
e2e/                    Playwright specs and shared fixtures (fixtures.ts)
public/                 Static assets (mockServiceWorker.js is generated by `msw init`)
```

## Key Conventions

- Import from `src` with the `@/` alias (for example `@/components/ui/Button`)
- **Design tokens:** `src/styles/tokens.ts` is the source of truth; `theme.css` mirrors it for Tailwind; `tokens.test.ts` enforces parity
- **Copy:** all user-facing text lives in `src/data/*`, never hard-coded in components
- **Several languages:** `src/data/{locale}/*` with identical keys (a unit test enforces key parity); the active locale drives `lang`, `Intl`, and the `/{locale}/...` routes; a language switcher is keyboard-accessible; critical flows run in e2e for each locale
- **Class names:** combine with `cn()` from `@/lib/cn`
- **MUI:** styled only through `muiTheme.ts` overrides. The CSS layer order (`theme, base, mui, components, utilities`) is declared in `src/styles/index.css`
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
| Prettier fails on line endings | A file was saved with CRLF | `npm run format`; keep the editor on LF |
| Unit test fails with "unhandled request" | The MSW test server errors on unhandled requests | Add a handler in `src/mocks/handlers.ts` or a per-test `server.use(...)` |
| A unit test needs scrolling, canvas, or contrast | jsdom has none of these (the first two are stubbed in `src/test/setup.ts`) | Assert the call in the unit test; cover real behavior and contrast in an e2e spec |
| `npx playwright install chromium` fails with `UNABLE_TO_GET_ISSUER_CERT_LOCALLY` | A TLS-inspecting corporate proxy | Trust the OS store for that command only: `$env:NODE_OPTIONS='--use-system-ca'; npx playwright install chromium` (Node 22.15+). Never disable TLS verification |
| `npm run test:e2e` fails with "Executable doesn't exist" | Browser missing, or `@playwright/test` upgraded | `npx playwright install chromium` |
| E2E results don't reflect the latest change | A stale server on port 4173 is reused locally | Stop it and rerun `npm run test:e2e` |
| Passes locally, fails in CI | Different Node version, `npm install` instead of `npm ci`, timing-dependent assertions | Use the CI Node version and `npm ci`, use web-first assertions, inspect the `playwright-report` artifact |

## Agent Behavior

Push back, and propose the compliant alternative, when a request would:

- Use raw hex colors or arbitrary Tailwind values (`bg-[#123456]`, `p-[13px]`) where a design token exists
- Hard-code user-facing copy in a component instead of `src/data`
- Leave promises unhandled, or mix `.then()` chains with `await`
- Add lazy or optional async UI without a local `ErrorBoundary` + `Suspense`
- Ship fabricated testimonials, client logos, or results
