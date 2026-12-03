terraform {
  required_version = ">= 1.11"

  # State and locking only: the owner creates the HCP Terraform organization `clublibertador` and this workspace
  # (execution mode "Local") by hand before the first `terraform init` (delivery.md › Bootstrap).
  cloud {
    organization = "clublibertador"

    workspaces {
      name = "bootstrap"
    }
  }

  required_providers {
    azurerm = {
      source  = "hashicorp/azurerm"
      version = "~> 5.15"
    }
    azuread = {
      source  = "hashicorp/azuread"
      version = "~> 3.10"
    }
    tfe = {
      source  = "hashicorp/tfe"
      version = "~> 0.84"
    }
    cloudflare = {
      source  = "cloudflare/cloudflare"
      version = "~> 5.29"
    }
    github = {
      source  = "integrations/github"
      version = "~> 6.13"
    }
  }
}

# Credentials come from the owner's session, never from files: `az login`, `terraform login`,
# CLOUDFLARE_API_TOKEN (bootstrap token, docs/runbooks/go-live-owner-checklist.md) and GITHUB_TOKEN (repo admin).
provider "azurerm" {
  features {}
  subscription_id                 = var.azure_subscription_id
  resource_provider_registrations = "none"
  resource_providers_to_register = [
    "Microsoft.App",
    "Microsoft.KeyVault",
    "Microsoft.ManagedIdentity",
    "Microsoft.OperationalInsights",
    "Microsoft.Consumption",
  ]
}

provider "azuread" {}

provider "tfe" {
  organization = var.hcp_organization
}

provider "cloudflare" {}

provider "github" {
  owner = var.github_owner
}
