locals {
  backend_enabled = var.origin_host != ""
  worker_name     = "api-proxy-${var.env}"

  worker_bindings = local.backend_enabled ? [
    { type = "plain_text", name = "ORIGIN_HOST", text = var.origin_host },
    { type = "secret_text", name = "ORIGIN_SECRET", text = var.origin_secret },
  ] : []
}

data "cloudflare_zone" "this" {
  filter = {
    name = var.zone_name
  }
}

# --- Web: Cloudflare Pages (direct upload from the pipeline, no Git integration) ---

resource "cloudflare_pages_project" "web" {
  account_id        = var.account_id
  name              = var.pages_project_name
  production_branch = "main"
}

resource "cloudflare_pages_domain" "web" {
  account_id   = var.account_id
  project_name = cloudflare_pages_project.web.name
  name         = var.host
}

resource "cloudflare_dns_record" "web" {
  zone_id = data.cloudflare_zone.this.zone_id
  name    = var.host
  type    = "CNAME"
  content = cloudflare_pages_project.web.subdomain
  proxied = true
  ttl     = 1
  comment = "web (${var.env}), managed by Terraform"
}

# --- API: the api-proxy Worker on {host}/api/* (404 envelope while the environment's backend is disabled) ---

resource "cloudflare_workers_script" "api_proxy" {
  account_id         = var.account_id
  script_name        = local.worker_name
  content            = file("${path.module}/../../workers/api-proxy/index.js")
  main_module        = "index.js"
  compatibility_date = var.worker_compatibility_date
  bindings           = local.worker_bindings
}

resource "cloudflare_workers_route" "api" {
  zone_id = data.cloudflare_zone.this.zone_id
  pattern = "${var.host}/api/*"
  script  = cloudflare_workers_script.api_proxy.script_name
}

# --- Auth0 custom domain (DNS only: Auth0 terminates TLS) ---

resource "cloudflare_dns_record" "auth0" {
  count = var.auth0_custom_domain == "" ? 0 : 1

  zone_id = data.cloudflare_zone.this.zone_id
  name    = var.auth0_custom_domain
  type    = "CNAME"
  content = var.auth0_cname_target
  proxied = false
  ttl     = 300
  comment = "Auth0 custom domain (${var.env}), managed by Terraform"
}

# --- Access: non-production restriction (email one-time PIN for people, a service token for automation and ZAP) ---

resource "cloudflare_zero_trust_access_identity_provider" "otp" {
  count = var.access.enabled ? 1 : 0

  account_id = var.account_id
  name       = "Email one-time PIN"
  type       = "onetimepin"
  config     = {}
}

resource "cloudflare_zero_trust_access_service_token" "automation" {
  count = var.access.enabled ? 1 : 0

  account_id = var.account_id
  name       = "automation-${var.env}"
  duration   = "8760h"
}

resource "cloudflare_zero_trust_access_policy" "people" {
  count = var.access.enabled ? 1 : 0

  account_id = var.account_id
  name       = "team-${var.env}"
  decision   = "allow"
  include    = [for email in var.access.emails : { email = { email = email } }]
}

resource "cloudflare_zero_trust_access_policy" "automation" {
  count = var.access.enabled ? 1 : 0

  account_id = var.account_id
  name       = "automation-${var.env}"
  decision   = "non_identity"
  include    = [{ service_token = { token_id = cloudflare_zero_trust_access_service_token.automation[0].id } }]
}

resource "cloudflare_zero_trust_access_policy" "bypass" {
  count = var.access.enabled && length(var.access.bypass_paths) > 0 ? 1 : 0

  account_id = var.account_id
  name       = "public-callbacks-${var.env}"
  decision   = "bypass"
  include    = [{ everyone = {} }]
}

resource "cloudflare_zero_trust_access_application" "site" {
  count = var.access.enabled ? 1 : 0

  account_id                      = var.account_id
  name                            = "clublibertador-${var.env}"
  type                            = "self_hosted"
  session_duration                = var.access.session_duration
  allowed_idps                    = [cloudflare_zero_trust_access_identity_provider.otp[0].id]
  auto_redirect_to_identity       = true
  app_launcher_visible            = false
  read_service_tokens_from_header = var.access.service_token_header

  # The custom host plus the project's pages.dev hosts, so the bundle isn't reachable around the gate.
  destinations = [
    { type = "public", uri = var.host },
    { type = "public", uri = cloudflare_pages_project.web.subdomain },
    { type = "public", uri = "*.${cloudflare_pages_project.web.subdomain}" },
  ]

  policies = [
    { id = cloudflare_zero_trust_access_policy.people[0].id, precedence = 1 },
    { id = cloudflare_zero_trust_access_policy.automation[0].id, precedence = 2 },
  ]
}

# Signed server-to-server callbacks (Mercado Pago webhooks) can't pass Access; each path is a more specific
# application that bypasses it. The API still verifies every webhook signature.
resource "cloudflare_zero_trust_access_application" "bypass" {
  for_each = var.access.enabled ? toset(var.access.bypass_paths) : toset([])

  account_id           = var.account_id
  name                 = "clublibertador-${var.env}-bypass-${replace(each.value, "/", "-")}"
  type                 = "self_hosted"
  destinations         = [{ type = "public", uri = "${var.host}/${each.value}" }]
  app_launcher_visible = false

  policies = [
    { id = cloudflare_zero_trust_access_policy.bypass[0].id, precedence = 1 },
  ]
}

check "edge_contract" {
  assert {
    condition     = !var.access.enabled || length(var.access.emails) > 0
    error_message = "Access needs at least one allowed email."
  }

  assert {
    condition     = var.env == "prod" || var.access.enabled
    error_message = "Every non-production environment stays behind Cloudflare Access (hosting.md)."
  }
}
