# prod (DEC-004). No secrets here. Lean start: backend_enabled stays false until go-live; the pipeline passes
# -var backend_enabled=<PROD_BACKEND_ENABLED> (spec 23 flips it).
env                    = "prod"
backend_enabled        = false
host                   = "clublibertador.com"
owner_email            = "nicanororlando@gmail.com"
aspnetcore_environment = "Production"

access = {
  enabled = false
}

budget_usd          = 30
deletion_protection = true
# security.md §3: deleted prod secrets stay recoverable 90 days. Fixed once the vault exists (created at go-live).
key_vault_soft_delete_retention_days = 90
# Go-live tier (spec 23): FLEX keeps daily snapshots for the restore drill (M0 has none). Next step M10 with
# point-in-time restore when the triggers in delivery.md › Progressive scaling fire (plan: docs/runbooks/go-live.md).
atlas_instance_size = "FLEX"
api_min_replicas    = 1
api_max_replicas    = 3
alerts_paused       = false

external_secret_env = {
  MERCADOPAGO_ACCESS_TOKEN   = "mercadopago-access-token"
  MERCADOPAGO_WEBHOOK_SECRET = "mercadopago-webhook-secret"
  CLOUDINARY_URL             = "cloudinary-url"
  VAPID_PRIVATE_KEY          = "vapid-private-key"
  OTEL_EXPORTER_OTLP_HEADERS = "otel-exporter-otlp-headers"
}

# ⚠️ Pending owner (go-live, spec 23): confirm after creating the prod accounts.
auth0_tenant_domain                        = "clublibertador.us.auth0.com"
auth0_custom_domain                        = "auth.clublibertador.com"
auth0_breached_password_detection          = true
auth0_local_app_enabled                    = false
auth0_automation_management_client_enabled = false
grafana_url                                = "https://clublibertador.grafana.net"
otel_exporter_otlp_endpoint                = ""
ghcr_username                              = ""
google_client_id                           = ""
vapid_public_key                           = ""
vapid_private_key_in_key_vault             = false # true only after vapid-private-key is set in Key Vault
vapid_subject                              = "mailto:nicanororlando@gmail.com"
bootstrap_admin_email                      = ""

automation_users = {
  automation = {
    email = "automation@clublibertador.com"
    name  = "Automation"
  }
}
