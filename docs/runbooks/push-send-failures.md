# Alert: push-send-failures

**Meaning:** at least 20 web push sends failed within an hour and failures are more than 20% of the attempts (metric `club_api.notifications.push{outcome="failed"}`; `gone` answers, 404/410 for expired subscriptions, are normal and deleted at once). New-promotion notifications aren't reaching members. Severity: ticket (nothing breaks; members miss notifications).

**Dashboard:** `club-api (<env>)` → "Web push sends by outcome"; logs `Push service rejected a message` (status and push host) and `Push service unavailable` (host).

## First checks

1. Which host? `fcm.googleapis.com` (Chrome/Android), `updates.push.services.mozilla.com`, `*.push.apple.com` (Safari/iOS), `*.notify.windows.com`. One host → that provider's status page.
2. Status 401/403 from every host → the VAPID keys: `VAPID_PUBLIC_KEY` (tfvars `vapid_public_key`) must match `vapid-private-key` in Key Vault, and `VAPID_SUBJECT` must be a `mailto:` or `https:` URL. Changing the key pair invalidates every existing browser subscription (members must re-enable notifications).
3. 413/400 → payload too large or malformed after a release (compare with the deploy marker).
4. 429 → throttled by the provider; the sender caps at 50 per second (`IPushThrottle`).

## Mitigation

- Provider outage: nothing to do; subscriptions with 5 consecutive failures are deleted, so long outages reduce the audience (members re-subscribe from `/cuenta`).
- Key mismatch: set the correct private key (`az keyvault secret set … vapid-private-key`) and restart the revision; never rotate the pair unless it leaked.
- Regression: roll back ([rollback](rollback.md)).
