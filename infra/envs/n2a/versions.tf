terraform {
  required_version = ">= 1.11"

  required_providers {
    azurerm = {
      source  = "hashicorp/azurerm"
      version = "~> 5.15"
    }
    cloudflare = {
      source  = "cloudflare/cloudflare"
      version = "~> 5.29"
    }
    mongodbatlas = {
      source  = "mongodb/mongodbatlas"
      version = "~> 2.22"
    }
    auth0 = {
      source  = "auth0/auth0"
      version = "~> 1.63"
    }
    grafana = {
      source  = "grafana/grafana"
      version = "~> 4.56"
    }
    random = {
      source  = "hashicorp/random"
      version = "~> 3.9"
    }
  }
}

# Credentials come only from the environment of the pipeline job (OIDC and GitHub secrets, never files):
# ARM_USE_OIDC / ARM_CLIENT_ID / ARM_TENANT_ID / ARM_SUBSCRIPTION_ID, CLOUDFLARE_API_TOKEN,
# MONGODB_ATLAS_PUBLIC_KEY / MONGODB_ATLAS_PRIVATE_KEY, AUTH0_CLIENT_ID / AUTH0_CLIENT_SECRET, GRAFANA_AUTH,
# TF_TOKEN_app_terraform_io (see .github/workflows/infra-*.yml).
provider "azurerm" {
  features {
    key_vault {
      purge_soft_delete_on_destroy = false
    }
  }

  # The apply identities are scoped to their resource group; infra/bootstrap registers the providers.
  resource_provider_registrations = "none"
}

provider "cloudflare" {}

provider "mongodbatlas" {}

# While the environment's backend is disabled (prod before go-live) its tenant may not exist yet: a static
# placeholder token keeps the provider from needing credentials, and no auth0 resource is planned.
provider "auth0" {
  domain    = var.auth0_tenant_domain
  api_token = var.backend_enabled ? null : "backend-disabled"
}

provider "grafana" {
  url = var.grafana_url
}

provider "random" {}
