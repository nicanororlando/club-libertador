// k6 load test of promotion discovery (spec 15): the member feed, a category, a search and a promotion's detail, as
// members browsing with think time. Never targets prod. Thresholds: p95 < 500 ms per request kind, failures < 1%.
//
// Local (DEC-010 identity provider; signs in the demo accounts, password from LOCAL_DEMO_PASSWORD):
//   k6 run --vus 10 --duration 30s -e BASE_URL=http://localhost:5173 -e LOCAL_DEMO_PASSWORD=... perf/discovery.js
// n2a (Auth0: access tokens of synthetic entitled members, comma-separated; Cloudflare Access headers):
//   k6 run -e BASE_URL=https://n2a.clublibertador.com -e ACCESS_TOKENS=... -e EDGE_ACCESS_HEADER=... \
//     -e EDGE_ACCESS_TOKEN=... perf/discovery.js
//
// The API allows 300 requests per minute per member; one VU makes about 30, so give at least one member per 10 VUs
// (200 VUs: 20 tokens), or the run measures 429s instead of the feed.
import { memberTokens } from './lib/accounts.js';
import { browse, readCatalog } from './lib/flows.js';
import { targetBaseUrl } from './lib/target.js';

const baseUrl = targetBaseUrl('perf/discovery.js');
const thinkSeconds = Number(__ENV.THINK_TIME || 2);

export const options = {
  vus: 200,
  duration: '10m',
  setupTimeout: '4m',
  thresholds: {
    http_req_failed: ['rate<0.01'],
    checks: ['rate>0.99'],
    'http_req_duration{name:feed}': ['p(95)<500'],
    'http_req_duration{name:category}': ['p(95)<500'],
    'http_req_duration{name:search}': ['p(95)<500'],
    'http_req_duration{name:detail}': ['p(95)<500'],
  },
};

export function setup() {
  const tokens = memberTokens(baseUrl);
  return { tokens, catalog: readCatalog(baseUrl, tokens[0]) };
}

export default function (data) {
  browse(baseUrl, data.tokens[(__VU - 1) % data.tokens.length], data.catalog, thinkSeconds);
}
