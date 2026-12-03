# Spec: Sign-in and Members

> Created: 2026-12-01 · Status: Planning · Order: 07 · Model: per task (strong: 1, 2 · standard: 3, 4) · Roadmap: Phase 1 › Sign-in with Auth0; Members and entitlements

## Overview

Members sign in with Auth0 (email + password, Google, or an email code); `club-api` creates the member on first use and resolves plan, subscription and admin entitlements on every request; `web` gets the session, guards and navigation every later page relies on.

## User Stories

### Sign in my way

As a resident, I want to sign in with my email and password, my Google account, or a code sent to my email, so that I don't need yet another password if I don't want one.

### Verify my email

As a member who registered with email and password, I want to be told to verify my email and to resend the email, so that I can finish signing up.

### Right access, right away

As the club, I want every request to use the member's current plan, subscription and admin role, so that a change applies on the next request and nothing is trusted from the client.

## Scope

1. **Auth0 tenant as code** - n2a tenant (also used by local) and prod tenant (planned): connections, Universal Login in Spanish, API, SPA apps, post-login Action, custom domain.
2. **Members and entitlements** - member created on first request, `GET /users/me`, entitlement rules and policies, verification email resend, admin bootstrap.
3. **Web session** - Auth0 SDK, `/callback`, bearer tokens on API calls, `useMe`, route guards, role navigation, verify-email page, sign-out.
4. **Client errors** - `POST /api/v1/client-errors` for the web error reporter.
5. **Automation** - `setup` project signing in through Auth0 and sign-in specs.

## Out of Scope

- Plans, payments and subscription changes (specs 08–09), account deletion (spec 10), admin pages (spec 11).

## Expected Deliverable

1. Locally and on n2a, a new user signs in with each method, lands on the home page, and `GET /api/v1/users/me` returns their member with `entitled: false`.
2. An unverified email+password user sees "Verificá tu email", can resend it, and gets `403 email_not_verified` from protected endpoints.
3. Setting `BOOTSTRAP_ADMIN_EMAIL` grants admin to that verified member, who is then asked for MFA at the next sign-in.
