# The zone exists once the domain is bought (Cloudflare Registrar) or added to the account.
data "cloudflare_zone" "this" {
  filter = {
    name = var.zone_name
    account = {
      id = var.cloudflare_account_id
    }
  }
}

module "zone" {
  source = "../modules/zone"

  zone_id       = data.cloudflare_zone.this.zone_id
  noindex_hosts = var.noindex_hosts
}
