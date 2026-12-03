# Technical Spec: Redemption Insights

## Requirements

### club-api: redemption module, feature `Insights`

Routes: see `api-spec.md`.

- `BusinessAnalytics`: `{ promotion: { id, title, viewCount, status } | null, redemptions: { today, last7Days, last30Days, currentPromotionTotal }, daily: [{ date, count }] (last 30 business days, zero-filled) }`. Views come from `IBusinessDirectory` (catalog, spec 13; extended with the owner's current promotion and `viewCount`).
- `AdminRedemptionResponse`: `{ id, redeemedAt, businessId, businessName, promotionTitle, memberId, memberDisplayName, method }` (admin privacy exception, spec 11).
- Day boundaries from `BusinessTime` (spec 02): `today` = [00:00, 24:00) Buenos Aires converted to UTC. Aggregations use `$match` on the indexes of spec 18 + `$group` by business day (`$dateToString` with `timezone: "America/Argentina/Buenos_Aires"`).
- CSV columns: Fecha (es-AR local), Comercio, Promoción, Socio, Método; values escaped against CSV injection (prefix `'` for cells starting with `=`, `+`, `-`, `@`).

### web

- `/comercio`: analytics section (cards Hoy, 7 días, 30 días, Visitas) and a 30-day bar chart built with CSS (no chart library; accessible table fallback "Ver datos").
- `/admin/canjes`: `DataTable` with date range (two date inputs, default last 7 days), business picker, "Descargar CSV"; dashboard card "Canjes de hoy".

### Automation

- `api/insights.spec.ts` (`@regression @backend`): after a redemption (spec 18 flow) the owner's `today` count increments; admin report filters by business; export returns CSV with the header row. `ui/admin-redemptions.spec.ts` (`@regression @backend`) with axe.

## Affected Components

- club-api (redemption insights, catalog `IBusinessDirectory` extension), web (owner analytics, admin report), automation.

## Existing Pattern Reuse

- Redemption indexes (spec 18), `BusinessTime` (spec 02), `DataTable` and dashboard cards (spec 11).

## Security

- Abuse cases → mitigations, each tested: owner reading another business's numbers → `me` only; CSV formula injection → escaped; huge exports → 10,000-row cap and rate limit; owners never see member identities (analytics are counts only).
