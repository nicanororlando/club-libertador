# Stack Profile: `web-react`

| Field | Value |
|---|---|
| Id | `web-react` |
| Version | 1.0.0 |
| Kind | frontend |
| Summary | React + Vite + TypeScript (strict) single-page app with Tailwind CSS design tokens, optional Material UI, unit, accessibility, and e2e tests, and MSW API mocks |
| Fits | Static site / JAMstack; the frontend of a monolith, modular monolith, or microservices system (calls its BFF or API) |
| Detect (existing code) | `package.json` with `react` and `vite`; `vite.config.ts` |
| Origin | Extracted from a production marketing SPA (React 19, Vite 8, TypeScript 7, Tailwind 4, MUI 9, Vitest 5, MSW 3, Playwright) |

## Placeholders

| Placeholder | Meaning | Example |
|---|---|---|
| `<component>` | Component name | `web` |
| `<component-path>` | Folder (never the repo root) | `apps/web` |
| `<app-name>` | Product or app name shown in docs | `Acme Portal` |
| `<ui-languages>` | Languages of the user-facing copy (one or several) | `Spanish` or `English, Spanish` |
| `<default-locale>` | Default BCP 47 locale (`lang`, `Intl`, fallback) | `es` |
| `<api-dev-target>` | Local API that the Vite dev proxy forwards `/api` to (`none` if there is no API yet: omit the proxy and MSW rules) | `http://localhost:8080` |

**Optional sections:** delete the Material UI rows and rules if MUI isn't used, and the MSW rules if the app calls no API.

## Files

| Source (`instructions/`) | `applyTo` | Purpose |
|---|---|---|
| `overview.instructions.md` | `<component-path>/**` | Stack, commands, layout, conventions, spec & task requirements, common issues |
| `critical-rules.instructions.md` | `<component-path>/**` | Versions, client security, dates, React performance, organization, ErrorBoundary/Suspense |
| `frontend-standards.instructions.md` | `<component-path>/**` | Component design, design tokens, reuse, lazy loading, accessibility tests |
| `e2e-testing.instructions.md` | `<component-path>/e2e/**` | Mocked Playwright flows and real-browser axe scans (pre-merge gate). Cross-environment tests live in `automation` |
| `definition-of-done.instructions.md` | `<component-path>/**` | Validation gate and checklist |

**Extras:** `skills/modern-web-guidance/` → `.github/skills/modern-web-guidance/`; `templates/design-system.md` → `.agent-os/product/design-system.md` (the default identity adapted from the clonify.com reference: palette, type, shapes, motion, `GlowPanel`).

## Validation gate

```bash
npm run lint && npm run typecheck && npm run format:check && npm test && npm run build && npm run test:e2e
```

## Skeleton (first spec for this component)

1. Scaffold with `npm create vite@latest <component-path> -- --template react-ts`, then upgrade to the latest stable React, Vite, and TypeScript. Add dependencies with `npm install --save` / `--save -D`
2. Add a project `.npmrc` with `registry=https://registry.npmjs.org/`, `.gitattributes` (`* text=auto eol=lf`), `.prettierrc.json` (with `prettier-plugin-tailwindcss`), `.prettierignore`, and `.oxlintrc.json`
3. Configure TypeScript strict mode, the `@/` alias in `tsconfig` and `vite.config.ts`, the dev proxy `server.proxy: { '/api': '<api-dev-target>' }`, and `tsconfig.e2e.json` for `e2e/` and `playwright.config.ts`
4. Add Tailwind CSS via `@tailwindcss/vite`; implement `.agent-os/product/design-system.md` (Geist fonts, `src/styles/tokens.ts` + `theme.css` + `tokens.test.ts` parity, `utilities.css` signature surfaces, the primitives including `GlowPanel`), and `index.css` with the declared layer order. Add `muiTheme.ts` + `AppProviders.tsx` if MUI is used
5. Add Vitest (jsdom) + Testing Library + user-event + jest-dom + `vitest-axe` with `src/test/setup.ts` (matchers, `scrollIntoView`/canvas stubs, MSW server lifecycle), and `@vitest/coverage-v8` with `lcov` output and 80% `thresholds`; add `web-vitals` and an error reporter called from error boundaries (`.github/playbooks/observability.md`)
6. Add MSW: `src/mocks/handlers.ts`, `browser.ts` (started from `main.tsx` only when `VITE_USE_MOCKS=true`, set by `npm run dev:mock`), `server.ts`; run `npx msw init public/ --save`
7. Add Playwright (`desktop-chromium` + `mobile-chromium`, `webServer` = build + preview on port 4173) and `e2e/fixtures.ts` (fails on page errors, provides `makeAxeBuilder()` with WCAG 2.2 A/AA tags)
8. Add the npm scripts `dev dev:mock build preview lint typecheck format format:check test test:watch test:coverage test:ui test:e2e test:e2e:ui test:e2e:report`
9. Build the layout shell (`SiteLayout`, `Header`, `Footer`, `SkipLink`) and one page with unit, `vitest-axe`, and e2e + axe tests
10. Copy `ci.yml` to `.github/workflows/<component>-ci.yml`, fill its placeholders, and add the shared paths it depends on (`packages/...`, root config) to its `PATHS` pattern
11. Run the validation gate, then record the measured durations and test counts in the overview's **Commands** section

## Common issues

See the **Common Issues & Workarounds** section of `overview.instructions.md`.
