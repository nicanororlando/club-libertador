// k6 capacity suite (spec 23): the members' traffic mix at the expected peak, in one run. Never targets prod.
//   60% browse (feed, category, search and promotion detail, with think time), 25% credential refresh (/credencial open,
//   every REFRESH_SECONDS), 10% GET /users/me (opening the app), 5% redemption (a credential redeemed at a counter
//   phone, alternately by QR and by words, every ITERATION_SECONDS).
// Default 200 VUs × 10 minutes. Thresholds (delivery.md › Observability & performance): feed, category, search, detail
// and me p95 < 500 ms; credential and redemption p95 < 300 ms; failures < 1% per scenario.
//
// n2a, after seeding the capacity profile (10,000 members, 150 businesses, 140 promotions, 50,000 redemptions):
//   k6 run -e BASE_URL=https://n2a.clublibertador.com -e ACCESS_TOKENS=... -e OWNER_TOKENS=... \
//     -e EDGE_ACCESS_HEADER=... -e EDGE_ACCESS_TOKEN=... [-e SEED_PROFILE=capacity -e ADMIN_TOKEN=...] perf/suite.js
// Local (DEC-010 identity provider; the demo accounts plus as many throwaway members as the limits need):
//   k6 run -e VUS=40 -e DURATION=2m -e BASE_URL=http://localhost:5173 -e LOCAL_DEMO_PASSWORD=... \
//     [-e SEED_PROFILE=capacity] perf/suite.js
//
// Members: the API allows 12 credentials and 300 requests per minute per member, so each scenario takes its members in
// turns (by iteration): redemption needs one member per VU (10 credentials a minute each), credential refresh one per
// 4 VUs at 25 s, and the browse and me traffic is spread over all of them (about 30 requests per VU a minute). 200 VUs
// need at least 22 ACCESS_TOKENS; locally the missing ones are throwaway members, created in setup (sign-up allows 5 per
// minute per IP) and deleted in teardown. Phones: one per 3 redemption VUs (30 redemptions per minute per phone).
import exec from 'k6/execution';
import http from 'k6/http';
import { check, fail, sleep } from 'k6';
import { deleteMembers, localThrowawayMembers, localToken, memberTokens, ownerTokens } from './lib/accounts.js';
import {
  authorized,
  browse,
  issueCredential,
  pairDevice,
  readCatalog,
  redeemAtCounter,
  think,
  unpairDevices,
} from './lib/flows.js';
import { isLocal, targetBaseUrl } from './lib/target.js';

const baseUrl = targetBaseUrl('perf/suite.js');
const totalVus = Number(__ENV.VUS || 200);
const duration = __ENV.DURATION || '10m';
const thinkSeconds = Number(__ENV.THINK_TIME || 2);
const refreshSeconds = Number(__ENV.REFRESH_SECONDS || 25);
const iterationSeconds = Number(__ENV.ITERATION_SECONDS || 6);
// Safety margins under the per-member limits (12 credentials, 300 requests a minute).
const credentialsPerMemberMinute = 10;
const requestsPerMemberMinute = 250;
// One browse iteration (4 requests) or one me request per 2 s of think time on average: about 30 requests a minute.
const requestsPerVuMinute = 30;
const redemptionsPerPhoneMinute = 30;

function split(total) {
  const browseVus = Math.round(total * 0.6);
  const credentialVus = Math.round(total * 0.25);
  const meVus = Math.round(total * 0.1);
  return {
    browse: browseVus,
    credential: credentialVus,
    me: meVus,
    redemption: Math.max(1, total - browseVus - credentialVus - meVus),
  };
}

const vus = split(totalVus);
const redemptionMembers = Math.ceil((vus.redemption * (60 / iterationSeconds)) / credentialsPerMemberMinute);
const credentialMembers = Math.ceil((vus.credential * (60 / refreshSeconds)) / credentialsPerMemberMinute);
const defaultLimitMembers = Math.ceil(((vus.browse + vus.me) * requestsPerVuMinute) / requestsPerMemberMinute);
const membersNeeded = Math.max(redemptionMembers + credentialMembers, defaultLimitMembers);
const phonesNeeded = Math.ceil((vus.redemption * (60 / iterationSeconds)) / redemptionsPerPhoneMinute);

function scenario(execName, scenarioVus) {
  return { executor: 'constant-vus', exec: execName, vus: scenarioVus, duration, gracefulStop: '30s' };
}

export const options = {
  scenarios: {
    browse: scenario('browseScenario', vus.browse),
    credential: scenario('credentialScenario', vus.credential),
    me: scenario('meScenario', vus.me),
    redemption: scenario('redemptionScenario', vus.redemption),
  },
  setupTimeout: '20m',
  teardownTimeout: '2m',
  thresholds: {
    checks: ['rate>0.99'],
    'http_req_failed{scenario:browse}': ['rate<0.01'],
    'http_req_failed{scenario:credential}': ['rate<0.01'],
    'http_req_failed{scenario:me}': ['rate<0.01'],
    'http_req_failed{scenario:redemption}': ['rate<0.01'],
    'http_req_duration{name:feed}': ['p(95)<500'],
    'http_req_duration{name:category}': ['p(95)<500'],
    'http_req_duration{name:search}': ['p(95)<500'],
    'http_req_duration{name:detail}': ['p(95)<500'],
    'http_req_duration{name:me}': ['p(95)<500'],
    'http_req_duration{name:credential}': ['p(95)<300'],
    'http_req_duration{name:redeem}': ['p(95)<300'],
  },
};

/** SEED_PROFILE (capacity) on the admin seed route, local and n2a only: idempotent, it inserts only what is missing. */
function seed() {
  const profile = __ENV.SEED_PROFILE;
  if (!profile) {
    return;
  }
  const admin = isLocal(baseUrl)
    ? localToken(baseUrl, __ENV.LOCAL_ADMIN || 'admin@club.local', __ENV.LOCAL_DEMO_PASSWORD)
    : __ENV.ADMIN_TOKEN;
  if (!admin) {
    fail('SEED_PROFILE needs ADMIN_TOKEN outside the local stack');
  }
  const seeded = http.post(`${baseUrl}/api/v1/admin/seed?profile=${encodeURIComponent(profile)}`, null, {
    ...authorized(admin, 'setup'),
    timeout: '15m',
  });
  if (seeded.status !== 200) {
    fail(`POST /admin/seed?profile=${profile} answered ${seeded.status}`);
  }
  console.log(`seed ${profile}: ${JSON.stringify(seeded.json('content.contributors'))}`);
}

export function setup() {
  if (refreshSeconds < 5) {
    fail('REFRESH_SECONDS below 5 exceeds 12 credentials per minute per member');
  }
  seed();
  const tokens = memberTokens(baseUrl);
  let throwaway = [];
  if (tokens.length < membersNeeded) {
    if (!isLocal(baseUrl)) {
      fail(`${totalVus} VUs need ${membersNeeded} ACCESS_TOKENS (entitled members), got ${tokens.length}`);
    }
    throwaway = localThrowawayMembers(baseUrl, membersNeeded - tokens.length);
  }
  const members = [...tokens, ...throwaway];
  const owners = ownerTokens(baseUrl);
  const devices = [];
  for (let index = 0; index < phonesNeeded; index++) {
    devices.push(pairDevice(baseUrl, owners[index % owners.length], `k6 suite ${index + 1}`));
  }
  console.log(
    `VUs ${JSON.stringify(vus)}; members ${members.length} (${throwaway.length} throwaway), phones ${devices.length}`,
  );
  return {
    catalog: readCatalog(baseUrl, members[0]),
    // Disjoint turns for the credential limit; the default limit is shared by everyone.
    redemptionMembers: members.slice(0, redemptionMembers),
    credentialMembers: members.slice(redemptionMembers, redemptionMembers + credentialMembers),
    members,
    throwaway,
    devices,
  };
}

/** Each scenario's iterations take members in turns, so every member's share stays under its per-minute limits. */
function inTurn(items) {
  return items[exec.scenario.iterationInTest % items.length];
}

function startAtRandom(periodSeconds) {
  if (exec.vu.iterationInScenario === 0) {
    sleep(Math.random() * periodSeconds);
  }
}

export function browseScenario(data) {
  startAtRandom(thinkSeconds);
  browse(baseUrl, inTurn(data.members), data.catalog, thinkSeconds);
}

export function credentialScenario(data) {
  startAtRandom(refreshSeconds);
  issueCredential(baseUrl, inTurn(data.credentialMembers));
  sleep(refreshSeconds);
}

export function meScenario(data) {
  const response = http.get(`${baseUrl}/api/v1/users/me`, authorized(inTurn(data.members), 'me'));
  check(response, { 'me answers 200': (r) => r.status === 200 && r.json('content.entitled') === true });
  think(thinkSeconds);
}

export function redemptionScenario(data) {
  startAtRandom(iterationSeconds);
  const turn = exec.scenario.iterationInTest;
  redeemAtCounter(baseUrl, inTurn(data.redemptionMembers), data.devices[turn % data.devices.length], turn % 2 === 1);
  sleep(iterationSeconds);
}

export function teardown(data) {
  unpairDevices(baseUrl, data.devices);
  deleteMembers(baseUrl, data.throwaway);
}
