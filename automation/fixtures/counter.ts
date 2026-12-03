import type { APIRequestContext, APIResponse, BrowserContext, TestInfo } from '@playwright/test';
import type { Environment } from '../config/environments';
import { withRateLimitRetry } from './auth';
import type { CounterDevice, SyntheticBusinessOwner } from './dataFactory';
import { edgeAccessOverrides } from './edgeAccess';
import { expect } from './test';

/** What the member's screen shows (spec 17): the QR link's token and the two words. */
export type LiveCredential = { qrUrl: string; token: string; words: [string, string]; memberDisplayName: string };

export type RedemptionLimit = 'NONE' | 'ONCE_PER_DAY' | 'ONCE_PER_PROMOTION';

/** `POST /redemptions` 201 (spec 18). */
export type RedemptionResult = {
  id: string;
  memberDisplayName: string;
  promotionTitle: string;
  redeemedAt: string;
  method: 'QR' | 'WORDS';
};

const dayMs = 24 * 60 * 60_000;
// The owner's entitlement makes the business visible a few seconds later (members events through the outbox).
export const visibility = { timeout: 30_000 };

export async function contentOf<T>(response: APIResponse): Promise<T> {
  return ((await response.json()) as { content: T }).content;
}

/** The envelope of an error: exactly one error with `code`. */
export async function errorOf(response: APIResponse, status: number, code: string): Promise<void> {
  expect(response.status()).toBe(status);
  expect(await response.json()).toEqual({ errors: [expect.objectContaining({ code })] });
}

/** A credential of the member (`POST /users/me/credential`, 12 per minute per member). */
export async function issueCredential(member: APIRequestContext): Promise<LiveCredential> {
  const response = await member.post('v1/users/me/credential');
  expect(response.status(), 'POST /users/me/credential').toBe(201);
  const { qrUrl, words, memberDisplayName } = await contentOf<{
    qrUrl: string;
    words: [string, string];
    memberDisplayName: string;
  }>(response);
  const token = new URL(qrUrl).pathname.replace(/^\/r\//, '');
  return { qrUrl, token, words, memberDisplayName };
}

export function redeem(
  device: APIRequestContext,
  body: { token?: string; words?: readonly string[] },
): Promise<APIResponse> {
  return device.post('v1/redemptions', { data: body });
}

export async function expectRedeemed(
  response: APIResponse,
  expected: Pick<RedemptionResult, 'memberDisplayName' | 'promotionTitle' | 'method'>,
): Promise<RedemptionResult> {
  expect(response.status(), 'POST /redemptions').toBe(201);
  const result = await contentOf<RedemptionResult>(response);
  // Exactly the documented fields: the display name, never the member's email, id or plan.
  expect(result).toEqual({ id: expect.any(String), redeemedAt: expect.any(String), ...expected });
  return result;
}

export function promotionBody(title: string, redemptionLimit?: RedemptionLimit) {
  return {
    title,
    description: 'Mostrando la credencial del club en la caja. No acumulable con otras promociones.',
    expiresAt: new Date(Date.now() + 30 * dayMs).toISOString(),
    ...(redemptionLimit ? { redemptionLimit } : {}),
  };
}

/** The owner publishes a promotion; returns its id. */
export async function publish(
  owner: SyntheticBusinessOwner,
  title: string,
  redemptionLimit?: RedemptionLimit,
): Promise<string> {
  const response = await owner.request.post('v1/businesses/me/promotion', {
    data: promotionBody(title, redemptionLimit),
  });
  expect(response.status(), 'POST /businesses/me/promotion').toBe(201);
  return (await contentOf<{ id: string }>(response)).id;
}

/** Waits until the device's business is visible with its promotion (`GET /devices/me`), so the counter can redeem. */
export async function untilCounterReady(device: CounterDevice, promotionTitle: string): Promise<void> {
  await expect
    .poll(async () => {
      const response = await device.request.get('v1/devices/me');
      return response.ok() ? (await contentOf<{ promotion: { title: string } | null }>(response)).promotion : null;
    }, visibility)
    .toMatchObject({ title: promotionTitle });
}

/**
 * A shop phone's browser context pairs through `POST /devices`, which shares the `sensitive` limit (5 per minute per IP)
 * with sign-ups: the context sends it again after a 429, honoring `Retry-After`, like `pairDevice()` does for the API.
 */
export async function retryPairingAfterRateLimit(
  context: BrowserContext,
  env: Environment,
  testInfo?: TestInfo,
): Promise<void> {
  await context.route(`${env.web}/api/v1/devices`, async (route) => {
    if (route.request().method() !== 'POST') {
      await route.fallback();
      return;
    }
    // This handler runs before the edge access route and fetches by itself, so it adds the own-origin headers.
    const overrides = edgeAccessOverrides(env, route.request());
    await route.fulfill({ response: await withRateLimitRetry(() => route.fetch(overrides), testInfo) });
  });
}

/** The business date (YYYY-MM-DD in Buenos Aires) of `at`: the API's "today" and its report filters. */
export function businessDate(at: number = Date.now()): string {
  return new Intl.DateTimeFormat('en-CA', { timeZone: 'America/Argentina/Buenos_Aires' }).format(new Date(at));
}

/** A short unique part of a throwaway member's name, for titles that tests search by. */
export function tokenOf(member: { displayName: string }): string {
  return member.displayName.slice('Auto '.length);
}
