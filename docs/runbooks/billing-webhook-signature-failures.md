# Alert: billing-webhook-signature-failures

**Meaning:** three or more Mercado Pago webhook notifications within 15 minutes failed the `x-signature` check (metric `club_api.billing.webhooks{result="invalid_signature"}`, answered 401). Either `MERCADOPAGO_WEBHOOK_SECRET` doesn't match the secret of the Mercado Pago application, or someone is posting forged notifications. With a wrong secret, no subscription change is applied. Severity: ticket; when real deliveries fail, [mercadopago-webhook-failures](mercadopago-webhook-failures.md) pages as well.

**Dashboard:** `club-api (<env>)` → "Mercado Pago webhooks by result"; Cloudflare → Security → Events for the webhook path (source IPs).

## First checks

1. Mercado Pago → Your integrations → the application → Webhooks: do the recent deliveries show 401? Yes → the secret mismatch; no (only unknown sources) → forged requests.
2. Was the secret regenerated in Mercado Pago, or the Key Vault value changed? `az keyvault secret show --vault-name <kv> --name mercadopago-webhook-secret --query attributes.updated`.
3. n2a uses **test** credentials and its own secret; prod uses production ones. A prod secret in n2a (or the reverse) fails every signature.

## Mitigation

- Mismatch: copy the application's secret to Key Vault (`az keyvault secret set --vault-name <kv> --name mercadopago-webhook-secret --value <secret>`), then `az containerapp revision restart`. Mercado Pago retries deliveries; the billing reconciliation re-reads subscription state.
- Forged requests: nothing is applied without a valid signature (the handler re-reads Mercado Pago anyway). Persistent floods → a Cloudflare WAF rate-limiting rule on the path; record it in `decisions.md`.
