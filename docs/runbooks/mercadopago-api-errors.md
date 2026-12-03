# Alert: mercadopago-api-errors

**Meaning:** five or more calls from club-api to the Mercado Pago API failed or timed out within 15 minutes (metric `club_api.billing.mp_errors`). Members get 503 `payments_unavailable` when subscribing, changing plan, pausing or cancelling, and webhook processing (which re-reads Mercado Pago) is retried by the outbox. Severity: ticket.

**Dashboard:** `club-api (<env>)` → "Mercado Pago API errors and rejected charges", "Mercado Pago webhooks by result"; logs of the billing module by correlation id.

## First checks

1. Mercado Pago status (`https://status.mercadopago.com`) and developer notices.
2. 401/403 in the logs → `MERCADOPAGO_ACCESS_TOKEN` in Key Vault expired, was revoked, or is still the `pending-owner` placeholder; n2a must hold **test** credentials, prod production ones.
3. Timeouts only → network path from Azure Brazil South; check whether other outbound calls (Auth0, Cloudinary) time out too.

## Mitigation

- Outage: wait; requests fail fast with 503 and the outbox retries webhook processing with backoff. Watch [outbox-backlog](outbox-backlog.md).
- Credentials: set the new token (`az keyvault secret set --vault-name <kv> --name mercadopago-access-token --value <token>`) and restart the revision (`az containerapp revision restart`).
- Afterwards, confirm in the admin area that subscriptions created during the incident match Mercado Pago.
