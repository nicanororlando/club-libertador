# modules/edge

Cloudflare resources of one environment: the Pages project and its custom domain and DNS record, the `api-proxy-<env>` Worker on `<host>/api/*` (source `infra/workers/api-proxy/index.js`), the Auth0 custom-domain CNAME, and, when `access.enabled` (n2a), Cloudflare Access: email one-time PIN for the listed emails, a service token for automation and ZAP read from the single header `access.service_token_header`, and bypass applications for signed callbacks (Mercado Pago webhooks).

With `origin_host = ""` (backend disabled) the Worker has no bindings and answers `/api/*` with a 404 error envelope.

Inputs and outputs: `variables.tf`, `outputs.tf`. Zone-wide settings are in `modules/zone` (applied by `infra/bootstrap`).
