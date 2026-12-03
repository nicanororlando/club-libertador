# Technical Spec: Promotion Discovery

## Requirements

### club-api: catalog module, feature `Discovery`

- **Visible** promotion: the single definition in spec 14's `database-schema.md` (active, not expired, business not suspended, owner's business plan valid now).

Routes: see `api-spec.md`.

- `PromotionSummary`: `{ id, title, description (first 160 chars), imageUrl (w_600), businessId, businessName, categoryId, categoryName, expiresAt }`. `PromotionDetail`: summary + `{ description (full), imageUrl (w_1200), businessAddress, businessPhone, businessHours, viewCount }`.
- Search: normalize `q` (lowercase, strip accents, trim, collapse spaces), `Regex.Escape`, unanchored `$regex` on `searchText` combined with the visibility filter and the feed index of spec 14; queries use the projection of `PromotionSummary` only. Explain plan checked in an integration test (`IXSCAN` on the feed index).
- Detail view count: `updateOne({ publicId }, { $inc: { viewCount: 1 } })` after the read (single atomic write; failures logged, never fail the request). Counted for every view (owner included).
- `Cache-Control: no-store` (member data); ETags not used.

### web

- `/` for members with `subscriber` access (non-entitled → `/planes`, anonymous → landing of spec 08):
  - top: credential shortcut card "Mostrar credencial" (links to `/credencial`, spec 17; hidden until that route exists);
  - search field (debounced 300 ms, `?q=` in the URL), horizontal category chips (`?categoria=`), cards grid (1 column mobile, 2 tablet, 3 desktop) with `GlowPanel`-free `Card`, image `loading="lazy"` with `srcset` (600/1200) except the first two;
  - `useInfiniteQuery` with "Cargar más" (no infinite scroll for accessibility), empty states ("No hay promociones en esta categoría", "No encontramos resultados para …").
- `/promociones/:promotionId` (`subscriber`): image, title, business name, category, description, address (link to Google Maps search), phone (`tel:` link), hours table, "Vence el …", note "Mostrá tu credencial en el comercio" with a button to `/credencial` (spec 17). 404 → "Esta promoción ya no está disponible".
- Copy in `src/data/es-AR/discovery.ts`. Unit tests per state; mocked e2e for filter, search, detail; axe on both pages.

### Performance

- `automation/perf/discovery.js` (k6): feed (random category / query mix) and detail, 200 VUs × 10 min, thresholds p95 < 500 ms, failures < 1% (`delivery.md` › Observability & performance).
- Web: Lighthouse CI budget in `web-ci.yml` for `/` with mocked API (LCP < 2.5 s, CLS < 0.1, INP proxy TBT < 200 ms) on the mobile preset.

### Automation

- `ui/discovery.spec.ts`: listing promotions and the search box are `@smoke @readonly @backend` (GET only, no business writes); opening a promotion detail increments its view count, so it is `@regression @backend` only (never in prod), like filter and search combinations. Uses the automation member (entitled via complimentary access on n2a and prod).

## Affected Components

- club-api (catalog discovery), web (member home, detail page), automation (UI and k6).

## Existing Pattern Reuse

- Promotion collection, indexes and `searchText` from spec 14; `Subscriber` policy from spec 07; categories query from spec 12; paging from spec 02.

## Security

- Cites `security.md` › Scraping and resource abuse. Abuse cases → mitigations, each tested: regex injection / ReDoS via `q` → escaped, length-limited; scraping → `limit` ≤ 50 and the `default` rate limit; a non-entitled member reading promotions → 403; hidden promotion by id → 404.

## Delivery

- Automation prod account needs complimentary access (granted once by an admin in prod at go-live, spec 23 checklist).
- Metrics: `discovery_search_total`, latency per route (dashboard from spec 06).

## External Dependencies

- **@lhci/cli** (dev, web CI): Lighthouse budget · Apache-2.0 · maintained.
