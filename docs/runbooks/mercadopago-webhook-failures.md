# Alert: mercadopago-webhook-failures

**Meaning:** three or more Mercado Pago webhook deliveries to `/api/v1/billing/webhooks/mercadopago` got a non-2xx response within 15 minutes. Subscription changes (activation, payments, cancellations) may not be applied, so members can lose or keep access incorrectly. Severity: page.

**Dashboard:** `club-api (<env>)` → "Requests per second" by status; Grafana Explore logs filtered by the webhook route.

## First checks

1. Status codes: 401/403 → signature verification failing (wrong or rotated `MERCADOPAGO_WEBHOOK_SECRET` in Key Vault, or n2a's Cloudflare Access bypass for the webhook path missing); 5xx → processing failure (logs by correlation id, Mercado Pago API reachability).
2. Mercado Pago dashboard → Webhooks → recent deliveries and their responses.
3. Was the secret changed recently? The Key Vault value (`mercadopago-webhook-secret`) must match the one in the Mercado Pago application; after changing it, restart the revision (`az containerapp revision restart`) or wait for the next deploy.

## Mitigation

- Fix the secret or the code; Mercado Pago retries deliveries, and the billing reconciliation job (spec 09) re-reads subscription state from the API.
- After the fix, confirm the affected subscriptions in the admin area match Mercado Pago.
