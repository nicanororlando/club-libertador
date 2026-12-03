output "response_headers_ruleset_id" {
  description = "Id of the zone's response header transform ruleset."
  value       = cloudflare_ruleset.response_headers.id
}

output "waf_ruleset_id" {
  description = "Id of the zone's managed WAF entrypoint ruleset."
  value       = cloudflare_ruleset.waf_managed.id
}
