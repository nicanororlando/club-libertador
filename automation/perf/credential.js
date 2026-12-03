// k6 load test of the live credential (spec 17): members keeping /credencial open, each renewing their credential every
// REFRESH_SECONDS (25, like the app). Never targets prod. Thresholds: p95 < 300 ms, failures < 1%.
//
// Local (DEC-010 identity provider; signs in the entitled demo accounts, password from LOCAL_DEMO_PASSWORD):
//   k6 run -e VUS=3 -e DURATION=1m -e REFRESH_SECONDS=6 -e BASE_URL=http://localhost:5173 -e LOCAL_DEMO_PASSWORD=... \
//     perf/credential.js
// n2a (Auth0: access tokens of synthetic entitled members, comma-separated, one per VU; Cloudflare Access headers):
//   k6 run -e BASE_URL=https://n2a.clublibertador.com -e ACCESS_TOKENS=... -e EDGE_ACCESS_HEADER=... \
//     -e EDGE_ACCESS_TOKEN=... perf/credential.js
//
// The API issues 12 credentials per minute per member, so every VU is its own member (VUS tokens at least); a refresh
// below 5 seconds would measure 429s instead of the credential.
import { fail, sleep } from 'k6';
import { memberTokens } from './lib/accounts.js';
import { issueCredential } from './lib/flows.js';
import { targetBaseUrl } from './lib/target.js';

const baseUrl = targetBaseUrl('perf/credential.js');
const vus = Number(__ENV.VUS || 200);
const refreshSeconds = Number(__ENV.REFRESH_SECONDS || 25);

export const options = {
  vus,
  duration: __ENV.DURATION || '10m',
  setupTimeout: '4m',
  thresholds: {
    http_req_failed: ['rate<0.01'],
    checks: ['rate>0.99'],
    'http_req_duration{name:credential}': ['p(95)<300'],
  },
};

export function setup() {
  if (refreshSeconds < 5) {
    fail('REFRESH_SECONDS below 5 exceeds 12 credentials per minute per member');
  }
  const tokens = memberTokens(baseUrl);
  if (tokens.length < vus) {
    fail(`One member per VU: ${vus} VUs need ${vus} member tokens, got ${tokens.length} (set VUS or ACCESS_TOKENS)`);
  }
  return { tokens };
}

export default function (data) {
  // Members open the page at different times: each VU starts at a random point of the refresh period.
  if (__ITER === 0) {
    sleep(Math.random() * refreshSeconds);
  }
  issueCredential(baseUrl, data.tokens[__VU - 1]);
  sleep(refreshSeconds);
}
