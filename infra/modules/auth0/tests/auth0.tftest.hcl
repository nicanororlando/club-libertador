# Auth0 tenant rules with a mocked provider (spec 07 task 1.1): HTTPS callbacks except web-local, RS256 only,
# refresh-token rotation, the claims club-api reads, Google only with credentials.
mock_provider "auth0" {}
mock_provider "random" {}

variables {
  env           = "n2a"
  host          = "n2a.clublibertador.com"
  tenant_domain = "clublibertador-n2a.us.auth0.com"
  custom_domain = "auth.n2a.clublibertador.com"
  support_email = "owner@example.com"
  logo_url      = "https://n2a.clublibertador.com/pwa-192x192.png"
}

run "secure_defaults" {
  command = plan

  variables {
    local_app_enabled = true
  }

  assert {
    condition     = auth0_resource_server.api.signing_alg == "RS256" && auth0_resource_server.api.identifier == "https://n2a.clublibertador.com/api"
    error_message = "The API signs RS256 tokens for https://<host>/api."
  }

  assert {
    condition     = alltrue([for url in concat(auth0_client.web.callbacks, auth0_client.web.allowed_logout_urls, auth0_client.web.web_origins) : startswith(url, "https://")])
    error_message = "The web app only has HTTPS URLs."
  }

  assert {
    condition     = alltrue([for url in auth0_client.web_local[0].callbacks : startswith(url, "http://localhost:")])
    error_message = "web-local only allows localhost."
  }

  assert {
    condition     = auth0_client.web.refresh_token[0].rotation_type == "rotating" && auth0_client.web.jwt_configuration[0].alg == "RS256"
    error_message = "Refresh-token rotation and RS256 on the SPA."
  }

  assert {
    condition = alltrue([
      for claim in ["email", "email_verified", "name", "mfa"] :
      strcontains(auth0_action.club_claims.code, "$${NAMESPACE}${claim}")
    ]) && strcontains(auth0_action.club_claims.code, "https://clublibertador.com/")
    error_message = "club-claims sets the claims club-api reads (ClubClaims)."
  }

  assert {
    condition     = strcontains(auth0_action.club_claims.code, "api.multifactor.enable")
    error_message = "club-claims requires MFA for admins."
  }

  assert {
    condition     = length(auth0_connection.google) == 0 && auth0_connection.database.name == "Username-Password-Authentication"
    error_message = "Email + password always; Google stays out without credentials."
  }

  assert {
    condition     = contains(auth0_tenant.this.enabled_locales, "es") && length(auth0_tenant.this.enabled_locales) == 1
    error_message = "Universal Login is in Spanish."
  }
}

run "google_with_credentials" {
  command = plan

  variables {
    google_client_id     = "123.apps.googleusercontent.com"
    google_client_secret = "not-a-real-secret"
  }

  assert {
    condition     = length(auth0_connection.google) == 1 && length(auth0_connection_clients.google) == 1
    error_message = "Setting the Google credentials creates and enables the connection."
  }
}

run "host_with_scheme_is_rejected" {
  command = plan

  variables {
    host = "http://n2a.clublibertador.com"
  }

  expect_failures = [var.host]
}
