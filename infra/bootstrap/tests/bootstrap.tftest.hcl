# Plans the bootstrap root with mocked providers (no credentials): who GitHub Actions can be in Azure, and which
# checks main requires.
mock_provider "azurerm" {}
mock_provider "azuread" {
  mock_data "azuread_client_config" {
    defaults = {
      object_id = "00000000-0000-0000-0000-000000000001"
      tenant_id = "00000000-0000-0000-0000-000000000002"
    }
  }
}
mock_provider "tfe" {}
mock_provider "cloudflare" {
  mock_data "cloudflare_zone" {
    defaults = {
      zone_id = "0123456789abcdef0123456789abcdef"
    }
  }
}
mock_provider "github" {
  mock_data "github_user" {
    defaults = {
      id = "1234567"
    }
  }
}

variables {
  azure_subscription_id = "00000000-0000-0000-0000-000000000000"
  cloudflare_account_id = "0123456789abcdef0123456789abcdef"
  atlas_org_id          = "0123456789abcdef01234567"
}

run "only_environment_jobs_get_an_azure_identity" {
  command = plan

  assert {
    condition = (
      { for env, credential in azuread_application_federated_identity_credential.apply : env => credential.subject }
      == {
        n2a  = "repo:nicanororlando/club-libertador:environment:n2a"
        prod = "repo:nicanororlando/club-libertador:environment:prod"
      }
    )
    error_message = "GitHub Actions federates only as environment:n2a and environment:prod: no pull_request or branch subject (a plan reads Key Vault and Container App secrets)."
  }

  assert {
    condition     = !contains(keys(github_actions_variable.this), "AZURE_PLAN_CLIENT_ID")
    error_message = "There is no plan identity for jobs outside an environment."
  }

  assert {
    condition     = one(github_repository_environment.this["prod"].reviewers) != null && one(github_repository_environment.this["prod"].deployment_branch_policy).protected_branches
    error_message = "prod needs a reviewer and deploys only from protected branches."
  }
}

run "main_requires_the_sast_and_dependency_checks_that_run" {
  command = plan

  assert {
    condition = (
      toset(github_branch_protection.main.required_status_checks[0].contexts) == toset([
        "web gate",
        "club-api gate",
        "automation gate",
        "infra gate",
        "security / secrets (gitleaks)",
        "security / dependencies (osv-scanner)",
        "security / licenses (osv-scanner)",
        "security / filesystem and iac (trivy)",
        "security / sast (codeql csharp)",
        "security / sast (codeql javascript-typescript)",
        "security / dependency review",
      ])
    )
    error_message = "With CodeQL and dependency review on (the default), main requires their jobs and not the skipped semgrep job."
  }

  assert {
    condition     = github_actions_variable.this["CODEQL_ENABLED"].value == "true" && github_actions_variable.this["GHAS_ENABLED"].value == "true"
    error_message = "security.yml reads the same switches the required checks follow."
  }
}

run "without_codeql_main_requires_semgrep" {
  command = plan

  variables {
    codeql_enabled = false
    ghas_enabled   = false
  }

  assert {
    condition = (
      contains(github_branch_protection.main.required_status_checks[0].contexts, "security / sast (semgrep)")
      && !contains(github_branch_protection.main.required_status_checks[0].contexts, "security / sast (codeql csharp)")
      && !contains(github_branch_protection.main.required_status_checks[0].contexts, "security / dependency review")
    )
    error_message = "Without CodeQL, semgrep is the SAST job that runs and the one main requires."
  }

  assert {
    condition     = github_actions_variable.this["CODEQL_ENABLED"].value == "false"
    error_message = "CODEQL_ENABLED follows codeql_enabled."
  }
}
