---
applyTo: "<component-path>/**"
---

# Definition of Done (<component>, `automation-playwright`)

**Gate** (from `<component-path>`): `npm run lint`, `npm run typecheck`, `npm run format:check`, `npx playwright test --list`.

- [ ] New or changed specs pass with `TARGET_ENV=local` against the running stack (or the spec states why local isn't possible)
- [ ] Every test is tagged; `@readonly` tests perform no writes
- [ ] Tests create and clean up their own synthetic data; no sleeps; no shared mutable state
- [ ] No credentials, tokens, or personal data in code, reports, or traces
- [ ] New variables and secrets are listed by name in `delivery.md` and `.env.example`

**PR call-outs:** new secrets or environment variables, new tags, and anything that runs against prod.
