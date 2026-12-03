# Alert: redemption-invalid-credentials-spike

**Meaning:** 30 or more redemption attempts answered 422 `credential_invalid` within 10 minutes (metric `club_api.redemptions{result="credential_invalid"}`). A tampered or forged QR token fails its HMAC check; a spike suggests someone trying forged codes at counters, a broken credential page, or a signing key mismatch between revisions. Severity: ticket (security signal).

**Dashboard:** `club-api (<env>)` → "Redemptions by result"; logs `{service_name="club-api"} |= "credential_invalid"` (device ids only, never member data).

## First checks

1. Spread: one device/business, or all? Group the redemption logs by `DeviceId`/`BusinessId`. One device → possible abuse; all → a key or code problem.
2. Key rotation: did a calendar quarter just start? `credential-signing-key` and `-previous` rotate at the first apply of the quarter; club-api accepts both. Check that the running revision restarted after the apply (`SECRETS_VERSION` changes the template) and that `CREDENTIAL_SIGNING_KEY` resolves from Key Vault (`az containerapp revision show`).
3. A web release that changed the QR link format (`/r/v1.{jti}.{exp}.{sig}`)? Compare with the deploy markers.

## Mitigation

- Abuse from one device: the owner revokes it (`/comercio/dispositivos`) or an admin suspends the business; word guesses are already locked per device (5) and per business (20) per 10 minutes.
- Key mismatch: restart the revision (`az containerapp revision restart`) or roll back ([rollback](rollback.md)). Never copy key values by hand; Terraform owns them.
- Record a confirmed abuse case in `.agent-os/product/decisions.md` (incident log).
