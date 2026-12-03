// Shared by the k6 scripts: the member flows (browsing the promotions, renewing the credential, redeeming at a counter
// phone), so the single-flow scripts and the capacity suite (perf/suite.js) send the same requests with the same names
// and checks.
import http from 'k6/http';
import { check, fail, sleep } from 'k6';
import { rateLimitRetried, withRateLimitRetry } from './accounts.js';
import { edgeAccessHeaders } from './target.js';

const edgeHeaders = edgeAccessHeaders();
const feedPath = '/api/v1/promotions';
// The Playwright suite's throwaway businesses come and go during a run.
const throwawayPrefix = 'Comercio Auto ';
const deviceCookie = '__Host-cl_device';
// v1.{jti}.{expUnix}.{sig}: the QR link's token.
const qrToken = /\/r\/v1\.[A-Za-z0-9_-]{22}\.\d{10}\.[A-Za-z0-9_-]{22}$/;

/** Request params with the member's token and the request's `name` tag (the thresholds' key). */
export function authorized(token, name) {
  return { headers: { ...edgeHeaders, Authorization: `Bearer ${token}` }, tags: { name } };
}

/** A pause of `seconds` on average (half to one and a half times), like a person reading. */
export function think(seconds) {
  sleep(seconds * (0.5 + Math.random()));
}

function pick(items) {
  return items[Math.floor(Math.random() * items.length)];
}

/** What the search ignores: case and accents ("Panadería" → "panaderia"). */
function searchKey(text) {
  return text
    .normalize('NFD')
    .replace(/[\u0300-\u036f]/g, '')
    .toLowerCase();
}

/** Reads what the environment has (seed data) once: promotion ids, their categories and search terms. */
export function readCatalog(baseUrl, token) {
  const feed = http.get(`${baseUrl}${feedPath}?limit=50`, authorized(token, 'setup'));
  if (feed.status !== 200) {
    fail(`GET ${feedPath} answered ${feed.status}: is the first member entitled?`);
  }
  // The environment's own promotions, not the throwaway ones the Playwright suite publishes and deletes.
  const promotions = feed.json('content').filter((promotion) => !promotion.businessName.startsWith(throwawayPrefix));
  if (promotions.length === 0) {
    fail('No visible promotions: run the seed first');
  }
  const queries = new Set(['auto-k6-sin-resultados']);
  for (const promotion of promotions) {
    queries.add(searchKey(promotion.businessName.split(' ').slice(-1)[0]));
    queries.add(searchKey(promotion.title.split(' ').slice(0, 2).join(' ')));
  }
  return {
    promotionIds: promotions.map((promotion) => promotion.id),
    categoryIds: [...new Set(promotions.map((promotion) => promotion.categoryId))],
    queries: [...queries],
  };
}

function expectPage(response) {
  check(response, {
    'feed answers 200': (r) => r.status === 200,
    'feed has a page': (r) => r.status === 200 && Array.isArray(r.json('content')),
  });
}

/** One member browsing: the feed, a category, a search and a promotion's detail, with think time after each. */
export function browse(baseUrl, token, catalog, thinkSeconds) {
  expectPage(http.get(`${baseUrl}${feedPath}?limit=20`, authorized(token, 'feed')));
  think(thinkSeconds);
  const categoryId = encodeURIComponent(pick(catalog.categoryIds));
  expectPage(http.get(`${baseUrl}${feedPath}?categoryId=${categoryId}&limit=20`, authorized(token, 'category')));
  think(thinkSeconds);
  const query = encodeURIComponent(pick(catalog.queries));
  expectPage(http.get(`${baseUrl}${feedPath}?q=${query}&limit=20`, authorized(token, 'search')));
  think(thinkSeconds);
  const detail = http.get(
    `${baseUrl}${feedPath}/${encodeURIComponent(pick(catalog.promotionIds))}`,
    authorized(token, 'detail'),
  );
  check(detail, { 'detail answers 200': (r) => r.status === 200 });
  think(thinkSeconds);
}

/** `POST /users/me/credential` (12 per minute per member), checked like the app reads it. */
export function issueCredential(baseUrl, token) {
  const response = http.post(`${baseUrl}/api/v1/users/me/credential`, null, authorized(token, 'credential'));
  check(response, {
    'credential answers 201': (r) => r.status === 201,
    'credential has a QR and two words': (r) =>
      r.status === 201 && qrToken.test(r.json('content.qrUrl')) && r.json('content.words').length === 2,
  });
  return response;
}

/** A counter phone's request: its device cookie and the web's Origin (the device routes check it). */
function asDevice(baseUrl, cookie, name, extraTags = {}) {
  return {
    headers: { ...edgeHeaders, 'Content-Type': 'application/json', Origin: baseUrl },
    cookies: { [deviceCookie]: { value: cookie, replace: true } },
    tags: { name, ...extraTags },
  };
}

/** Pairs a synthetic counter phone with the owner's business (one-time code); returns its device cookie. */
export function pairDevice(baseUrl, ownerToken, label) {
  const issued = http.post(
    `${baseUrl}/api/v1/businesses/me/devices/pairing-codes`,
    null,
    authorized(ownerToken, 'setup'),
  );
  if (issued.status !== 201) {
    fail(`POST pairing-codes answered ${issued.status} (10 per hour per owner)`);
  }
  const body = JSON.stringify({ code: issued.json('content.code'), name: label });
  const paired = withRateLimitRetry(() =>
    http.post(`${baseUrl}/api/v1/devices`, body, {
      headers: { ...edgeHeaders, 'Content-Type': 'application/json', Origin: baseUrl },
      tags: { name: 'setup' },
      responseCallback: rateLimitRetried,
    }),
  );
  const cookie = paired.status === 201 ? paired.cookies[deviceCookie]?.[0]?.value : undefined;
  if (!cookie) {
    fail(`POST /devices answered ${paired.status} (a business holds 20 phones)`);
  }
  const current = http.get(`${baseUrl}/api/v1/devices/me`, asDevice(baseUrl, cookie, 'setup'));
  if (current.status !== 200 || !current.json('content.promotion')) {
    fail(`The phone's business needs a visible promotion (GET /devices/me answered ${current.status})`);
  }
  return cookie;
}

/** The member issues a credential and the phone redeems it, by QR or by the two words. */
export function redeemAtCounter(baseUrl, memberToken, device, byWords) {
  const credential = http.post(`${baseUrl}/api/v1/users/me/credential`, null, authorized(memberToken, 'credential'));
  if (!check(credential, { 'credential answers 201': (r) => r.status === 201 })) {
    return;
  }
  const body = byWords
    ? { words: credential.json('content.words') }
    : { token: credential.json('content.qrUrl').split('/r/')[1] };
  const redemption = http.post(
    `${baseUrl}/api/v1/redemptions`,
    JSON.stringify(body),
    asDevice(baseUrl, device, 'redeem', { method: byWords ? 'WORDS' : 'QR' }),
  );
  check(redemption, { 'redemption answers 201': (r) => r.status === 201 });
}

/** Unpairs the phones, so runs don't fill the businesses' 20 phones. */
export function unpairDevices(baseUrl, devices) {
  for (const cookie of devices) {
    http.del(`${baseUrl}/api/v1/devices/me`, null, asDevice(baseUrl, cookie, 'teardown'));
  }
}
