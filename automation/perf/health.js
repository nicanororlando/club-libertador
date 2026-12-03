// k6 load check of GET /api/health. Never targets prod. The API allows 300 requests per minute per IP on this route, and a
// run comes from one IP, so it holds a constant 4 requests per second (RATE overrides it) instead of saturating VUs.
// Run: k6 run -e BASE_URL=https://n2a.clublibertador.com -e EDGE_ACCESS_HEADER=... -e EDGE_ACCESS_TOKEN=... perf/health.js
import http from 'k6/http';
import { check } from 'k6';
import { edgeAccessHeaders, targetBaseUrl } from './lib/target.js';

const baseUrl = targetBaseUrl('perf/health.js');

const params = { headers: edgeAccessHeaders(), tags: { name: 'GET /api/health' } };

export const options = {
  scenarios: {
    health: {
      executor: 'constant-arrival-rate',
      rate: Number(__ENV.RATE || 4),
      timeUnit: '1s',
      duration: __ENV.DURATION || '1m',
      preAllocatedVUs: 20,
    },
  },
  thresholds: {
    http_req_failed: ['rate<0.01'],
    http_req_duration: ['p(95)<300'],
  },
};

export default function () {
  const response = http.get(`${baseUrl}/api/health`, params);
  check(response, {
    'status is 200': (r) => r.status === 200,
    'status is UP': (r) => r.json('status') === 'UP',
  });
}
