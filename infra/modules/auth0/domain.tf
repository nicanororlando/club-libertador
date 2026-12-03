# Custom domain (auth.{host}): first-party cookies for silent authentication, and the issuer club-api validates.
# Auth0 issues the certificate once the CNAME (created by the edge module) resolves.

resource "auth0_custom_domain" "this" {
  count = local.custom_domain_enabled ? 1 : 0

  domain = var.custom_domain
  type   = "auth0_managed_certs"
}

resource "terraform_data" "custom_domain_dns" {
  count = local.custom_domain_enabled ? 1 : 0

  input = var.custom_domain_dns_record_id
}

resource "auth0_custom_domain_verification" "this" {
  count = local.custom_domain_enabled ? 1 : 0

  custom_domain_id = auth0_custom_domain.this[0].id

  timeouts {
    create = "15m"
  }

  depends_on = [terraform_data.custom_domain_dns]
}
