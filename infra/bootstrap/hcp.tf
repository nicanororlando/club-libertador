resource "tfe_project" "this" {
  name = "club-libertador"
}

resource "tfe_workspace" "env" {
  for_each = var.environments

  name        = each.key
  project_id  = tfe_project.this.id
  description = "club-libertador ${each.key}: state and locking only; plans and applies run in GitHub Actions."
  tag_names   = ["club-libertador", each.key]
}

# Local execution: HCP Terraform stores and locks the state; runs happen in the pipeline with OIDC credentials.
resource "tfe_workspace_settings" "env" {
  for_each = var.environments

  workspace_id   = tfe_workspace.env[each.key].id
  execution_mode = "local"
}
