# Sign-in methods on Universal Login: email + password (works as soon as the tenant is applied), an email code
# (passwordless), and Google once the owner sets its OAuth credentials (docs/runbooks/auth0-setup.md).

resource "auth0_connection" "database" {
  name     = "Username-Password-Authentication"
  strategy = "auth0"

  options {
    password_policy        = "good"
    brute_force_protection = true
    disable_signup         = false
    requires_username      = false

    password_complexity_options {
      min_length = 10
    }

    password_history {
      enable = true
      size   = 5
    }

    password_dictionary {
      enable = true
    }

    password_no_personal_info {
      enable = true
    }
  }
}

resource "auth0_connection" "email" {
  name     = "email"
  strategy = "email"

  options {
    name                   = "email"
    from                   = local.email_provider ? "Club Libertador <${var.email_provider.default_from_address}>" : "{{ application.name }} <root@auth0.com>"
    subject                = "Tu código para ingresar a Club Libertador"
    syntax                 = "liquid"
    template               = file("${path.module}/templates/passwordless-code.html")
    disable_signup         = false
    brute_force_protection = true

    totp {
      time_step = 300
      length    = 6
    }
  }
}

resource "auth0_connection" "google" {
  count = local.google_enabled ? 1 : 0

  name     = "google-oauth2"
  strategy = "google-oauth2"

  # Write-only: the client secret never enters the plan or the state; bump the version to rotate it.
  options_client_secret_wo         = var.google_client_secret
  options_client_secret_wo_version = var.google_client_secret_version

  options {
    client_id                = var.google_client_id
    scopes                   = ["email", "profile"]
    set_user_root_attributes = "on_each_login"
  }
}

resource "auth0_connection_clients" "database" {
  connection_id   = auth0_connection.database.id
  enabled_clients = values(local.spa_clients)
}

resource "auth0_connection_clients" "email" {
  connection_id   = auth0_connection.email.id
  enabled_clients = values(local.spa_clients)
}

resource "auth0_connection_clients" "google" {
  count = local.google_enabled ? 1 : 0

  connection_id   = auth0_connection.google[0].id
  enabled_clients = values(local.spa_clients)
}

check "google_credentials" {
  assert {
    condition     = !local.google_enabled || var.google_client_secret != ""
    error_message = "google_client_id is set but AUTH0_GOOGLE_CLIENT_SECRET is empty: the Google connection is created without a secret."
  }
}
