# Zone-wide settings and rulesets. Each zone has one ruleset per phase, so both environments (subdomains of the same
# zone) share them; this module is applied by infra/bootstrap, never by envs/*.

locals {
  # Cloudflare Free Managed Ruleset (available on the free plan).
  free_managed_ruleset_id = "77454fe2d30c4220b5701f6fdfb893ba"

  settings = {
    ssl                      = "strict"
    always_use_https         = "on"
    min_tls_version          = "1.2"
    tls_1_3                  = "on"
    automatic_https_rewrites = "on"
    opportunistic_encryption = "on"
  }

  noindex_expression = join(" or ", [for host in var.noindex_hosts : "http.host eq \"${host}\""])
}

resource "cloudflare_zone_setting" "this" {
  for_each = local.settings

  zone_id    = var.zone_id
  setting_id = each.key
  value      = each.value
}

resource "cloudflare_zone_setting" "hsts" {
  zone_id    = var.zone_id
  setting_id = "security_header"
  value = {
    strict_transport_security = {
      enabled            = true
      max_age            = var.hsts_max_age
      include_subdomains = true
      preload            = false
      nosniff            = true
    }
  }
}

resource "cloudflare_ruleset" "response_headers" {
  zone_id     = var.zone_id
  name        = "clublibertador response headers"
  description = "noindex on non-production hosts (hosting.md); managed by infra/bootstrap"
  kind        = "zone"
  phase       = "http_response_headers_transform"

  rules = [{
    ref         = "noindex_non_production"
    description = "X-Robots-Tag on non-production hosts"
    expression  = local.noindex_expression
    action      = "rewrite"
    action_parameters = {
      headers = {
        "X-Robots-Tag" = {
          operation = "set"
          value     = "noindex, nofollow"
        }
      }
    }
  }]
}

resource "cloudflare_ruleset" "waf_managed" {
  zone_id     = var.zone_id
  name        = "clublibertador managed WAF"
  description = "Cloudflare Free Managed Ruleset; managed by infra/bootstrap"
  kind        = "zone"
  phase       = "http_request_firewall_managed"

  rules = [{
    ref         = "free_managed_ruleset"
    description = "Execute the Cloudflare Free Managed Ruleset"
    expression  = "true"
    action      = "execute"
    action_parameters = {
      id = local.free_managed_ruleset_id
    }
  }]
}
