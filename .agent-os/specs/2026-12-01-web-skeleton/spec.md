# Spec: Web Skeleton

> Created: 2026-12-01 · Status: Planning · Order: 01 · Model: per task (standard: 1, 2, 3, 4, 5 · light: 6, 7) · Roadmap: Phase 0 › Skeleton: web (web-react)

## Overview

Create the `web` component at `apps/web`: a React + Vite + TypeScript installable PWA with the design system, routing, test stack and CI gate, so every later spec adds pages to a working shell.

## User Stories

### Open the app

As a resident, I want to open `clublibertador.com` on my phone and install it on the home screen, so that the club feels like an app.

### Build on a ready shell

As the developer, I want a shell with routing, data fetching, design tokens and tests already wired, so that feature specs only add pages.

## Scope

1. **Scaffold** - the profile's Skeleton steps 1–11 (`.github/stacks/web-react/profile.md`), without Material UI.
2. **App shell** - `AppLayout` (header, mobile bottom navigation, content, footer), `SkipLink`, a placeholder home page and a `NotFound` page, in Spanish.
3. **Routing and data** - React Router data router, TanStack Query client, `src/services/http.ts` (the only `fetch`), runtime settings from `/config.json`.
4. **PWA** - web app manifest, icons and a service worker that caches the app shell only.
5. **CI** - `.github/workflows/web-ci.yml` from the profile's `ci.yml`.

## Out of Scope

- Sign-in, API calls beyond `/config.json`, any feature page (later specs).
- Deploying (spec 06).

## Expected Deliverable

1. `npm run dev` in `apps/web` serves the shell at http://localhost:5173 at mobile and desktop widths, keyboard-navigable, with no console errors.
2. The validation gate in `copilot-instructions.md` passes locally and in `web-ci.yml`.
3. Lighthouse in Chrome reports the app as installable from the production build (`npm run preview`).
