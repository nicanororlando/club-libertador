# Synthetic automation accounts (delivery.md › Automation; docs/runbooks/automation-accounts.md). Passwords are
# generated here (encrypted HCP Terraform state only, write-only on the user) and copied once by the owner into the
# automation-<env> GitHub environment. Plans, subscriptions and the admin role live in club-api, never here.

resource "random_password" "automation" {
  for_each = var.automation_users

  length           = 32
  special          = true
  override_special = "!#%*-_=+?"
  min_lower        = 2
  min_upper        = 2
  min_numeric      = 2
  min_special      = 2

  keepers = {
    version = var.automation_password_version
  }
}

resource "auth0_user" "automation" {
  for_each = var.automation_users

  connection_name     = auth0_connection.database.name
  email               = each.value.email
  email_verified      = true
  verify_email        = false
  name                = each.value.name
  password_wo         = random_password.automation[each.key].result
  password_wo_version = var.automation_password_version
}
