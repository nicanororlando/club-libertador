import { existsSync } from 'node:fs';
import { mkdir, readFile, writeFile } from 'node:fs/promises';
import path from 'node:path';
import { setTimeout as delay } from 'node:timers/promises';
import type { APIRequest, APIRequestContext, APIResponse, Page, TestInfo } from '@playwright/test';
import { generate } from 'otplib';
import { usesLocalIdentity, type Environment, type WebRuntimeConfig } from '../config/environments';
import { newEnvironmentApiContext } from './edgeAccess';

export type Role = 'member' | 'admin';

export type AccessToken = { accessToken: string; expiresAt: string };

export type Credentials = { email: string; password: string; totpSecret?: string };

/** The demo accounts of the local seed (POST /api/v1/admin/seed, DEC-010); they share LOCAL_DEMO_PASSWORD. */
const localDemoAccounts: Record<Role, string> = { member: 'socio@club.local', admin: 'admin@club.local' };

const authDirectory = path.resolve(__dirname, '..', '.auth');
const freshForMs = 5 * 60_000;

export function storageStatePath(env: Environment, role: Role): string {
  return path.join(authDirectory, env.name, `${role}.json`);
}

function tokenPath(env: Environment, role: Role): string {
  return path.join(authDirectory, env.name, `${role}-token.json`);
}

/**
 * The account of each role: `AUTOMATION_USER`/`AUTOMATION_PASSWORD` (member) and `AUTOMATION_ADMIN_USER`/`_PASSWORD`/
 * `_TOTP_SECRET` (admin, n2a only). Locally they default to the demo accounts with `LOCAL_DEMO_PASSWORD`.
 */
export function credentialsFor(
  env: Environment,
  role: Role,
  variables: NodeJS.ProcessEnv = process.env,
): Credentials | undefined {
  const prefix = role === 'admin' ? 'AUTOMATION_ADMIN' : 'AUTOMATION';
  const local = usesLocalIdentity(env);
  const email = variables[`${prefix}_USER`]?.trim() || (local ? localDemoAccounts[role] : undefined);
  const password =
    variables[`${prefix}_PASSWORD`]?.trim() || (local ? variables.LOCAL_DEMO_PASSWORD?.trim() : undefined);
  if (!email || !password) {
    return undefined;
  }
  const totpSecret = role === 'admin' && !local ? variables.AUTOMATION_ADMIN_TOTP_SECRET?.trim() : undefined;
  return { email, password, ...(totpSecret ? { totpSecret } : {}) };
}

export function toAccessToken(content: unknown, now: number = Date.now()): AccessToken {
  const { accessToken, expiresIn } = (content ?? {}) as { accessToken?: unknown; expiresIn?: unknown };
  if (typeof accessToken !== 'string' || typeof expiresIn !== 'number') {
    throw new Error('the identity provider answered without an access token');
  }
  return { accessToken, expiresAt: new Date(now + expiresIn * 1000).toISOString() };
}

export function secondsLeft(token: AccessToken, now: number = Date.now()): number {
  return Math.floor((Date.parse(token.expiresAt) - now) / 1000);
}

export function isFresh(token: AccessToken, minimumMs: number = freshForMs, now: number = Date.now()): boolean {
  return Date.parse(token.expiresAt) - now > minimumMs;
}

export async function saveToken(env: Environment, role: Role, token: AccessToken): Promise<void> {
  await mkdir(path.dirname(tokenPath(env, role)), { recursive: true });
  await writeFile(tokenPath(env, role), JSON.stringify(token), { encoding: 'utf8', mode: 0o600 });
}

/** The token the setup project stored for a role, or `undefined` when there is none. */
export async function readToken(env: Environment, role: Role): Promise<AccessToken | undefined> {
  try {
    return JSON.parse(await readFile(tokenPath(env, role), 'utf8')) as AccessToken;
  } catch {
    return undefined;
  }
}

export async function loadToken(env: Environment, role: Role): Promise<AccessToken> {
  const token = await readToken(env, role);
  if (!token || !isFresh(token, 60_000)) {
    throw new Error(`No fresh ${role} token in .auth/${env.name}: run the setup project (setup/auth.setup.ts) first`);
  }
  return token;
}

export function newAuthorizedApiContext(
  factory: APIRequest,
  env: Environment,
  token: AccessToken,
): Promise<APIRequestContext> {
  return newEnvironmentApiContext(factory, env, {
    baseURL: `${env.api}/`,
    extraHTTPHeaders: { Authorization: `Bearer ${token.accessToken}` },
  });
}

const webConfigs = new Map<string, Promise<WebRuntimeConfig>>();

/** The web's `/config.json` of the environment (Auth0 tenant domain), fetched once per worker. */
export function loadWebConfig(factory: APIRequest, env: Environment): Promise<WebRuntimeConfig> {
  let config = webConfigs.get(env.web);
  if (!config) {
    config = fetchWebConfig(factory, env);
    webConfigs.set(env.web, config);
  }
  return config;
}

async function fetchWebConfig(factory: APIRequest, env: Environment): Promise<WebRuntimeConfig> {
  const request = await newEnvironmentApiContext(factory, env);
  try {
    const response = await request.get(`${env.web}/config.json`);
    if (!response.ok()) {
      throw new Error(`GET ${env.web}/config.json answered ${response.status()}`);
    }
    return (await response.json()) as WebRuntimeConfig;
  } finally {
    await request.dispose();
  }
}

// Parallel workers share the window, so one call may lose it a few times in a row.
const maxRateLimitAttempts = 6;

function retryAfterMs(header: string | undefined): number {
  const seconds = Number(header);
  return Math.min(Math.max(Number.isFinite(seconds) && seconds > 0 ? seconds * 1000 : 60_000, 1000), 61_000) + 250;
}

/**
 * Sends a local identity provider request again after a 429, honoring `Retry-After` (bounded: 6 attempts). The API
 * limits sign-in, sign-up and sign-out with the `sensitive` policy (5 per minute per IP), so a full local run can hit
 * it; the test's timeout grows by the wait.
 */
export async function withRateLimitRetry(send: () => Promise<APIResponse>, testInfo?: TestInfo): Promise<APIResponse> {
  for (let attempt = 1; ; attempt++) {
    const response = await send();
    if (response.status() !== 429 || attempt === maxRateLimitAttempts) {
      return response;
    }
    const waitMs = retryAfterMs(response.headers()['retry-after']);
    if (testInfo && testInfo.timeout > 0) {
      testInfo.setTimeout(testInfo.timeout + waitMs);
    }
    await delay(waitMs);
  }
}

async function errorCode(response: APIResponse): Promise<string> {
  try {
    const body = (await response.json()) as { errors?: { code?: string }[] };
    return body.errors?.[0]?.code ?? 'no error code';
  } catch {
    return 'no JSON body';
  }
}

type DevAuthOptions = {
  testInfo?: TestInfo;
  /** Saves the session cookie (`__Host-club-dev-session`) there, as Playwright storage state for browser contexts. */
  storageStatePath?: string;
};

// The cookie routes check Origin like a browser would send it.
function newDevAuthContext(factory: APIRequest, env: Environment, storageState?: string): Promise<APIRequestContext> {
  return newEnvironmentApiContext(factory, env, {
    extraHTTPHeaders: { Origin: env.web },
    ...(storageState ? { storageState } : {}),
  });
}

/** Playwright storage state (cookies and local storage) that signs a browser context in. */
export type StorageState = Awaited<ReturnType<APIRequestContext['storageState']>>;

/** A signed-in account: its API token and the browser storage state of its session. */
export type SignedInSession = { token: AccessToken; storageState: StorageState };

/**
 * Signs in (or up) with the API's local identity provider (DEC-010); only the local stack has it. Returns the access
 * token and the session cookie (`__Host-club-dev-session`) as storage state for browser contexts.
 */
export async function devAuthSession(
  factory: APIRequest,
  env: Environment,
  action: 'sign-in' | 'sign-up',
  body: { email: string; password: string; name?: string },
  options: DevAuthOptions = {},
): Promise<SignedInSession> {
  const request = await newDevAuthContext(factory, env);
  try {
    const response = await withRateLimitRetry(
      () => request.post(`${env.web}/api/dev-auth/${action}`, { data: body }),
      options.testInfo,
    );
    if (!response.ok()) {
      throw new Error(`POST /api/dev-auth/${action} answered ${response.status()} (${await errorCode(response)})`);
    }
    const { content } = (await response.json()) as { content?: unknown };
    if (options.storageStatePath) {
      await mkdir(path.dirname(options.storageStatePath), { recursive: true });
    }
    const storageState = await request.storageState(
      options.storageStatePath ? { path: options.storageStatePath } : undefined,
    );
    return { token: toAccessToken(content), storageState };
  } finally {
    await request.dispose();
  }
}

/** {@link devAuthSession}'s access token. */
export async function devAuthToken(
  factory: APIRequest,
  env: Environment,
  action: 'sign-in' | 'sign-up',
  body: { email: string; password: string; name?: string },
  options: DevAuthOptions = {},
): Promise<AccessToken> {
  return (await devAuthSession(factory, env, action, body, options)).token;
}

/**
 * Renews the access token from a session cookie saved by {@link devAuthToken} (`POST /api/dev-auth/session`, 60 per
 * minute per IP); `undefined` when there is no saved session or it ended.
 */
export async function renewDevAuthSession(
  factory: APIRequest,
  env: Environment,
  statePath: string,
): Promise<AccessToken | undefined> {
  if (!existsSync(statePath)) {
    return undefined;
  }
  const request = await newDevAuthContext(factory, env, statePath);
  try {
    const response = await request.post(`${env.web}/api/dev-auth/session`);
    return response.ok() ? toAccessToken(((await response.json()) as { content?: unknown }).content) : undefined;
  } finally {
    await request.dispose();
  }
}

function continueButton(page: Page) {
  return page.getByRole('button', { name: /^(continuar|continue)$/i });
}

/**
 * Signs in through Auth0 Universal Login (n2a, prod): from the web's "Ingresar", email and password (identifier-first
 * or not) and, for admins, the OTP challenge. Returns the API access token the web obtained.
 */
export async function signInWithUniversalLogin(
  page: Page,
  env: Environment,
  credentials: Credentials,
  auth0Domain: string,
): Promise<AccessToken> {
  const tokenUrl = `https://${auth0Domain}/oauth/token`;
  const tokenResponse = page.waitForResponse(
    (response) => response.request().method() === 'POST' && response.url() === tokenUrl && response.ok(),
    { timeout: 60_000 },
  );
  await page.goto('/');
  await page.getByRole('banner').getByRole('button', { name: 'Ingresar' }).click();
  await page.waitForURL((url) => url.hostname === auth0Domain);

  const email = page.getByRole('textbox', { name: /correo|email/i });
  const password = page.getByLabel(/^(contraseña|password)\*?$/i);
  await email.fill(credentials.email);
  if ((await password.count()) === 0) {
    await continueButton(page).click();
  }
  await password.fill(credentials.password);
  await continueButton(page).click();
  if (credentials.totpSecret) {
    await page.getByRole('textbox', { name: /código|code/i }).fill(await generate({ secret: credentials.totpSecret }));
    await continueButton(page).click();
  }

  const response = await tokenResponse;
  const { access_token: accessToken, expires_in: expiresIn } = (await response.json()) as {
    access_token?: unknown;
    expires_in?: unknown;
  };
  await page.waitForURL((url) => url.origin === new URL(env.web).origin);
  return toAccessToken({ accessToken, expiresIn });
}
