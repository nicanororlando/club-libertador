# n2a: integration environment (DEC-004). No secrets here.
env                    = "n2a"
backend_enabled        = true
host                   = "n2a.clublibertador.com"
owner_email            = "nicanororlando@gmail.com"
aspnetcore_environment = "N2a"

access = {
  enabled              = true
  emails               = ["nicanororlando@gmail.com"]
  session_duration     = "24h"
  service_token_header = "X-Edge-Access-Token"
  # Mercado Pago (test) webhooks can't pass Access; the API verifies their signatures.
  bypass_paths = ["api/v1/billing/webhooks/mercadopago"]
}

budget_usd          = 10
deletion_protection = false
atlas_instance_size = "M0"
api_min_replicas    = 0
api_max_replicas    = 3
alerts_paused       = true

external_secret_env = {
  MERCADOPAGO_ACCESS_TOKEN   = "mercadopago-access-token"
  MERCADOPAGO_WEBHOOK_SECRET = "mercadopago-webhook-secret"
  CLOUDINARY_URL             = "cloudinary-url"
  VAPID_PRIVATE_KEY          = "vapid-private-key"
  OTEL_EXPORTER_OTLP_HEADERS = "otel-exporter-otlp-headers"
}

# ⚠️ Pending owner: confirm after creating the accounts (docs/runbooks/go-live-owner-checklist.md).
auth0_tenant_domain                        = "clublibertador-n2a.us.auth0.com"
auth0_custom_domain                        = "auth.n2a.clublibertador.com"
auth0_breached_password_detection          = false
auth0_local_app_enabled                    = true
auth0_automation_management_client_enabled = true
grafana_url                                = "https://clublibertador.grafana.net"
otel_exporter_otlp_endpoint                = ""
ghcr_username                              = ""
google_client_id                           = ""
vapid_public_key                           = ""
vapid_private_key_in_key_vault             = false # true only after vapid-private-key is set in Key Vault
vapid_subject                              = "mailto:nicanororlando@gmail.com"
bootstrap_admin_email                      = "nicanororlando@gmail.com"

automation_users = {
  automation = {
    email = "automation@clublibertador.com"
    name  = "Automation"
  }
  automation-admin = {
    email = "automation-admin@clublibertador.com"
    name  = "Automation Admin"
  }
}
