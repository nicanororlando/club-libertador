# Repository settings as code (delivery-pipeline spec, task 1): environments, branch protection and the non-secret
# variables this bootstrap knows. Secret values are entered by the owner (docs/runbooks/go-live-owner-checklist.md):
# the infrastructure credentials (TF_API_TOKEN, CLOUDFLARE_API_TOKEN, MONGODB_ATLAS_*, GRAFANA_CLOUD_TOKEN, AUTH0_TF_*)
# go into the n2a and prod environments, one set each, never into repository secrets, which every workflow on every
# branch can read (verify.ps1 checks both).

data "github_repository" "this" {
  full_name = local.repo
}

data "github_user" "reviewer" {
  username = var.github_reviewer
}

locals {
  github_environments = {
    # n2a has no branch restriction: infra-apply.yml applies spec branches before merge.
    n2a             = { reviewers = false, main_only = false }
    prod            = { reviewers = true, main_only = true }
    automation-n2a  = { reviewers = false, main_only = true }
    automation-prod = { reviewers = false, main_only = true }
  }

  repository_variables = {
    AZURE_TENANT_ID       = data.azuread_client_config.current.tenant_id
    AZURE_SUBSCRIPTION_ID = var.azure_subscription_id
    CLOUDFLARE_ACCOUNT_ID = var.cloudflare_account_id
    ATLAS_ORG_ID          = var.atlas_org_id
    # security.yml reads these two; the required checks below follow the same values.
    CODEQL_ENABLED = tostring(var.codeql_enabled)
    GHAS_ENABLED   = tostring(var.ghas_enabled)
  }

  # A required check must name a job that runs: a skipped job counts as passing. security.yml runs CodeQL or semgrep,
  # never both, and the dependency review only with GHAS_ENABLED (job names as in security.yml).
  sast_checks = (
    var.codeql_enabled
    ? ["security / sast (codeql csharp)", "security / sast (codeql javascript-typescript)"]
    : ["security / sast (semgrep)"]
  )
  required_checks = concat(
    var.required_checks,
    local.sast_checks,
    var.ghas_enabled ? ["security / dependency review"] : [],
  )
}

resource "github_repository_environment" "this" {
  for_each = local.github_environments

  repository          = data.github_repository.this.name
  environment         = each.key
  prevent_self_review = false
  can_admins_bypass   = false

  dynamic "reviewers" {
    for_each = each.value.reviewers ? [1] : []

    content {
      users = [tonumber(data.github_user.reviewer.id)]
    }
  }

  dynamic "deployment_branch_policy" {
    for_each = each.value.main_only ? [1] : []

    content {
      protected_branches     = true
      custom_branch_policies = false
    }
  }
}

resource "github_actions_variable" "this" {
  for_each = local.repository_variables

  repository    = data.github_repository.this.name
  variable_name = each.key
  value         = each.value
}

resource "github_actions_environment_variable" "azure_client_id" {
  for_each = var.environments

  repository    = data.github_repository.this.name
  environment   = github_repository_environment.this[each.key].environment
  variable_name = "AZURE_CLIENT_ID"
  value         = azuread_application.apply[each.key].client_id
}

resource "github_branch_protection" "main" {
  repository_id                   = data.github_repository.this.node_id
  pattern                         = "main"
  enforce_admins                  = true
  allows_force_pushes             = false
  allows_deletions                = false
  require_conversation_resolution = true
  # Merges through the GitHub UI (squash or merge commit) are signed by GitHub; nobody pushes to main directly.
  require_signed_commits = true
  required_pull_request_reviews {
    required_approving_review_count = 0
  }

  required_status_checks {
    strict   = false
    contexts = local.required_checks
  }
}
