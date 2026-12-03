# Club Libertador

A local discount club for Libertador San Martín: members subscribe to a plan, browse the promotions of local businesses and redeem them in the shop with a live credential (a rotating QR code, with two words as a fallback). An installable web app (PWA) with the interface in Spanish (`es-AR`).

| Component | Path | What it is |
|---|---|---|
| web | [apps/web](apps/web/README.md) | React + Vite SPA (PWA) |
| club-api | `services/club-api` | .NET 10 modular monolith (members, billing, catalog, redemption, notifications) on MongoDB |
| automation | `automation` | Playwright UI and API suite per environment, k6 load scripts |
| infra | [infra](infra/README.md) | Terraform: Cloudflare, Azure Container Apps, MongoDB Atlas, Auth0 |

Product decisions, architecture and delivery are in `.agent-os/product/`; the rules each component follows are in `.github/instructions/`; the owner's go-live steps are in [docs/runbooks/go-live-owner-checklist.md](docs/runbooks/go-live-owner-checklist.md).

## Run it locally

Requirements: .NET SDK 10, Node 24 with npm 11, and MongoDB 6 or later as a replica set on `localhost:27017` (the API uses transactions).

```bash
# 1. API on http://localhost:5080 (Development: local sign-in, fake Mercado Pago, images on disk; DEC-010)
cd services/club-api/src/ClubLibertador.Api
dotnet run --launch-profile http

# 2. Web on http://localhost:5173 (proxies /api to the API)
cd apps/web
npm ci
npm run dev
```

No third-party account is needed locally. On its first start the API seeds demo data and five demo accounts (`admin@`, `socio@`, `comercio@`, `premium@` and `nuevo@club.local`); their password is `DevAuth:DemoPassword` in `services/club-api/src/ClubLibertador.Api/appsettings.Development.json`. "Crear cuenta" on `/ingresar` makes a new one.

## Check a change

Each component has a validation gate; the commands are under **Build & Validation** in [.github/copilot-instructions.md](.github/copilot-instructions.md). In short:

```bash
# club-api (from services/club-api; integration tests use the local MongoDB)
MONGO_TEST_URI='mongodb://localhost:27017/?directConnection=true' dotnet test

# web (from apps/web)
npx playwright install chromium      # once
npm run lint && npm run typecheck && npm run format:check && npm test && npm run build && npm run test:e2e

# automation against the local stack (from automation, with the API and the web running)
npm ci && npx playwright install chromium
cp .env.example .env.local            # then set LOCAL_DEMO_PASSWORD
TARGET_ENV=local npx playwright test
```

## After copying the folder

Dependencies and build output are not part of the project and are ignored by git: `node_modules/`, `bin/`, `obj/`, `dist/`, `coverage/`, test reports and Terraform's `.terraform/`. After a fresh copy or clone, `npm ci` (in `apps/web` and `automation`), `dotnet restore` (in `services/club-api`) and `terraform init` (in the `infra` folder you work on) bring them back.
