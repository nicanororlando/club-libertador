// k6 load test of redemption (spec 18): counter phones redeeming fresh member credentials, alternately by QR and by the
// two words. Never targets prod. Thresholds: redemption p95 < 300 ms (the verify SLO), failures < 1%.
//
// Setup pairs DEVICES synthetic counter phones with the owners' businesses (one-time codes; pairing allows 5 per minute
// per IP, so 50 phones take about 10 minutes) and teardown unpairs them. Each owner's business needs a visible promotion
// without a redemption limit; an owner creates 10 pairing codes per hour and a business holds 20 phones.
//
// Local (DEC-010 identity provider; members LOCAL_ACCOUNTS, owners LOCAL_OWNERS, password from LOCAL_DEMO_PASSWORD):
//   k6 run -e VUS=3 -e DEVICES=2 -e DURATION=1m -e BASE_URL=http://localhost:5173 -e LOCAL_DEMO_PASSWORD=... \
//     perf/redemption.js
// n2a (Auth0 access tokens, comma-separated: entitled members, one per VU, and business owners; Cloudflare Access):
//   k6 run -e BASE_URL=https://n2a.clublibertador.com -e ACCESS_TOKENS=... -e OWNER_TOKENS=... \
//     -e EDGE_ACCESS_HEADER=... -e EDGE_ACCESS_TOKEN=... perf/redemption.js
//
// Limits: 12 credentials per minute per member (one member per VU, one redemption every ITERATION_SECONDS, 6) and 30
// redemptions per minute per phone (so at least one phone per 3 VUs).
import { fail, sleep } from 'k6';
import { memberTokens, ownerTokens } from './lib/accounts.js';
import { pairDevice, redeemAtCounter, unpairDevices } from './lib/flows.js';
import { targetBaseUrl } from './lib/target.js';

const baseUrl = targetBaseUrl('perf/redemption.js');
const vus = Number(__ENV.VUS || 50);
const deviceCount = Number(__ENV.DEVICES || 50);
const iterationSeconds = Number(__ENV.ITERATION_SECONDS || 6);

export const options = {
  vus,
  duration: __ENV.DURATION || '10m',
  setupTimeout: '15m',
  teardownTimeout: '2m',
  thresholds: {
    http_req_failed: ['rate<0.01'],
    checks: ['rate>0.99'],
    'http_req_duration{name:redeem}': ['p(95)<300'],
  },
};

export function setup() {
  if (vus * (60 / iterationSeconds) > deviceCount * 30) {
    fail(`${vus} VUs every ${iterationSeconds} s exceed 30 redemptions per minute per phone on ${deviceCount} phones`);
  }
  const members = memberTokens(baseUrl);
  if (members.length < vus) {
    fail(`One member per VU: ${vus} VUs need ${vus} member tokens, got ${members.length} (set VUS or ACCESS_TOKENS)`);
  }
  const owners = ownerTokens(baseUrl);
  const devices = [];
  for (let index = 0; index < deviceCount; index++) {
    devices.push(pairDevice(baseUrl, owners[index % owners.length], `k6 ${index + 1}`));
  }
  return { members, devices };
}

export default function (data) {
  const device = data.devices[(__VU - 1) % data.devices.length];
  redeemAtCounter(baseUrl, data.members[__VU - 1], device, __ITER % 2 === 1);
  sleep(iterationSeconds);
}

export function teardown(data) {
  unpairDevices(baseUrl, data.devices);
}
