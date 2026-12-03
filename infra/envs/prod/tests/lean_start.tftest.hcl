# Plans the prod root with mocked providers (no credentials): the lean start keeps only the edge and the budget.
mock_provider "azurerm" {
  mock_data "azurerm_client_config" {
    defaults = {
      tenant_id = "00000000-0000-0000-0000-000000000000"
    }
  }
  mock_data "azurerm_user_assigned_identity" {
    defaults = {
      id = "/subscriptions/00000000-0000-0000-0000-000000000000/resourceGroups/rg-clublibertador-prod/providers/Microsoft.ManagedIdentity/userAssignedIdentities/id-club-api-prod"
    }
  }
  mock_data "azurerm_resource_group" {
    defaults = {
      id = "/subscriptions/00000000-0000-0000-0000-000000000000/resourceGroups/rg-clublibertador-prod"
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

run "backend_disabled_plans_edge_and_budget_only" {
  command = plan

  variables {
    backend_enabled = false
  }

  assert {
    condition     = length(module.runtime) + length(module.data) + length(module.secrets) + length(module.auth0) + length(module.observability) == 0
    error_message = "With backend_enabled = false, prod must not plan runtime, data, secrets, Auth0 or observability."
  }

  assert {
    condition     = output.edge_access_header == null
    error_message = "prod is public: no Cloudflare Access."
  }

  assert {
    condition     = output.container_app_name == "" && output.web_config.auth0Domain == "" && output.web_config.environment == "prod"
    error_message = "Without a backend the web config has no Auth0 settings (PRELAUNCH)."
  }
}

run "backend_enabled_plans_the_full_stack" {
  command = plan

  variables {
    backend_enabled = true
  }

  assert {
    condition     = length(module.runtime) == 1 && length(module.data) == 1 && length(module.secrets) == 1 && length(module.auth0) == 1 && length(module.observability) == 1
    error_message = "With backend_enabled = true, prod plans the full stack."
  }

  assert {
    condition     = output.web_config.auth0Domain == "auth.clublibertador.com"
    error_message = "prod tokens are issued by the custom domain."
  }

  assert {
    condition     = output.atlas_backup == "daily-snapshots-8"
    error_message = "prod goes live on Atlas FLEX with daily snapshots (spec 23: the restore drill needs backups)."
  }

  assert {
    condition     = var.deletion_protection && var.key_vault_soft_delete_retention_days == 90
    error_message = "prod keeps deleted Key Vault secrets 90 days with purge protection (security.md §3); it can't be changed once the vault exists."
  }
}

run "prod_rejects_a_short_key_vault_retention" {
  command = plan

  variables {
    backend_enabled                      = true
    key_vault_soft_delete_retention_days = 7
  }

  expect_failures = [var.key_vault_soft_delete_retention_days]
}
