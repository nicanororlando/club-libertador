# Spec: Preferences and Push Notifications

> Created: 2026-12-01 · Status: Planning · Order: 20 · Model: per task (standard: 1, 2, 3 · light: 4) · Roadmap: Phase 4 › Preferences; Notifications

## Overview

Members choose theme, text size and favorite categories (shown first in the feed), and can opt in to web push notifications when a business in a favorite category publishes a promotion.

## User Stories

### My way

As a member, I want a dark theme, larger text and my favorite categories first, so that the app is comfortable for me.

### Don't miss a deal

As a member, I want a notification when a business in my favorite categories publishes a promotion, so that I come back to the app.

## Scope

1. **Preferences** - stored per member; theme, text size, favorites, notifications flag.
2. **Notifications module** - push subscriptions and sending on `PromotionPublished`, at most one notification per member per day.
3. **Web** - preferences section on `/cuenta`, favorites first in the feed chips, dark theme and large text, service worker push handling.

## Out of Scope

- Email or WhatsApp notifications (IDEA-004), notifications for other events.

## Expected Deliverable

1. A member picks dark theme, large text and two favorite categories on `/cuenta`; the app applies them at once and on the next visit; favorites appear first in the feed chips.
2. With notifications on (Android Chrome, or an installed PWA on iOS 16.4+), publishing a promotion in a favorite category delivers one notification that opens the promotion.
3. A second promotion the same day in a favorite category doesn't notify again.
