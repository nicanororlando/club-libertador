# Plans the runtime module with a mocked Azure provider: the local substitutes of DEC-010 can't reach a deployed revision.
mock_provider "azurerm" {
  mock_data "azurerm_user_assigned_identity" {
    defaults = {
      id = "/subscriptions/00000000-0000-0000-0000-000000000000/resourceGroups/rg-clublibertador-n2a/providers/Microsoft.ManagedIdentity/userAssignedIdentities/id-club-api-n2a"
    }
  }
}

variables {
  env                  = "n2a"
  location             = "brazilsouth"
  resource_group_name  = "rg-clublibertador-n2a"
  tags                 = { app = "clublibertador", env = "n2a", owner = "test", "cost-center" = "clublibertador" }
  identity_name        = "id-club-api-n2a"
  min_replicas         = 0
  secrets_version      = 1
  key_vault_secret_ids = { mongodb-uri = "https://kv.vault.azure.net/secrets/mongodb-uri" }
  secret_env           = { MONGODB_URI = "mongodb-uri" }
  env_vars = {
    ASPNETCORE_ENVIRONMENT = "N2a"
    MercadoPago__Mode      = "Live"
    Media__Mode            = "Cloudinary"
  }
}

run "deployed_settings_plan" {
  command = plan

  assert {
    condition     = contains([for env in azurerm_container_app.club_api.template[0].container[0].env : env.name], "MONGODB_URI")
    error_message = "Secrets are passed as Key Vault references."
  }
}

run "rejects_the_local_identity_provider" {
  command = plan

  variables {
    env_vars = { DevAuth__Enabled = "true" }
  }

  expect_failures = [var.env_vars]
}

run "rejects_the_fake_mercado_pago" {
  command = plan

  variables {
    env_vars = { MercadoPago__Mode = "fake" }
  }

  expect_failures = [var.env_vars]
}

run "rejects_local_media" {
  command = plan

  variables {
    env_vars = { "Media:Mode" = "Local" }
  }

  expect_failures = [var.env_vars]
}

run "rejects_the_startup_seed" {
  command = plan

  variables {
    env_vars = { Seed__OnStartup = "true" }
  }

  expect_failures = [var.env_vars]
}

run "rejects_the_development_environment" {
  command = plan

  variables {
    env_vars = { ASPNETCORE_ENVIRONMENT = "Development" }
  }

  expect_failures = [var.env_vars]
}

run "rejects_substitutes_as_secrets" {
  command = plan

  variables {
    secret_env           = { DevAuth__Enabled = "mongodb-uri" }
    key_vault_secret_ids = { mongodb-uri = "https://kv.vault.azure.net/secrets/mongodb-uri" }
  }

  expect_failures = [var.secret_env]
}
