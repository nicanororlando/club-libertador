# Technical Spec: Counter Devices and Redemption

## Requirements

### club-api: redemption module, features `Devices` and `Redemptions`

#### Data

Data: see `database-schema.md`.

- Pairing code format: 8 characters from the Crockford base32 alphabet shown as `XXXX-XXXX`, CSPRNG.

#### Device authentication

- Scheme `CounterDevice`: cookie `__Host-cl_device` (`Secure; HttpOnly; SameSite=Strict; Path=/; Max-Age=31536000`) → `tokenHash` lookup; revoked or unknown → 401 `device_not_paired` (and the cookie is cleared). `lastSeenAt` updated at most once per hour.
- Unsafe methods with this scheme require `Origin` equal to `APP_PUBLIC_URL`'s origin (403 `origin_not_allowed` otherwise); prod never trusts n2a (separate origins).
- Policy `CounterDevice` = scheme authenticated and the device's business visible (`IBusinessDirectory.GetVisibleAsync`, spec 13); a hidden business → 403 `business_not_visible`.

#### Routes

Routes: see `api-spec.md`.

#### Redemption flow

1. Token: decode, verify signature with current or previous key (spec 17 codec), check `exp`; words: normalize, find unexpired credentials by `wordsKey` (0 → `credential_invalid` and count a failed attempt for the device and the business; 2 → `ambiguous_code`).
2. **Consume the credential durably, outside any transaction:** `findOneAndUpdate({ publicId: jti, usedAt: null, expiresAt > now }, { usedAt, usedByDeviceId })`; null → `credential_used` or `credential_expired`. Every later failure leaves it used (the member's screen renews it in under 25 s).
3. `IEntitlements` for the member (spec 07); not entitled → `membership_inactive`.
4. `IBusinessDirectory.GetVisiblePromotionAsync(businessId)` (spec 14); none → `no_active_promotion`.
5. One transaction: insert the redemption (snapshots of names and title), any limit claim (spec 21), and `RedemptionRecorded(redemptionId, businessId, promotionId)` in the outbox; a failure aborts only this step.

- **Word guessing limits:** per device 5 failed word attempts in 10 minutes → `device_locked` for 10 minutes; per business 20 failed word attempts in 10 minutes across its devices → words disabled for that business for 10 minutes (`device_locked`, QR still works). Counters use the shared rate limiter (spec 02) with keys `words-fail:device:{id}` and `words-fail:business:{id}`.

- Handlers: `BusinessSuspended` → revoke all devices of the business (`revokedReason: BUSINESS_SUSPENDED`); `MemberDeleted` handled by the erase source (below).
- `IPersonalDataSource` (redemption): export the member's redemptions (business, promotion, date) and, for an owner, their devices; erase anonymizes the member's redemptions (`memberId`, `memberDisplayName` → `deleted`) and revokes the devices of a business they owned.
- Seed contributor: 2 devices per seeded business and 200 redemptions over the last 60 days.

### web

- `/comercio/dispositivos` (`business`): "Vincular un celular" → shows the code large with a 10-minute countdown and the steps; device list with "Desvincular" (confirm). Note: "En iPhone vinculá desde Safari (no desde la app instalada), porque la cámara abre los links en Safari".
- `/mostrador/vincular` (public): code and device name form → on success, `/mostrador`.
- `/mostrador` (`device` access via `GET /devices/me`; 401 → `/mostrador/vincular`): business name, current promotion (or "No tenés una promoción activa"), instructions "Escaneá el QR del socio con la cámara", two-word form (two inputs with autocomplete off, accent-insensitive), "Desvincular este celular". All counter calls use `http.ts` mode `device` (spec 07), so a 401 never triggers an Auth0 redirect.
- `/r/:token` (public route, `device` mode; the page calls `POST /redemptions` once on load, guarded against double submission and React strict-mode double effects): full-screen result:
  - green: large check, member name, promotion title, time, "Listo" → `/mostrador`; vibration `navigator.vibrate(100)` when available;
  - red: icon, the message for the error code (copy table in `src/data/es-AR/redemption.ts`), "Volver" → `/mostrador`; `device_not_paired` → "Este celular no está vinculado a un comercio" and a "Vincular este celular" link.
- The token is removed from the address bar after the call (`history.replaceState`) so it isn't kept in history or shared.
- Words result reuses the same result screens.

### Automation

- `api/redemption.spec.ts` (`@regression @backend`, n2a/local): owner (`dataFactory` business member) creates a pairing code; a fresh API context pairs a device; a `dataFactory` entitled member gets a credential; redeem by token → 201; again → 422 `credential_used`; by words with a new credential → 201; unpaired context → 401; suspended business (admin) → 403.
- `ui/redemption.spec.ts` (`@regression @backend`): device page in a second browser context opens `/r/{token}` → green; reused → red.
- `perf/redemption.js` (k6): 50 devices redeeming fresh credentials, p95 < 300 ms.

## Affected Components

- club-api (redemption module; catalog `IBusinessDirectory` extended with the visible promotion), web (owner devices, counter pages, result screens), automation.

## Existing Pattern Reuse

- Credential codec and store (spec 17), `IEntitlements` (spec 07), `IBusinessDirectory` (spec 13), outbox, rate limiter, seed and personal-data contracts (specs 02, 10, 12).

## Security

- Cites `security.md` › Redemption with a screenshot, Two-word code guessing, A member lends their phone, Stolen or rogue counter device. Abuse cases → mitigations, each tested: unpaired phone scanning a QR → 401 with no member data (DEC-001); stolen device cookie → owner revokes, suspension revokes; pairing code brute force → 5/min per IP, 10-minute single-use codes, 40-bit space; CSRF on redemption from another site → `SameSite=Strict` + `Origin` check; replay of a used QR → single use (atomic update + unique `credentialId`); two devices scanning the same QR at once → one 201, one `credential_used`; device of business A redeeming for business B → the business comes from the device, never from the request; word brute force → per-device lockout.
- Personal data: the green screen shows the member's display name only (no email, no plan details).

## Delivery

- Metrics: `redemptions_total{method,result}`, `device_pairings_total`, `device_word_lockouts_total`; alert on `credential_invalid` spikes per device (possible abuse) and redemption verify p95 > 300 ms (spec 06 rules).

## Open Questions

- iOS: links opened from the Camera app go to Safari, whose cookies are separate from an installed PWA; the pairing note covers it, but confirm on real devices (iOS 17+, Android Chrome, Samsung Internet) during execution and record the result in `web.overview.instructions.md` › Common issues.
