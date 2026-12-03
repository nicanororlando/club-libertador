import { randomBytes } from 'node:crypto';
import type { APIRequestContext, APIResponse, PlaywrightWorkerArgs, TestInfo } from '@playwright/test';
import { usesLocalIdentity, type Environment } from '../config/environments';
import { SyntheticDataFactory, type DataFactory } from '../data/factory';
import {
  devAuthSession,
  loadWebConfig,
  newAuthorizedApiContext,
  signInWithUniversalLogin,
  withRateLimitRetry,
  type SignedInSession,
  type StorageState,
} from './auth';
import { newEnvironmentApiContext, sendEdgeAccessToOwnOrigin } from './edgeAccess';

/** A throwaway member: its own account, signed in, deleted after the test. */
export type SyntheticMember = {
  id: string;
  email: string;
  displayName: string;
  /** The member's API client (baseURL `{api}/`, bearer token). */
  request: APIRequestContext;
  /** The member's browser session (the `pageAs` fixture opens a page with it). */
  storageState: StorageState;
};

export type SyntheticCategory = { id: string; name: string; sortOrder: number };

export type ComplimentaryPlan = 'CUSTOMER' | 'BUSINESS' | 'PREMIUM';

export type SyntheticBusiness = { id: string; name: string; categoryId: string; categoryName: string };

/** A throwaway member with complimentary BUSINESS access and a registered business. */
export type SyntheticBusinessOwner = SyntheticMember & { business: SyntheticBusiness };

/** A paired counter phone (spec 18): its API client keeps the `__Host-cl_device` cookie and sends the web's Origin. */
export type CounterDevice = { id: string; name: string; businessName: string; request: APIRequestContext };

export interface ClubDataFactory extends DataFactory {
  member(): Promise<SyntheticMember>;
  /** Creates a category through the admin API; `admin` is the `adminRequest` fixture. */
  category(admin: APIRequestContext): Promise<SyntheticCategory>;
  /** Gives the member a plan for a month as complimentary access from the admin account (no Mercado Pago). */
  complimentary(admin: APIRequestContext, member: SyntheticMember, plan: ComplimentaryPlan): Promise<void>;
  /**
   * A member with complimentary BUSINESS access and a business registered in a random category; `member` reuses a
   * throwaway member from member() (a sign-up less) instead of creating one.
   */
  businessOwner(admin: APIRequestContext, member?: SyntheticMember): Promise<SyntheticBusinessOwner>;
  /** A counter phone's API client (baseURL `{api}/`, the web's `Origin`, its own cookie jar), not paired yet. */
  deviceClient(): Promise<APIRequestContext>;
  /** Pairs a counter phone with the owner's business through a one-time code; unpaired after the test. */
  counterDevice(owner: SyntheticBusinessOwner, name?: string): Promise<CounterDevice>;
}

type Dependencies = {
  env: Environment;
  playwright: PlaywrightWorkerArgs['playwright'];
  testInfo: TestInfo;
};

const auth0DatabaseConnection = 'Username-Password-Authentication';
/** The name prefix of the businesses businessOwner() registers, so readers can tell them from the environment's own. */
export const throwawayBusinessPrefix = 'Comercio Auto ';
const categoryNameMaxLength = 40;

async function expectStatus(response: APIResponse, allowed: number[], what: string): Promise<void> {
  if (!allowed.includes(response.status())) {
    throw new Error(`${what} answered ${response.status()}: ${(await response.text()).slice(0, 200)}`);
  }
}

/**
 * `POST /devices` (spec 18) from a counter phone's client. The route shares the `sensitive` limit with the local
 * sign-in and sign-up (5 per minute per IP), so it is sent again after a 429, honoring `Retry-After`.
 */
export function pairDevice(
  device: APIRequestContext,
  code: string,
  name: string,
  testInfo?: TestInfo,
): Promise<APIResponse> {
  return withRateLimitRetry(() => device.post('v1/devices', { data: { code, name } }), testInfo);
}

export class ApiDataFactory extends SyntheticDataFactory implements ClubDataFactory {
  constructor(private readonly deps: Dependencies) {
    super();
  }

  async member(): Promise<SyntheticMember> {
    const { env, playwright, testInfo } = this.deps;
    const email = `${this.id('member')}@example.com`;
    const displayName = `Auto ${email.slice('auto-member-'.length, 'auto-member-'.length + 8)}`;
    const password = randomBytes(24).toString('base64url');
    const { token, storageState } = usesLocalIdentity(env)
      ? await devAuthSession(playwright.request, env, 'sign-up', { email, password, name: displayName }, { testInfo })
      : await this.createAuth0Member(email, password, displayName);

    const request = await newAuthorizedApiContext(playwright.request, env, token);
    this.track(() => request.dispose());
    // The first authenticated request creates the member (members module).
    const me = await request.get('v1/users/me');
    await expectStatus(me, [200], 'GET /users/me of a new member');
    const { content } = (await me.json()) as { content: { id: string } };
    this.track(async () => {
      const deletion = await request.delete('v1/users/me', { data: { confirm: 'ELIMINAR' } });
      // 401 account_deleted / 409 deletion_in_progress: the test already deleted it.
      await expectStatus(deletion, [202, 401, 409], 'DELETE /users/me (cleanup)');
    });
    return { id: content.id, email, displayName, request, storageState };
  }

  async complimentary(admin: APIRequestContext, member: SyntheticMember, plan: ComplimentaryPlan): Promise<void> {
    // Deleting the member (its cleanup) ends the access.
    const response = await admin.post(`v1/admin/members/${encodeURIComponent(member.id)}/complimentary`, {
      data: { months: 1, plan },
    });
    await expectStatus(response, [200], `POST /admin/members/{id}/complimentary (${plan})`);
  }

  async businessOwner(admin: APIRequestContext, existing?: SyntheticMember): Promise<SyntheticBusinessOwner> {
    const member = existing ?? (await this.member());
    await this.complimentary(admin, member, 'BUSINESS');
    const categories = await member.request.get('v1/categories');
    await expectStatus(categories, [200], 'GET /categories');
    const listed = ((await categories.json()) as { content: { id: string; name: string }[] }).content;
    // Not the throwaway categories of category(), which other tests delete meanwhile.
    const all = listed.filter((item) => !item.name.startsWith('auto-'));
    // A random category: registrations touch their category in a transaction, and parallel tests on one category
    // conflict (club-api retries a WriteConflict only 3 times without backoff, then answers 500).
    const category = all[Math.floor(Math.random() * all.length)];
    if (!category) {
      throw new Error('businessOwner() needs a category (the seed creates them)');
    }
    // The business goes away with the member's personal data (account deletion).
    const registered = await member.request.post('v1/businesses', {
      data: {
        name: `${throwawayBusinessPrefix}${member.displayName.slice('Auto '.length)}`,
        categoryId: category.id,
        address: 'Av. San Martín 123, Libertador San Martín',
        phone: '+54 343 491-0000',
        hours: { MONDAY: '8 a 13 y 16 a 20', SATURDAY: '8 a 13' },
      },
    });
    await expectStatus(registered, [201], 'POST /businesses');
    const { content } = (await registered.json()) as { content: SyntheticBusiness };
    const { id, name, categoryId, categoryName } = content;
    return { ...member, business: { id, name, categoryId, categoryName } };
  }

  async deviceClient(): Promise<APIRequestContext> {
    const { env, playwright } = this.deps;
    // The device routes authenticate with a cookie, so unsafe methods must carry the web's Origin (as a browser does).
    const request = await newEnvironmentApiContext(playwright.request, env, {
      baseURL: `${env.api}/`,
      extraHTTPHeaders: { Origin: env.web },
    });
    this.track(() => request.dispose());
    return request;
  }

  async counterDevice(owner: SyntheticBusinessOwner, name?: string): Promise<CounterDevice> {
    const issued = await owner.request.post('v1/businesses/me/devices/pairing-codes');
    await expectStatus(issued, [201], 'POST /businesses/me/devices/pairing-codes');
    const { code } = ((await issued.json()) as { content: { code: string } }).content;
    const request = await this.deviceClient();
    const deviceName = name ?? `Caja ${this.id('device').slice(-8)}`;
    const paired = await pairDevice(request, code, deviceName, this.deps.testInfo);
    await expectStatus(paired, [201], 'POST /devices');
    const { deviceId, businessName } = (
      (await paired.json()) as { content: { deviceId: string; businessName: string } }
    ).content;
    this.track(async () => {
      const unpaired = await request.delete('v1/devices/me');
      // 401: already revoked (by the test, a suspension or the owner's deletion); 403: its business is hidden.
      await expectStatus(unpaired, [204, 401, 403], 'DELETE /devices/me (cleanup)');
    });
    return { id: deviceId, name: deviceName, businessName, request };
  }

  async category(admin: APIRequestContext): Promise<SyntheticCategory> {
    const name = this.id('cat').slice(0, categoryNameMaxLength);
    const sortOrder = 900 + Math.floor(Math.random() * 99);
    const response = await admin.post('v1/admin/categories', { data: { name, sortOrder } });
    await expectStatus(response, [201], 'POST /admin/categories');
    const { content } = (await response.json()) as { content: SyntheticCategory };
    this.track(async () => {
      const deletion = await admin.delete(`v1/admin/categories/${encodeURIComponent(content.id)}`);
      await expectStatus(deletion, [204, 404], 'DELETE /admin/categories (cleanup)');
    });
    return content;
  }

  /**
   * n2a only: creates the user with the automation-only Management API client (`AUTOMATION_AUTH0_MGMT_CLIENT_ID`/
   * `_SECRET`, on the tenant domain `AUTOMATION_AUTH0_MGMT_DOMAIN`) and signs it in through Universal Login.
   */
  private async createAuth0Member(email: string, password: string, name: string): Promise<SignedInSession> {
    const { env, playwright, testInfo } = this.deps;
    const domain = process.env.AUTOMATION_AUTH0_MGMT_DOMAIN?.trim();
    const clientId = process.env.AUTOMATION_AUTH0_MGMT_CLIENT_ID?.trim();
    const clientSecret = process.env.AUTOMATION_AUTH0_MGMT_CLIENT_SECRET?.trim();
    testInfo.skip(
      env.name !== 'n2a' || !domain || !clientId || !clientSecret,
      'Throwaway members need the automation Management API client (n2a only)',
    );

    const management = await playwright.request.newContext({ baseURL: `https://${domain}/` });
    this.track(() => management.dispose());
    const grant = await management.post('oauth/token', {
      data: {
        grant_type: 'client_credentials',
        client_id: clientId,
        client_secret: clientSecret,
        audience: `https://${domain}/api/v2/`,
      },
    });
    await expectStatus(grant, [200], 'Auth0 client credentials');
    const { access_token: managementToken } = (await grant.json()) as { access_token: string };
    const authorization = { Authorization: `Bearer ${managementToken}` };

    const created = await management.post('api/v2/users', {
      headers: authorization,
      data: { connection: auth0DatabaseConnection, email, password, name, email_verified: true },
    });
    await expectStatus(created, [201], 'Auth0 create user');
    const { user_id: userId } = (await created.json()) as { user_id: string };
    // A backstop: account deletion also removes the Auth0 user.
    this.track(async () => {
      const deletion = await management.delete(`api/v2/users/${encodeURIComponent(userId)}`, {
        headers: authorization,
      });
      await expectStatus(deletion, [204, 404], 'Auth0 delete user (cleanup)');
    });

    const { auth0Domain } = await loadWebConfig(playwright.request, env);
    const browser = await playwright.chromium.launch();
    try {
      const context = await browser.newContext({ baseURL: env.web });
      // Universal Login runs on the Auth0 domain: the edge access headers go to the web's own origin only.
      await sendEdgeAccessToOwnOrigin(context, env);
      const page = await context.newPage();
      const token = await signInWithUniversalLogin(page, env, { email, password }, auth0Domain ?? '');
      return { token, storageState: await context.storageState() };
    } finally {
      await browser.close();
    }
  }
}
