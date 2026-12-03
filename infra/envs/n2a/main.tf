# Environment root: module calls only. n2a and prod share this file; they differ only in <env>.auto.tfvars.
# backend_enabled = false (prod before go-live) plans the edge and the budget only: runtime, data, secrets, Auth0 and
# observability have count = 0, and the api-proxy Worker answers /api/* with 404.

locals {
  backend             = var.backend_enabled ? 1 : 0
  resource_group_name = "rg-clublibertador-${var.env}"
  app_url             = "https://${var.host}"

  tags = {
    app           = "clublibertador"
    env           = var.env
    owner         = var.owner
    "cost-center" = "clublibertador"
  }

  optional_env = {
    OTEL_EXPORTER_OTLP_ENDPOINT = var.otel_exporter_otlp_endpoint
    VAPID_PUBLIC_KEY            = var.vapid_public_key
    VAPID_SUBJECT               = var.vapid_subject
    BOOTSTRAP_ADMIN_EMAIL       = var.bootstrap_admin_email
  }

  generated_secret_env = {
    MONGODB_URI                     = "mongodb-uri"
    AUTH0_MGMT_CLIENT_SECRET        = "auth0-mgmt-client-secret"
    ORIGIN_SHARED_SECRET            = "origin-shared-secret"
    ORIGIN_SHARED_SECRET_PREVIOUS   = "origin-shared-secret-previous"
    CREDENTIAL_SIGNING_KEY          = "credential-signing-key"
    CREDENTIAL_SIGNING_KEY_PREVIOUS = "credential-signing-key-previous"
  }
}

module "edge" {
  source = "../../modules/edge"

  env                 = var.env
  account_id          = var.cloudflare_account_id
  zone_name           = var.zone_name
  host                = var.host
  pages_project_name  = "clublibertador-${var.env}"
  origin_host         = try(module.runtime[0].container_app_fqdn, "")
  origin_secret       = try(module.secrets[0].origin_secret, "")
  auth0_custom_domain = var.backend_enabled ? var.auth0_custom_domain : ""
  auth0_cname_target  = try(module.auth0[0].custom_domain_cname.target, "")
  access              = var.access
}

module "budget" {
  source = "../../modules/budget"

  env                 = var.env
  resource_group_name = local.resource_group_name
  amount_usd          = var.budget_usd
  contact_emails      = [var.owner_email]
}

module "data" {
  source = "../../modules/data"
  count  = local.backend

  env                            = var.env
  org_id                         = var.atlas_org_id
  tags                           = local.tags
  instance_size                  = var.atlas_instance_size
  termination_protection_enabled = var.deletion_protection
  password_rotation_period       = module.secrets[0].rotation_version
}

module "auth0" {
  source = "../../modules/auth0"
  count  = local.backend

  env                                  = var.env
  host                                 = var.host
  tenant_domain                        = var.auth0_tenant_domain
  custom_domain                        = var.auth0_custom_domain
  custom_domain_dns_record_id          = module.edge.auth0_cname_record_id
  support_email                        = var.owner_email
  logo_url                             = "${local.app_url}/pwa-192x192.png"
  breached_password_detection          = var.auth0_breached_password_detection
  local_app_enabled                    = var.auth0_local_app_enabled
  automation_management_client_enabled = var.auth0_automation_management_client_enabled
  automation_users                     = var.automation_users
  automation_password_version          = var.automation_password_version
  google_client_id                     = var.google_client_id
  google_client_secret                 = var.google_client_secret
  google_client_secret_version         = var.google_client_secret_version
  email_provider                       = var.auth0_email_provider
  email_provider_api_key               = var.auth0_email_provider_api_key
}

module "secrets" {
  source = "../../modules/secrets"
  count  = local.backend

  env                        = var.env
  location                   = var.location
  resource_group_name        = local.resource_group_name
  tags                       = local.tags
  purge_protection_enabled   = var.deletion_protection
  soft_delete_retention_days = var.key_vault_soft_delete_retention_days
  managed_secret_names       = ["mongodb-uri", "auth0-mgmt-client-secret"]
  managed_values = {
    mongodb-uri              = module.data[0].connection_string
    auth0-mgmt-client-secret = module.auth0[0].management_client_secret
  }
  external_secret_names = setunion(values(var.external_secret_env), ["ghcr-pull-token"])
}

module "runtime" {
  source = "../../modules/runtime"
  count  = local.backend

  env                 = var.env
  location            = var.location
  resource_group_name = local.resource_group_name
  tags                = local.tags
  identity_name       = "id-club-api-${var.env}"
  initial_image       = var.initial_image
  cpu                 = var.api_cpu
  memory              = var.api_memory
  min_replicas        = var.api_min_replicas
  max_replicas        = var.api_max_replicas
  registry_username   = var.ghcr_username

  env_vars = merge(
    {
      ASPNETCORE_ENVIRONMENT = var.aspnetcore_environment
      DEPLOYMENT_ENVIRONMENT = var.env
      APP_PUBLIC_URL         = local.app_url
      AUTH0_DOMAIN           = module.auth0[0].issuer_domain
      AUTH0_AUDIENCE         = module.auth0[0].audience
      AUTH0_MGMT_DOMAIN      = var.auth0_tenant_domain
      AUTH0_MGMT_CLIENT_ID   = module.auth0[0].management_client_id
    },
    { for name, value in local.optional_env : name => value if value != "" },
  )

  secret_env           = merge(local.generated_secret_env, var.external_secret_env)
  key_vault_secret_ids = module.secrets[0].secret_ids
  secrets_version      = module.secrets[0].rotation_version
}

module "observability" {
  source = "../../modules/observability"
  count  = local.backend

  env            = var.env
  contact_emails = [var.owner_email]
  alerts_paused  = var.alerts_paused
}
