variable "azure_subscription_id" {
  description = "Azure subscription that hosts both environments."
  type        = string

  validation {
    condition     = can(regex("^[0-9a-f-]{36}$", var.azure_subscription_id))
    error_message = "azure_subscription_id must be a subscription GUID."
  }
}

variable "location" {
  description = "Azure region of every resource group (DEC-006)."
  type        = string
  default     = "brazilsouth"
}

variable "environments" {
  description = "Deployed environments (lean mode, DEC-004)."
  type        = set(string)
  default     = ["n2a", "prod"]

  validation {
    condition     = var.environments == toset(["n2a", "prod"])
    error_message = "Lean mode has exactly n2a and prod (no n1)."
  }
}

variable "hcp_organization" {
  description = "HCP Terraform organization (created by hand, with the bootstrap workspace)."
  type        = string
  default     = "clublibertador"
}

variable "github_owner" {
  description = "GitHub owner of the repository."
  type        = string
  default     = "nicanororlando"
}

variable "github_repository" {
  description = "Repository name."
  type        = string
  default     = "club-libertador"
}

variable "github_reviewer" {
  description = "GitHub user who approves prod deployments."
  type        = string
  default     = "nicanororlando"
}

variable "cloudflare_account_id" {
  description = "Cloudflare account id (also written to the CLOUDFLARE_ACCOUNT_ID repository variable)."
  type        = string

  validation {
    condition     = can(regex("^[0-9a-f]{32}$", var.cloudflare_account_id))
    error_message = "cloudflare_account_id must be the 32-character account id."
  }
}

variable "atlas_org_id" {
  description = "MongoDB Atlas organization id (written to the ATLAS_ORG_ID repository variable)."
  type        = string

  validation {
    condition     = can(regex("^[0-9a-f]{24}$", var.atlas_org_id))
    error_message = "atlas_org_id must be the 24-character Atlas organization id."
  }
}

variable "zone_name" {
  description = "Cloudflare zone (bought domain)."
  type        = string
  default     = "clublibertador.com"
}

variable "noindex_hosts" {
  description = "Non-production hosts that get X-Robots-Tag: noindex."
  type        = list(string)
  default     = ["n2a.clublibertador.com"]
}

variable "required_checks" {
  description = "Status checks required on main in every configuration (gates skipped for unchanged components count as passing). The SAST and dependency-review checks are added from codeql_enabled and ghas_enabled."
  type        = list(string)
  default = [
    "web gate",
    "club-api gate",
    "automation gate",
    "infra gate",
    "security / secrets (gitleaks)",
    "security / dependencies (osv-scanner)",
    "security / licenses (osv-scanner)",
    "security / filesystem and iac (trivy)",
  ]
}

variable "codeql_enabled" {
  description = "CodeQL is the SAST tool (DEC-005; free on a public repository, GitHub Code Security on a private one). Written to the CODEQL_ENABLED repository variable; false runs and requires semgrep instead."
  type        = bool
  default     = true
}

variable "ghas_enabled" {
  description = "Dependency review runs on pull requests (same availability as CodeQL). Written to the GHAS_ENABLED repository variable and required on main when true."
  type        = bool
  default     = true
}

variable "tags" {
  description = "Tags every Azure resource gets."
  type        = map(string)
  default = {
    app           = "clublibertador"
    owner         = "nicanororlando"
    "cost-center" = "clublibertador"
  }
}
