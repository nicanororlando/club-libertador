# modules/secrets

The environment's Key Vault (RBAC, soft delete, purge protection in prod) and its secrets:

- **generated:** `origin-shared-secret` and `credential-signing-key` with their `-previous` values; two slots alternate by calendar quarter (rotation about every 90 days, at the first apply of the quarter), so club-api always accepts the current and the previous value.
- **managed:** values computed by other modules (`mongodb-uri`, `auth0-mgmt-client-secret`).
- **external:** created once with a write-only placeholder; the owner sets the value with `az keyvault secret set` and Terraform never reads or reverts it. Placeholders pass club-api's startup validation (`cloudinary-url` is `cloudinary://pending-owner:pending-owner@pending-owner`, `otel-exporter-otlp-headers` is `X-Pending-Owner=true`, the rest `pending-owner`), so the first revision starts and the integrations answer 503 until the real values exist. `vapid-private-key` must hold the real key before `vapid_public_key` is set in the tfvars (club-api refuses to start with a public key and no matching private key; the env roots enforce the order with `vapid_private_key_in_key_vault`).

`rotation_version` changes with the rotation so the runtime starts a revision that reads the new values.
