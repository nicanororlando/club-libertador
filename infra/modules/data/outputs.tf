output "project_id" {
  description = "Atlas project id."
  value       = mongodbatlas_project.this.id
}

output "cluster_name" {
  description = "Atlas cluster name."
  value       = mongodbatlas_advanced_cluster.this.name
}

output "backup" {
  description = "Backup mode of the tier: none (M0), daily snapshots, last 8 kept (FLEX), or continuous with point-in-time restore (M10+)."
  value = {
    tenant    = "none"
    flex      = "daily-snapshots-8"
    dedicated = "continuous-pitr"
  }[local.tier]
}

output "connection_string" {
  description = "MONGODB_URI for club-api (written to Key Vault, never printed)."
  sensitive   = true
  value = format(
    "%s/%s?retryWrites=true&w=majority&appName=club-api",
    replace(
      mongodbatlas_advanced_cluster.this.connection_strings.standard_srv,
      "mongodb+srv://",
      "mongodb+srv://${mongodbatlas_database_user.club_api.username}:${random_password.db_user.result}@",
    ),
    var.database_name,
  )
}
