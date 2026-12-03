# Technical Spec: Promotion Publishing

## Requirements

### club-api: catalog module, feature `Promotions`

Data: see `database-schema.md`.

- Concurrency ("touch the parent"): every promotion write runs in a transaction that first does `updateOne({ publicId: businessId, status: ACTIVE }, { $inc: { version: 1 } })`; 0 matched → 409 `business_suspended`. Business edits (spec 13), suspension (spec 16), owner-entitlement changes (spec 13) and category rename (spec 12) rewrite `business.*` on the promotion in their own transaction.
- Create when the existing `ACTIVE` promotion is past `expiresAt`: it becomes `ENDED` in the same transaction. A daily job (00:10 business time, job lock) ends every `ACTIVE` promotion past `expiresAt`. Delete sets `DELETED` and removes the image.
- Publishes `PromotionPublished(promotionId, businessId, categoryId)` on create (used by spec 20).
- `IBusinessDirectory` (spec 13) gains `GetVisiblePromotionAsync(businessId)` → `{ promotionId, title, expiresAt }?` using the visibility definition in `database-schema.md` (used by spec 18).

Routes: see `api-spec.md`.

### Images (`Infrastructure/Images`)

- `IImageStorage` with `CloudinaryImageStorage` (when `CLOUDINARY_URL` is set) and `LocalImageStorage` (Development only).
- `UploadTicket` (Cloudinary): `{ uploadUrl: "https://api.cloudinary.com/v1_1/{cloud}/image/upload", fields: { api_key, timestamp, public_id: "clublibertador/{env}/promotions/{promotionId}-{nonce}", signature, allowed_formats: "jpg,png,webp" }, expiresAt (10 min) }`; the signature covers `public_id`, `timestamp` and `allowed_formats`.
- Confirm: the `storageId` must equal the ticket's `public_id` issued to this business (`imageUploads`, single use); the API reads the resource from the Cloudinary Admin API and requires format jpg/png/webp, bytes ≤ 5 MB, width ≥ 800, aspect ratio 16:9 ± 2%; otherwise deletes it and answers 400 `invalid_image`. On success the previous image is deleted.
- Delivery URLs use `f_auto,q_auto` with widths 600 (cards) and 1200 (detail).
- Local: ticket `uploadUrl` = `/api/v1/dev/uploads/{storageId}` (Development only, policy `Business`, **`POST` multipart** like Cloudinary, field `file`, request size limit raised to 6 MB for this route only, magic-bytes check for JPEG/PNG/WebP; errors 400 `invalid_image`, 404 unknown ticket, 413 too large), files served at `/uploads/**` in Development. The web upload code is identical for both storages. As built (DEC-010 brief §4): `Media:Mode = Local`, `uploadUrl` = `/api/dev/media/upload` (the storage id travels as the `public_id` field, like Cloudinary), files at `/api/dev/media/{storageId}`, unknown or expired ticket → 404 `upload_ticket_not_found`.

### Data

- Seed contributor: one active promotion for 6 of the 8 seeded businesses with bundled sample images (local) or seeded Cloudinary ids (n2a: uploaded once by the seed).
- `IPersonalDataSource` (catalog) extended: export the promotion; erase deletes promotion and image.

### web

- `/comercio/promocion` (`business`): empty state → form (title, description with counter, expiry date picker limited to one year), image picker with `react-easy-crop` at 16:9, preview of the member card; publish, edit, delete with confirm; suspended business → read-only with banner.
- Upload flow in `src/services/promotions.ts`: request ticket → `POST` multipart directly to `uploadUrl` with progress → confirm. CSP adds `https://api.cloudinary.com` to `connect-src`.

### Automation

- `api/promotion.spec.ts` (`@regression @backend`): create, second create → 409, edit, delete; upload a fixture JPEG through the real ticket on n2a; a PNG with a wrong ratio → 400. `ui/promotion-publish.spec.ts` (`@regression @backend`).

## Affected Components

- club-api (catalog promotions, images), web (promotion page), automation.

## Existing Pattern Reuse

- Business transaction and "touch the parent" from spec 13; seed and personal-data contracts from specs 10 and 12.

## Security

- Cites `security.md` › Malicious image upload and DEC-005's accepted risk (no malware scan). Abuse cases → mitigations, each tested: confirm someone else's `storageId` → 400; replayed ticket → single use; wrong type disguised as image → Cloudinary format check; oversized → 400 and deleted; promotion for another business → `me` routes only; two concurrent creates → one succeeds (unique index), the other 409.

## Delivery

- Secret `CLOUDINARY_URL` (already in `delivery.md`); Cloudinary folders per environment.

## External Dependencies

- **CloudinaryDotNet**: signatures and Admin API · MIT · maintained.
- **react-easy-crop**: client-side crop · MIT · maintained.
