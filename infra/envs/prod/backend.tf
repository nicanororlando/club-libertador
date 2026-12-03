# HCP Terraform workspace (local execution: state and locking only), created by infra/bootstrap.
# Token: TF_TOKEN_app_terraform_io (TF_API_TOKEN secret) in the pipeline, `terraform login` for the owner.
terraform {
  cloud {
    organization = "clublibertador"

    workspaces {
      name = "prod"
    }
  }
}
