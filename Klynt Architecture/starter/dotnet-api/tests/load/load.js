// Load test for deploy.ps1 load: 20 signed-in users read one order for 30 seconds. Run by k6 in Docker.
// Point it at the request your users make most, then record the result in .klynt/verification.md.
import http from 'k6/http';
import { check } from 'k6';

export const options = {
  vus: 20,
  duration: '30s',
  thresholds: { http_req_failed: ['rate<0.01'], http_req_duration: ['p(95)<500'] },
};
const base = __ENV.BASE_URL;

export function setup() {   // one account and one order for all users: sign-in is rate limited per address
  const user = JSON.stringify({ username: `load_${Date.now()}`, password: 'load-test-password' });
  const json = { 'Content-Type': 'application/json' };
  http.post(`${base}/api/auth/register`, user, { headers: json });
  const login = http.post(`${base}/api/auth/login`, user, { headers: json });
  const cookie = Object.entries(login.cookies).map(([name, values]) => `${name}=${values[0].value}`).join('; ');
  const order = http.post(`${base}/api/orders`, JSON.stringify({ reference: 'LOAD-1', quantity: 1 }),
    { headers: { ...json, Cookie: cookie, 'X-XSRF-TOKEN': login.cookies['XSRF-TOKEN'][0].value } });
  return { cookie, id: order.json('id') };
}

export default function (data) {
  const response = http.get(`${base}/api/orders/${data.id}`, { headers: { Cookie: data.cookie } });
  check(response, { 'status 200': r => r.status === 200 });
}
