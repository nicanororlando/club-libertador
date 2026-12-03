# Technical Spec: Preferences and Push Notifications

## Requirements

### Architecture

- New module **`notifications`** (owns `pushSubscriptions`, `notificationLog`). Sending reacts to catalog's `PromotionPublished`, and audiences come from members; putting this in members would create a members ↔ catalog cycle (catalog already depends on members, spec 13). Allowed dependencies: notifications → members (public), notifications → catalog (public: `PromotionPublished` and `IBusinessDirectory`). Recorded in `architecture.md` and DEC-008; the module folder and boundary test exist since spec 02.

### club-api: members module, feature `Preferences`

- `members.preferences`: see `database-schema.md`; defaults `SYSTEM`, `NORMAL`, `[]`, `false`; `favoriteCategoryIds` ≤ 10, not validated cross-module (unknown ids are ignored by consumers).
- `Members.Public.IMemberAudience.FindNotifiableAsync(categoryId, afterMemberId?, batchSize)` → members entitled now (the spec 07 rule expressed as a query) with that favorite and notifications on, paged by `publicId`.

Routes: see `api-spec.md`.

### club-api: notifications module

- `pushSubscriptions`, `notificationLog`: see `database-schema.md`.
- `GET /api/v1/push/public-key` registered in `AnonymousEndpoints.cs` (spec 02): reason "VAPID public key, not secret".

Routes: see `api-spec.md`.

- `PromotionPublished` handler: page through `IMemberAudience`, skip members already in `notificationLog` for today (unique insert decides), send Web Push (VAPID, TTL 12 h, urgency normal) with payload `{ title: "{businessName} publicó una promoción", body: promotion title, url: "/promociones/{id}" }` (business name and title from `IBusinessDirectory`); 404/410 from the push service delete the subscription; other failures increment `failures` (delete after 5). Sending is throttled to 50 per second and runs in the outbox dispatcher's background, never in a request.
- `IPersonalDataSource` (notifications): export subscriptions (endpoint host only); erase deletes them.

### web

- Preferences provider: reads `GET /preferences`, caches theme and text size in `localStorage` (`clublibertador.ui`, non-sensitive) for the first paint, applies `data-theme` and a root font-size class.
- Dark theme: add a dark variant of the color tokens to `design-system.md`, `tokens.ts` and `theme.css` (contrast-checked pairs, parity test); large text scales the root font size to 112.5%.
- `/cuenta` › Preferencias: theme (Sistema, Claro, Oscuro), text size, favorite categories (chips multi-select), "Avisarme de nuevas promociones" (requests Notification permission only on this toggle; on iOS outside an installed PWA shows "Instalá la app para recibir avisos").
- Service worker: switch `vite-plugin-pwa` to `injectManifest` with a custom `src/sw.ts` that keeps the precache rules of spec 01 and handles `push` (show notification, icon) and `notificationclick` (focus or open `url`).
- Feed chips (spec 15): favorites first, in the member's order.

### Automation

- `api/preferences.spec.ts` (`@regression @backend`): save and read preferences; 11 favorites → 400. `ui/preferences.spec.ts` (`@regression @backend`): dark theme applies, axe in both themes. Push delivery is covered by integration tests with a stub push client (real push services aren't automatable).

## Affected Components

- club-api (members preferences, new notifications module), web (preferences, theme, service worker), design system, automation.

## Existing Pattern Reuse

- `PromotionPublished` (spec 14), outbox and personal-data contracts (specs 02, 10), categories query (spec 12).

## Security

- Abuse cases → mitigations, each tested: registering a push endpoint for another member → upsert reassigns to the caller only, no listing of others' endpoints; SSRF through `endpoint` → https only, host allowlist of known push services (`fcm.googleapis.com`, `updates.push.services.mozilla.com`, `*.push.apple.com`, `*.notify.windows.com`); notification spam → one per member per day; payload without personal data.

## Delivery

- Secrets: `VAPID_PUBLIC_KEY` (variable), `VAPID_PRIVATE_KEY` (secret), `VAPID_SUBJECT` (`mailto:nicanororlando@gmail.com`), generated per environment; added to `delivery.md`.
- CSP: no change (push goes through the service worker).

## External Dependencies

- **WebPush** (web-push-libs/web-push-csharp): VAPID and payload encryption · MPL-2.0 · maintained.

## Open Questions

- The dark palette needs the owner's approval (design-system ladder: ask when a value isn't resolvable).
