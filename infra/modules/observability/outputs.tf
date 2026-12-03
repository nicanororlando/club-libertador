output "dashboard_url" {
  description = "Path of the club-api dashboard inside the Grafana stack."
  value       = "/d/${grafana_dashboard.club_api.uid}"
}

output "alert_names" {
  description = "Alert rules (each has docs/runbooks/<name>.md)."
  value       = sort(keys(local.rules))
}

output "contact_point" {
  description = "Contact point the alerts notify."
  value       = grafana_apps_notifications_receiver_v1beta1.owner.spec.title
}
