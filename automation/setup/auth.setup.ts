import { usesLocalIdentity, type Environment } from '../config/environments';
import {
  credentialsFor,
  devAuthToken,
  loadWebConfig,
  newAuthorizedApiContext,
  renewDevAuthSession,
  saveToken,
  signInWithUniversalLogin,
  storageStatePath,
  type AccessToken,
  type Credentials,
  type Role,
} from '../fixtures/auth';
import { expect, test, type APIRequest, type Page, type TestInfo } from '../fixtures/test';

// Signs in each automation account once per run: .auth/{env}/{role}.json (storage state: locally the identity
// provider's session cookie, elsewhere Auth0's) and .auth/{env}/{role}-token.json (API token), both git-ignored. Locally
// (DEC-010) a saved session is renewed with POST /api/dev-auth/session (60 per minute per IP) instead of signing in
// again, because sign-in is rate limited (5 per minute per IP).
test.describe.configure({ mode: 'serial' });

type Me = { email: string; isAdmin: boolean };

type SignInContext = { env: Environment; requests: APIRequest; page: Page; testInfo: TestInfo };

async function currentMember(env: Environment, requests: APIRequest, token: AccessToken): Promise<Me | undefined> {
  const request = await newAuthorizedApiContext(requests, env, token);
  try {
    const response = await request.get('v1/users/me');
    return response.ok() ? ((await response.json()) as { content: Me }).content : undefined;
  } finally {
    await request.dispose();
  }
}

async function signIn(context: SignInContext, role: Role, credentials: Credentials): Promise<AccessToken> {
  const { env, requests, page, testInfo } = context;
  if (usesLocalIdentity(env)) {
    const statePath = storageStatePath(env, role);
    const renewed = await renewDevAuthSession(requests, env, statePath);
    if (renewed && (await currentMember(env, requests, renewed))?.email === credentials.email) {
      return renewed;
    }
    const { email, password } = credentials;
    return devAuthToken(requests, env, 'sign-in', { email, password }, { testInfo, storageStatePath: statePath });
  }
  const { auth0Domain } = await loadWebConfig(requests, env);
  expect(auth0Domain, 'auth0Domain in /config.json').toBeTruthy();
  const token = await signInWithUniversalLogin(page, env, credentials, auth0Domain ?? '');
  await page.context().storageState({ path: storageStatePath(env, role) });
  return token;
}

function requireCredentials(env: Environment, role: Role): Credentials {
  // Setup projects run even when --grep excludes their tags; prod has no Auth0 tenant before go-live.
  test.skip(env.name === 'prod' && process.env.PROD_BACKEND_ENABLED !== 'true', 'Prod backend not live yet');
  const credentials = credentialsFor(env, role);
  const variables = role === 'admin' ? 'AUTOMATION_ADMIN_USER/_PASSWORD/_TOTP_SECRET' : 'AUTOMATION_USER/_PASSWORD';
  test.skip(!credentials && !usesLocalIdentity(env), `${variables} not set for ${env.name}`);
  if (!credentials) {
    throw new Error('Set LOCAL_DEMO_PASSWORD (the local demo accounts password) in automation/.env.local');
  }
  return credentials;
}

test(
  'signs in the admin account',
  { tag: ['@smoke', '@regression', '@backend'] },
  async ({ env, playwright, page }, testInfo) => {
    test.skip(env.readonly, 'Read-only environments never use an admin account');
    const credentials = requireCredentials(env, 'admin');
    const token = await signIn({ env, requests: playwright.request, page, testInfo }, 'admin', credentials);

    const me = await currentMember(env, playwright.request, token);
    expect(me?.isAdmin, `${credentials.email} must be an admin (BOOTSTRAP_ADMIN_EMAIL or /admin/socios)`).toBe(true);
    await saveToken(env, 'admin', token);

    if (usesLocalIdentity(env)) {
      // Idempotent: creates the demo accounts and categories the local suite uses (spec 12).
      const admin = await newAuthorizedApiContext(playwright.request, env, token);
      try {
        expect((await admin.post('v1/admin/seed')).status()).toBe(200);
      } finally {
        await admin.dispose();
      }
    }
  },
);

test(
  'signs in the member account',
  { tag: ['@smoke', '@regression', '@readonly', '@backend'] },
  async ({ env, playwright, page }, testInfo) => {
    const credentials = requireCredentials(env, 'member');
    const token = await signIn({ env, requests: playwright.request, page, testInfo }, 'member', credentials);

    expect((await currentMember(env, playwright.request, token))?.email).toBe(credentials.email);
    await saveToken(env, 'member', token);
  },
);
