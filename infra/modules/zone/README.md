# modules/zone

Zone-wide Cloudflare settings shared by every environment of `clublibertador.com`: SSL strict, HTTPS only, TLS 1.2+, TLS 1.3, HSTS (one year, subdomains), `X-Robots-Tag: noindex, nofollow` on non-production hosts, and the Cloudflare Free Managed WAF ruleset. A zone has one ruleset per phase, so only `infra/bootstrap` calls this module.
