locals {
  app_url  = "https://${var.host}"
  audience = "${local.app_url}/api"

  custom_domain_enabled = var.custom_domain != ""
  google_enabled        = var.google_client_id != ""
  email_provider        = var.email_provider != null

  web_callbacks   = ["${local.app_url}/callback"]
  web_logout_urls = [local.app_url, "${local.app_url}/", "${local.app_url}/cuenta/eliminada"]
  web_origins     = [local.app_url]

  local_callbacks   = [for origin in var.local_origins : "${origin}/callback"]
  local_logout_urls = flatten([for origin in var.local_origins : [origin, "${origin}/", "${origin}/cuenta/eliminada"]])

  spa_clients = merge(
    { web = auth0_client.web.client_id },
    var.local_app_enabled ? { web_local = auth0_client.web_local[0].client_id } : {},
  )

  refresh_token = {
    rotation_type       = "rotating"
    expiration_type     = "expiring"
    token_lifetime      = 2592000 # 30 days absolute
    idle_token_lifetime = 604800  # 7 days idle
    leeway              = 0
  }
}

# --- Tenant, Universal Login (Spanish), branding ---

resource "auth0_tenant" "this" {
  friendly_name           = "Club Libertador${var.env == "prod" ? "" : " (${var.env})"}"
  picture_url             = var.logo_url
  support_email           = var.support_email
  enabled_locales         = ["es"]
  default_redirection_uri = "${local.app_url}/"
  session_lifetime        = 720 # hours: 30 days
  idle_session_lifetime   = 168 # hours: 7 days
}

resource "auth0_prompt" "this" {
  universal_login_experience = "new"
  identifier_first           = false
}

resource "auth0_branding" "this" {
  logo_url = var.logo_url

  colors {
    primary         = var.brand_colors.primary
    page_background = var.brand_colors.page_background
  }
}

# --- Attack protection and MFA (the club-claims Action enables MFA for admins only) ---

resource "auth0_attack_protection" "this" {
  brute_force_protection {
    enabled      = true
    max_attempts = 10
    mode         = "count_per_identifier_and_ip"
    shields      = ["block", "user_notification"]
  }

  suspicious_ip_throttling {
    enabled = true
    shields = ["admin_notification", "block"]
  }

  breached_password_detection {
    enabled                      = var.breached_password_detection
    method                       = "standard"
    shields                      = ["block", "user_notification"]
    admin_notification_frequency = ["daily"]
  }
}

resource "auth0_guardian" "this" {
  policy        = "never"
  otp           = true
  recovery_code = true
  email         = local.email_provider
}

# --- API ---

resource "auth0_resource_server" "api" {
  name                                            = "club-api (${var.env})"
  identifier                                      = local.audience
  signing_alg                                     = "RS256"
  token_lifetime                                  = 600
  token_lifetime_for_web                          = 600
  allow_offline_access                            = true
  skip_consent_for_verifiable_first_party_clients = true

  lifecycle {
    postcondition {
      condition     = self.signing_alg == "RS256"
      error_message = "club-api accepts RS256 tokens only."
    }
  }
}

# --- Applications ---

resource "auth0_client" "web" {
  name                = "web (${var.env})"
  description         = "Club Libertador SPA on ${var.host}"
  app_type            = "spa"
  logo_uri            = var.logo_url
  oidc_conformant     = true
  cross_origin_auth   = false
  grant_types         = ["authorization_code", "refresh_token"]
  callbacks           = local.web_callbacks
  allowed_logout_urls = local.web_logout_urls
  web_origins         = local.web_origins
  allowed_origins     = local.web_origins

  jwt_configuration {
    alg = "RS256"
  }

  refresh_token {
    rotation_type                = local.refresh_token.rotation_type
    expiration_type              = local.refresh_token.expiration_type
    token_lifetime               = local.refresh_token.token_lifetime
    idle_token_lifetime          = local.refresh_token.idle_token_lifetime
    infinite_token_lifetime      = false
    infinite_idle_token_lifetime = false
    leeway                       = local.refresh_token.leeway
  }

  lifecycle {
    postcondition {
      condition     = self.refresh_token[0].rotation_type == "rotating" && self.jwt_configuration[0].alg == "RS256"
      error_message = "The SPA needs refresh-token rotation and RS256."
    }
  }
}

# Local development against the n2a tenant (synthetic users only); the only client with http:// URLs.
resource "auth0_client" "web_local" {
  count = var.local_app_enabled ? 1 : 0

  name                = "web-local (${var.env})"
  description         = "Local development (vite dev server)"
  app_type            = "spa"
  oidc_conformant     = true
  cross_origin_auth   = false
  grant_types         = ["authorization_code", "refresh_token"]
  callbacks           = local.local_callbacks
  allowed_logout_urls = local.local_logout_urls
  web_origins         = var.local_origins
  allowed_origins     = var.local_origins

  jwt_configuration {
    alg = "RS256"
  }

  refresh_token {
    rotation_type                = local.refresh_token.rotation_type
    expiration_type              = local.refresh_token.expiration_type
    token_lifetime               = local.refresh_token.token_lifetime
    idle_token_lifetime          = local.refresh_token.idle_token_lifetime
    infinite_token_lifetime      = false
    infinite_idle_token_lifetime = false
    leeway                       = local.refresh_token.leeway
  }
}

resource "auth0_client_credentials" "spa" {
  for_each = local.spa_clients

  client_id             = each.value
  authentication_method = "none"
}

resource "auth0_client" "management" {
  name        = "club-api-management (${var.env})"
  description = "club-api: verification emails, admin flag, account deletion"
  app_type    = "non_interactive"
  grant_types = ["client_credentials"]

  jwt_configuration {
    alg = "RS256"
  }
}

resource "auth0_client_credentials" "management" {
  client_id             = auth0_client.management.client_id
  authentication_method = "client_secret_post"
}

resource "auth0_client_grant" "management" {
  client_id = auth0_client.management.client_id
  audience  = "https://${var.tenant_domain}/api/v2/"
  scopes    = ["read:users", "update:users", "delete:users"]
}

# Automation's throwaway test users (n2a only; AUTOMATION_AUTH0_MGMT_CLIENT_ID / _SECRET).
resource "auth0_client" "automation_management" {
  count = var.automation_management_client_enabled ? 1 : 0

  name        = "automation-management (${var.env})"
  description = "Automation: creates and deletes synthetic test users"
  app_type    = "non_interactive"
  grant_types = ["client_credentials"]

  jwt_configuration {
    alg = "RS256"
  }
}

resource "auth0_client_credentials" "automation_management" {
  count = var.automation_management_client_enabled ? 1 : 0

  client_id             = auth0_client.automation_management[0].client_id
  authentication_method = "client_secret_post"
}

resource "auth0_client_grant" "automation_management" {
  count = var.automation_management_client_enabled ? 1 : 0

  client_id = auth0_client.automation_management[0].client_id
  audience  = "https://${var.tenant_domain}/api/v2/"
  scopes    = ["read:users", "create:users", "update:users", "delete:users"]
}

check "auth0_urls" {
  assert {
    condition = alltrue([
      for url in concat(local.web_callbacks, local.web_logout_urls, local.web_origins) : startswith(url, "https://")
    ])
    error_message = "Every callback, logout URL and origin of the web app is HTTPS (only web-local may use http://localhost)."
  }

  assert {
    condition = alltrue([
      for url in concat(local.local_callbacks, local.local_logout_urls) : startswith(url, "http://localhost:")
    ])
    error_message = "web-local URLs must be http://localhost:<port>."
  }
}
