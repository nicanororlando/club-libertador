# Alert: credential-issuance-errors

**Meaning:** more than 1% of `POST /api/v1/users/me/credential` requests answered 5xx over 10 minutes, with at least 3 failures. Members can't show their live credential (QR and two words, renewed every 25 s), so they can't redeem. 403 `subscription_required` and 429 `rate_limited` are expected answers and don't count. Severity: page.

**Dashboard:** `club-api (<env>)` → "Credential and redemption 5xx", "Live credentials issued", "p95 latency by route"; logs by correlation id.

## First checks

1. Every route failing? → [slo-burn-rate-fast](slo-burn-rate-fast.md).
2. Logs `No free two-word pair for a credential` → the two-word space is exhausted among unexpired credentials (should never happen at our volume; check `credentials` TTL index and the word lists).
3. 503 → MongoDB (Atlas status, connections) or the members module lookup; 500 at startup of a new revision → `CREDENTIAL_SIGNING_KEY` missing or shorter than 32 characters (club-api refuses to start outside Development without it).
4. A release just went out? Compare with the deploy marker.

## Mitigation

- Regression → roll back ([rollback](rollback.md)); database pressure → scale replicas or the Atlas tier ([go-live](go-live.md) › Atlas tier plan).
- Key problems are fixed by Terraform (the `secrets` module writes the key and its previous value); re-run **infra-apply** (n2a) or **promote** (prod) rather than editing Key Vault by hand.
