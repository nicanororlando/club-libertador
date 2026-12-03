# web

The Club Libertador web app: a React + Vite + TypeScript installable PWA. Copy is in Spanish (`es-AR`).

Requirements: Node 24 (`.nvmrc`) and npm 11.

```bash
npm install                    # .npmrc pins the public registry and includes optional native packages
npm run dev                    # http://localhost:5173, /api proxied to http://localhost:5080
npm run dev:mock               # same, with the MSW browser worker (mock-public/, never in dist/) answering the API
npx playwright install chromium   # once, before the e2e tests
npm run gen:api                # regenerate src/services/api-schema.generated.ts from services/club-api/openapi/v1.json
npm run lint && npm run typecheck && npm run format:check && npm test && npm run build && npm run test:e2e
npm run check:bundle           # after a build: Auth0 and the local identity provider must stay out of the entry chunk (CI runs it)
```

- Runtime settings come from `public/config.json`, overwritten per environment at deploy time; the build is the same everywhere. `launchMode` is `LIVE` or `PRELAUNCH` (only the landing and the legal pages, no `/api` calls). With empty `auth0Domain`/`auth0ClientId`/`auth0Audience` the app runs signed out and `Ingresar` says sign-in isn't configured. The Auth0 SDK is downloaded only in `LIVE` mode with sign-in configured.
- `identityProvider` is `auth0` (the default when missing) or `local`. The committed `public/config.json` is the local one: `local` signs in against the API's local identity provider (DEC-010, `DevAuth:Enabled` in Development) on the `/ingresar` page, with the demo accounts of the local seed (for example `admin@club.local`, password `DevAuth:DemoPassword`). Deployed environments always write their own `config.json` (Auth0).
- `gen:api` runs `openapi-typescript` through `npx` (pinned) because it needs the TypeScript 5 compiler API, which the project's TypeScript 7 doesn't provide. Types for endpoints not yet in the contract are written by hand in `src/services/api-types.ts`.
- Response headers (CSP and the security baseline) are in `public/_headers`; `npm run preview` applies them too.
- PWA icons are generated from `public/logo.svg` with `npm run icons`.

Conventions, layout, and commands: `.github/instructions/web.overview.instructions.md`.
