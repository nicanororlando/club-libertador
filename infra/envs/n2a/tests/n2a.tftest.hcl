# Plans the n2a root with mocked providers (no credentials): full stack behind Cloudflare Access.
mock_provider "azurerm" {
  mock_data "azurerm_client_config" {
    defaults = {
      tenant_id = "00000000-0000-0000-0000-000000000000"
    }
  }
  mock_data "azurerm_user_assigned_identity" {
    defaults = {
      id = "/subscriptions/00000000-0000-0000-0000-000000000000/resourceGroups/rg-clublibertador-n2a/providers/Microsoft.ManagedIdentity/userAssignedIdentities/id-club-api-n2a"
    }
  }
  mock_data "azurerm_resource_group" {
    defaults = {
      id = "/subscriptions/00000000-0000-0000-0000-000000000000/resourceGroups/rg-clublibertador-n2a"
    }
  }
}
mock_provider "cloudflare" {}
mock_provider "mongodbatlas" {}
mock_provider "auth0" {}
mock_provider "grafana" {}
mock_provider "random" {}

variables {
  cloudflare_account_id = "0123456789abcdef0123456789abcdef"
  atlas_org_id          = "0123456789abcdef01234567"
}

run "n2a_plans_the_full_stack_behind_access" {
  command = plan

  assert {
    condition     = length(module.runtime) == 1 && length(module.data) == 1 && length(module.secrets) == 1 && length(module.auth0) == 1 && length(module.observability) == 1
    error_message = "n2a always runs the full stack."
  }

  assert {
    condition     = output.edge_access_header == "X-Edge-Access-Token"
    error_message = "n2a is behind Cloudflare Access with the single-header service token."
  }

  assert {
    condition     = output.web_config.auth0Domain == "auth.n2a.clublibertador.com" && output.web_config.environment == "n2a"
    error_message = "n2a tokens are issued by its custom domain."
  }
}

run "n2a_rejects_a_disabled_backend" {
  command = plan

  variables {
    backend_enabled = false
  }

  expect_failures = [var.backend_enabled]
}

run "n2a_rejects_a_local_substitute_environment" {
  command = plan

  variables {
    aspnetcore_environment = "Development"
  }

  expect_failures = [var.aspnetcore_environment]
}

run "n2a_rejects_substitutes_and_settings_as_owner_secrets" {
  command = plan

  variables {
    external_secret_env = {
      MERCADOPAGO_ACCESS_TOKEN = "mercadopago-access-token"
      DevAuth__Enabled         = "dev-auth-enabled"
    }
  }

  expect_failures = [var.external_secret_env]
}

run "n2a_rejects_a_vapid_public_key_before_its_private_key" {
  command = plan

  variables {
    vapid_public_key = "BNcRdreALRFXTkOOUHK1EtK2wtaz5Ry4YfYCA_0QTpQtUbVlUls0VJXg7A8u-Ts1XbjhazAkj7I99e8QcYP7DkM"
  }

  expect_failures = [var.vapid_public_key]
}

run "n2a_accepts_a_vapid_public_key_after_its_private_key" {
  command = plan

  variables {
    vapid_public_key               = "BNcRdreALRFXTkOOUHK1EtK2wtaz5Ry4YfYCA_0QTpQtUbVlUls0VJXg7A8u-Ts1XbjhazAkj7I99e8QcYP7DkM"
    vapid_private_key_in_key_vault = true
  }

  assert {
    condition     = output.atlas_backup == "none"
    error_message = "n2a stays on M0 (no backups, never real data)."
  }

  assert {
    condition     = var.key_vault_soft_delete_retention_days == 7
    error_message = "n2a keeps deleted Key Vault secrets 7 days (synthetic data only)."
  }
}
