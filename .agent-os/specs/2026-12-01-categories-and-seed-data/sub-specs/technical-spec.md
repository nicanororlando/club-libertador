# Technical Spec: Categories and Seed Data

## Requirements

### club-api (catalog module, feature `Categories`)

- Collection `categories` and the seed marker `seedRuns`: see `database-schema.md`.
- Defaults inserted only when the collection is empty (`ReferenceDataSeeder`, spec 08): Supermercados, Restaurantes, Indumentaria, Salud, Servicios, Ferreterías, Belleza, Tecnología, Educación, Entretenimiento (sortOrder 10, 20, …).
- Category rename or reorder also rewrites the denormalized `business.categoryName` of promotions (spec 14) in the same transaction once that collection exists; the category's `version` is incremented so a concurrent business create/update conflicts and retries (`IMongoUnitOfWork`).
- Deleting a category checks `businesses.categoryId` (same module; the collection and its index arrive with spec 13, so before that nothing is in use) and answers 409 `category_in_use`.

Routes: see `api-spec.md`.

### Seed (`Infrastructure/Seed`)

- `ISeedContributor` (`Order`, `SeedAsync(SeedContext)`) implemented per module; `SeedContext` exposes a fixed-seed `Random`, the clock and ids created by earlier contributors (by key). Contributors added later: catalog businesses/promotions (13, 14), redemption records (18).
- `POST /api/v1/admin/seed` (`Admin`): runs contributors in order under a job lock; idempotent (each contributor checks a `seedRuns` marker per contributor and version). Mapped **only** when `ASPNETCORE_ENVIRONMENT` is `Development` or `N2a`; otherwise the route doesn't exist (404). Responds 200 `{ contributors: [{ name, created }] }`.
- This spec's contributors: members (30 synthetic members with `authSubject = "seed|{n}"`, varied plans/statuses/complimentary access; they can't sign in) and categories (defaults).
- Synthetic names and emails only (`@example.com`), deterministic.

### web

- `/admin/categorias` (`admin`): `DataTable` (spec 11) with name and order, create/edit dialog, move up/down buttons (updates `sortOrder`), delete with confirm; 409 `category_in_use` → "La categoría tiene comercios asignados".
- Admin navigation adds "Categorías"; `src/services/categories.ts` with query key `['catalog','categories']` (used by specs 13, 15).

### Automation

- `api/categories.spec.ts` (`@smoke @readonly @backend`): authenticated list has ≥ 1 category. `@regression` (admin): create, rename, delete an `auto-` category.

## Affected Components

- club-api (catalog module, seed infrastructure), web (admin categories), automation.

## Existing Pattern Reuse

- `ReferenceDataSeeder` (spec 08), `DataTable` and admin layout (spec 11), unit of work (spec 02). The seed contributor is a new recurring pattern used by specs 13, 14, 18.

## Delivery

- `ASPNETCORE_ENVIRONMENT` values per environment: local `Development`, n2a `N2a`, prod `Production` (added to `delivery.md`; set in the `runtime` Terraform module).

## Instruction Impact

### After implementation

- `club-api.overview.instructions.md`: the seed contributor pattern and the environment names.
