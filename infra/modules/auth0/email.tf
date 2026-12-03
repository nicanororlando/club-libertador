# Optional custom email provider: Auth0's built-in sender is for testing only (delivery.md › Prod go-live) and
# custom templates need one. Without it, verification and passwordless emails use Auth0's defaults.

resource "auth0_email_provider" "this" {
  count = local.email_provider ? 1 : 0

  name                 = var.email_provider.name
  enabled              = true
  default_from_address = var.email_provider.default_from_address

  credentials {
    api_key = var.email_provider_api_key
    domain  = var.email_provider.domain
    region  = var.email_provider.region
  }

  lifecycle {
    # The key comes from AUTH0_EMAIL_PROVIDER_API_KEY only where it's available (apply jobs); PR plans don't see it.
    ignore_changes = [credentials[0].api_key]
  }
}

resource "auth0_email_template" "verify_email" {
  count = local.email_provider ? 1 : 0

  template                = "verify_email"
  enabled                 = true
  from                    = "Club Libertador <${var.email_provider.default_from_address}>"
  subject                 = "Verificá tu email en Club Libertador"
  syntax                  = "liquid"
  body                    = file("${path.module}/templates/verify-email.html")
  result_url              = "${local.app_url}/verificar-email"
  url_lifetime_in_seconds = 432000

  depends_on = [auth0_email_provider.this]
}

resource "auth0_email_template" "reset_email" {
  count = local.email_provider ? 1 : 0

  template                = "reset_email"
  enabled                 = true
  from                    = "Club Libertador <${var.email_provider.default_from_address}>"
  subject                 = "Cambiá tu contraseña de Club Libertador"
  syntax                  = "liquid"
  body                    = file("${path.module}/templates/reset-email.html")
  result_url              = "${local.app_url}/"
  url_lifetime_in_seconds = 3600

  depends_on = [auth0_email_provider.this]
}
