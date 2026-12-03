---
applyTo: "<component-path>/**"
---

# Definition of Done (<component>, `infra-terraform`)

**Gate** (from `<component-path>`): `terraform fmt -check -recursive`, `tflint --recursive`, `terraform validate` per environment, `trivy config --severity HIGH,CRITICAL --exit-code 1 .`

- [ ] The plan for every affected environment was reviewed; no unexpected `destroy`/`replace`
- [ ] Versions pinned; lock file committed; tags and budget present
- [ ] No secrets in code, tfvars, or outputs; identities least-privilege
- [ ] Data stores private, encrypted, backed up; prod deletion protection on
- [ ] New outputs, variables, and secret names documented in `delivery.md`

**PR call-outs:** cost impact, data-store changes, networking/exposure changes, IAM changes.
