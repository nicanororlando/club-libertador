# Edge rules with a mocked provider: the Worker gets the origin only when a backend exists; Access only off prod.
mock_provider "cloudflare" {}

variables {
  account_id         = "0123456789abcdef0123456789abcdef"
  pages_project_name = "clublibertador-test"
}

run "backend_disabled_worker_answers_404" {
  command = plan

  variables {
    env    = "prod"
    host   = "clublibertador.com"
    access = { enabled = false }
  }

  assert {
    condition     = length(cloudflare_workers_script.api_proxy.bindings) == 0
    error_message = "Without a backend the Worker has no origin binding (404 envelope)."
  }

  assert {
    condition     = cloudflare_workers_route.api.pattern == "clublibertador.com/api/*"
    error_message = "The Worker owns /api/* on the host."
  }

  assert {
    condition     = length(cloudflare_zero_trust_access_application.site) == 0 && length(cloudflare_dns_record.auth0) == 0
    error_message = "prod has no Access and no Auth0 CNAME without a custom domain."
  }
}

run "backend_enabled_behind_access" {
  command = plan

  variables {
    env                 = "n2a"
    host                = "n2a.clublibertador.com"
    origin_host         = "club-api-n2a.example.brazilsouth.azurecontainerapps.io"
    origin_secret       = "test-origin-secret"
    auth0_custom_domain = "auth.n2a.clublibertador.com"
    auth0_cname_target  = "tenant-cd.edge.tenants.auth0.com"
    access = {
      enabled      = true
      emails       = ["owner@example.com"]
      bypass_paths = ["api/v1/billing/webhooks/mercadopago"]
    }
  }

  assert {
    condition     = length(cloudflare_workers_script.api_proxy.bindings) == 2 && contains([for b in cloudflare_workers_script.api_proxy.bindings : b.type], "secret_text")
    error_message = "The Worker gets the origin host and the origin secret as a secret binding."
  }

  assert {
    condition     = cloudflare_zero_trust_access_application.site[0].read_service_tokens_from_header == "X-Edge-Access-Token"
    error_message = "Automation sends one header (EDGE_ACCESS_HEADER)."
  }

  assert {
    condition     = length(cloudflare_zero_trust_access_application.bypass) == 1
    error_message = "Signed webhooks bypass Access."
  }

  assert {
    condition     = cloudflare_dns_record.auth0[0].proxied == false
    error_message = "The Auth0 custom domain is DNS only."
  }
}

run "non_production_without_access_is_flagged" {
  command = plan

  variables {
    env    = "n2a"
    host   = "n2a.clublibertador.com"
    access = { enabled = false }
  }

  expect_failures = [check.edge_contract]
}
