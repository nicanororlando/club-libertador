// Shared by the k6 scripts: the members' access tokens (ACCESS_TOKENS, or the local demo accounts signed in through
// the local identity provider, DEC-010) and a retry for the routes limited per IP.
import http from 'k6/http';
import { fail, sleep } from 'k6';
import { randomBytes } from 'k6/crypto';
import { isLocal } from './target.js';

const rateLimitAttempts = 3;
// Setup signs in each local demo account once, even when it is both a member and an owner.
const localTokens = {};
/** A 429 that withRateLimitRetry() waits out isn't a failed request (`http_req_failed`); the retry's answer counts. */
export const rateLimitRetried = http.expectedStatuses({ min: 200, max: 399 }, 429);

/** Sends `send()` again after a 429, waiting out its Retry-After (the `sensitive` routes allow 5 per minute per IP). */
export function withRateLimitRetry(send) {
  let response = send();
  for (let attempt = 1; response.status === 429 && attempt < rateLimitAttempts; attempt++) {
    sleep(Number(response.headers['Retry-After'] || 60) + 1);
    response = send();
  }
  return response;
}

/** Signs in a local demo account (once per test run) and returns its access token. */
export function localToken(baseUrl, email, password) {
  if (localTokens[email]) {
    return localTokens[email];
  }
  const response = withRateLimitRetry(() =>
    http.post(`${baseUrl}/api/dev-auth/sign-in`, JSON.stringify({ email, password }), {
      headers: { 'Content-Type': 'application/json', Origin: baseUrl },
      tags: { name: 'sign-in' },
      responseCallback: rateLimitRetried,
    }),
  );
  if (response.status !== 200) {
    fail(`sign-in of ${email} answered ${response.status}`);
  }
  localTokens[email] = response.json('content.accessToken');
  return localTokens[email];
}

function list(value) {
  return (value || '')
    .split(',')
    .map((item) => item.trim())
    .filter(Boolean);
}

/**
 * Access tokens from `variable` (comma-separated; secret), or locally the demo accounts of `localVariable`
 * (default `localDefault`) signed in with LOCAL_DEMO_PASSWORD.
 */
export function accessTokens(baseUrl, variable, localVariable, localDefault) {
  const tokens = list(__ENV[variable]);
  if (tokens.length > 0) {
    return tokens;
  }
  if (!isLocal(baseUrl)) {
    fail(`${variable} is required outside the local stack`);
  }
  if (!__ENV.LOCAL_DEMO_PASSWORD) {
    fail('LOCAL_DEMO_PASSWORD is required to sign in the local demo accounts');
  }
  return list(__ENV[localVariable] || localDefault).map((email) =>
    localToken(baseUrl, email, __ENV.LOCAL_DEMO_PASSWORD),
  );
}

/** The entitled members: ACCESS_TOKENS, or locally LOCAL_ACCOUNTS (socio, comercio and premium @club.local). */
export function memberTokens(baseUrl) {
  return accessTokens(
    baseUrl,
    'ACCESS_TOKENS',
    'LOCAL_ACCOUNTS',
    'socio@club.local,comercio@club.local,premium@club.local',
  );
}

/** The business owners: OWNER_TOKENS, or locally LOCAL_OWNERS (comercio and premium @club.local). */
export function ownerTokens(baseUrl) {
  return accessTokens(baseUrl, 'OWNER_TOKENS', 'LOCAL_OWNERS', 'comercio@club.local,premium@club.local');
}

function hex(bytes) {
  return Array.from(new Uint8Array(randomBytes(bytes)), (byte) => byte.toString(16).padStart(2, '0')).join('');
}

function asJson(baseUrl, token) {
  return {
    headers: {
      'Content-Type': 'application/json',
      Origin: baseUrl,
      ...(token ? { Authorization: `Bearer ${token}` } : {}),
    },
    tags: { name: 'setup' },
  };
}

/**
 * Local only: `count` throwaway members (`auto-k6-…@example.com`, signed up through the local identity provider, 5 per
 * minute per IP) with a month of complimentary CUSTOMER access from the local admin (LOCAL_ADMIN, default
 * admin@club.local). deleteMembers() removes them in teardown, while their tokens (15 minutes) are still valid.
 */
export function localThrowawayMembers(baseUrl, count) {
  if (count <= 0) {
    return [];
  }
  const admin = localToken(baseUrl, __ENV.LOCAL_ADMIN || 'admin@club.local', __ENV.LOCAL_DEMO_PASSWORD);
  const tokens = [];
  for (let index = 0; index < count; index++) {
    const id = hex(8);
    const body = JSON.stringify({
      email: `auto-k6-${id}@example.com`,
      password: hex(16),
      name: `Auto k6 ${id.slice(0, 6)}`,
    });
    const signedUp = withRateLimitRetry(() =>
      http.post(`${baseUrl}/api/dev-auth/sign-up`, body, { ...asJson(baseUrl), responseCallback: rateLimitRetried }),
    );
    if (signedUp.status !== 201) {
      fail(`local sign-up answered ${signedUp.status}`);
    }
    const token = signedUp.json('content.accessToken');
    // The first authenticated request creates the member.
    const me = http.get(`${baseUrl}/api/v1/users/me`, asJson(baseUrl, token));
    if (me.status !== 200) {
      fail(`GET /users/me of a new member answered ${me.status}`);
    }
    const complimentary = JSON.stringify({ months: 1, plan: 'CUSTOMER' });
    const granted = http.post(
      `${baseUrl}/api/v1/admin/members/${encodeURIComponent(me.json('content.id'))}/complimentary`,
      complimentary,
      asJson(baseUrl, admin),
    );
    if (granted.status !== 200) {
      fail(`complimentary access answered ${granted.status}`);
    }
    tokens.push(token);
  }
  return tokens;
}

/** Deletes the throwaway members of localThrowawayMembers() (account deletion, as the member). */
export function deleteMembers(baseUrl, tokens) {
  for (const token of tokens) {
    const deleted = http.del(`${baseUrl}/api/v1/users/me`, JSON.stringify({ confirm: 'ELIMINAR' }), {
      ...asJson(baseUrl, token),
      tags: { name: 'teardown' },
    });
    if (deleted.status !== 202) {
      console.warn(`DELETE /users/me of a throwaway member answered ${deleted.status}`);
    }
  }
}
