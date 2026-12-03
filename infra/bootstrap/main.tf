# One-time bootstrap, applied by the owner with their own credentials (delivery.md › Bootstrap): HCP Terraform
# workspaces, Azure resource groups and identities, zone-wide Cloudflare settings and the GitHub repository settings.
# Resources are grouped by provider in hcp.tf, azure.tf, cloudflare.tf and github.tf.

locals {
  repo          = "${var.github_owner}/${var.github_repository}"
  oidc_issuer   = "https://token.actions.githubusercontent.com"
  oidc_audience = ["api://AzureADTokenExchange"]
}
