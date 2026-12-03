import type { BrowserContext, Route, TestInfo } from '@playwright/test';
import { withRateLimitRetry } from './auth';

// The routes of the `sensitive` policy (5 per minute per IP).
const rateLimitedActions = new Set(['sign-in', 'sign-up', 'sign-out']);

/**
 * Local stack only (DEC-010). The API limits sign-in, sign-up and sign-out of the local identity provider to 5 requests
 * per minute per IP, so a full run can hit it: the broker sends those again after a 429, honoring `Retry-After`. The
 * session restore on every page load (`POST /api/dev-auth/session`, 60 per minute per IP) reaches the API untouched,
 * with the session cookie the context holds.
 */
export class LocalSessionBroker {
  constructor(private readonly testInfo?: TestInfo) {}

  async attach(context: BrowserContext, webOrigin: string): Promise<void> {
    await context.route(`${webOrigin}/api/dev-auth/*`, (route) => this.handle(route));
  }

  private async handle(route: Route): Promise<void> {
    const action = new URL(route.request().url()).pathname.split('/').pop() ?? '';
    if (!rateLimitedActions.has(action)) {
      await route.fallback();
      return;
    }
    await route.fulfill({ response: await withRateLimitRetry(() => route.fetch(), this.testInfo) });
  }
}
