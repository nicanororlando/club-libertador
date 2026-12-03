locals {
  tags = merge(var.tags, { component = "club-api" })

  # Every secret comes from the environment's Key Vault through the app's user-assigned identity.
  secret_env = var.secret_env
  registry   = var.registry_username == "" ? [] : [var.registry_username]
}

data "azurerm_user_assigned_identity" "app" {
  name                = var.identity_name
  resource_group_name = var.resource_group_name
}

resource "azurerm_log_analytics_workspace" "this" {
  name                = "log-clublibertador-${var.env}"
  location            = var.location
  resource_group_name = var.resource_group_name
  sku                 = "PerGB2018"
  retention_in_days   = var.log_retention_days
  daily_quota_gb      = var.log_daily_quota_gb
  tags                = local.tags
}

resource "azurerm_container_app_environment" "this" {
  name                       = "cae-clublibertador-${var.env}"
  location                   = var.location
  resource_group_name        = var.resource_group_name
  log_analytics_workspace_id = azurerm_log_analytics_workspace.this.id
  logs_destination           = "log-analytics"
  tags                       = local.tags
}

resource "azurerm_container_app" "club_api" {
  name                         = "club-api-${var.env}"
  container_app_environment_id = azurerm_container_app_environment.this.id
  resource_group_name          = var.resource_group_name
  revision_mode                = "Single"
  tags                         = local.tags

  identity {
    type         = "UserAssigned"
    identity_ids = [data.azurerm_user_assigned_identity.app.id]
  }

  dynamic "secret" {
    for_each = merge(
      { for env_name, secret_name in local.secret_env : secret_name => var.key_vault_secret_ids[secret_name] },
      var.registry_username == "" ? {} : { (var.registry_password_secret) = var.key_vault_secret_ids[var.registry_password_secret] },
    )

    content {
      name                = secret.key
      key_vault_secret_id = secret.value
      identity            = data.azurerm_user_assigned_identity.app.id
    }
  }

  dynamic "registry" {
    for_each = local.registry

    content {
      server               = var.registry_server
      username             = registry.value
      password_secret_name = var.registry_password_secret
    }
  }

  # The Worker is the only public entry point; the app rejects /api calls without the origin secret (403).
  ingress {
    external_enabled           = true
    target_port                = 8080
    transport                  = "auto"
    allow_insecure_connections = false

    traffic_weight {
      latest_revision = true
      percentage      = 100
    }
  }

  template {
    min_replicas = var.min_replicas
    max_replicas = var.max_replicas

    http_scale_rule {
      name                = "http"
      concurrent_requests = tostring(var.concurrent_requests_per_replica)
    }

    container {
      name   = "club-api"
      image  = var.initial_image
      cpu    = var.cpu
      memory = var.memory

      dynamic "env" {
        for_each = merge(var.env_vars, { SECRETS_VERSION = tostring(var.secrets_version) })

        content {
          name  = env.key
          value = env.value
        }
      }

      dynamic "env" {
        for_each = local.secret_env

        content {
          name        = env.key
          secret_name = env.value
        }
      }

      startup_probe {
        transport               = "HTTP"
        port                    = 8080
        path                    = "/api/health/live"
        interval_seconds        = 5
        failure_count_threshold = 30
      }

      liveness_probe {
        transport               = "HTTP"
        port                    = 8080
        path                    = "/api/health/live"
        interval_seconds        = 30
        failure_count_threshold = 3
      }

      readiness_probe {
        transport               = "HTTP"
        port                    = 8080
        path                    = "/api/health/ready"
        interval_seconds        = 10
        failure_count_threshold = 3
      }
    }
  }

  lifecycle {
    # The pipeline deploys each version with `az containerapp update --image ...@<digest>` (deploy.yml, promote.yml);
    # Terraform sets the image only when it creates the app.
    ignore_changes = [template[0].container[0].image]

    precondition {
      condition     = var.min_replicas <= var.max_replicas
      error_message = "min_replicas must not exceed max_replicas."
    }

    precondition {
      condition     = alltrue([for name in values(var.secret_env) : contains(keys(var.key_vault_secret_ids), name)])
      error_message = "Every secret_env entry must name a Key Vault secret in key_vault_secret_ids."
    }
  }
}

check "runtime_contract" {
  assert {
    condition     = var.env != "prod" || var.min_replicas >= 1
    error_message = "prod keeps at least one replica (DEC-006: no cold starts at the counter)."
  }

  assert {
    condition     = !azurerm_container_app.club_api.ingress[0].allow_insecure_connections
    error_message = "The Container App must accept HTTPS only."
  }
}
