---
name: security-review
description: "Reviews the repo, a component, a spec, a branch, or an environment against OWASP Top 10:2025, API Security Top 10, and ASVS; runs available scanners; writes a findings report and proposes fixes."
argument-hint: "Scope: blank (whole repo), a component (e.g. 'services/orders-svc'), a spec folder, a branch, or an environment ('n2a')."
---

# Security Review

Read `.github/prompts/security-review.prompt.md` and follow it step by step, including its rules of engagement. Scope:

```
$ARGUMENTS
```
