# Spec: Redemption Limits

> Created: 2026-12-01 · Status: Planning · Order: 21 · Model: per task (standard: 1 · light: 2) · Roadmap: Phase 4 › Per-promotion redemption limits

## Overview

A business may limit how often each member can use its promotion (once per day, or once for the whole promotion); by default there is no limit (DEC-001). The counter screen explains when the limit is reached.

## User Stories

### Protect my margin

As a business owner, I want to choose "una vez por día" or "una sola vez" for my promotion, so that a member can't use a strong discount repeatedly.

### Know the rule

As a member, I want to see the limit on the promotion page, so that I'm not surprised at the counter.

## Scope

1. **Limit field** - `redemptionLimit` on promotions (owner and admin forms).
2. **Enforcement** - checked at redemption, race-safe.
3. **Web** - limit select in the promotion form, badge on the detail page, red screen copy.

## Out of Scope

- Limits per business across promotions, quotas per period beyond a day.

## Expected Deliverable

1. A promotion with "una vez por día": the first redemption of a member is green, the second the same day is red "Ya usó esta promoción hoy"; the next day it's green again.
2. Two devices redeeming two credentials of the same member at the same moment under "una sola vez" → exactly one succeeds.
3. Promotions without a limit behave exactly as before.
