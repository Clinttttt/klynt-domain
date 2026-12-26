// Load tests for deploy.ps1 load, run by k6 in Docker. Record each result with the date and commit in .klynt/verification.md.
//   capacity (default)  ramps up to RATE requests a second and holds it: SIGN_IN_SHARE of them sign in, the rest split between reads and writes
//   spike               RATE, then 10 times RATE for a minute, then RATE again from the moment it ends; passes when errors are under 1%
//                       in every 10-second window from 30 to 90 seconds after the spike, so a slow recovery cannot hide in an average
//   soak                RATE for SOAK_MINUTES (30): watch the dashboard for latency or memory that keeps climbing
// Point the reads and writes at the requests your users make most, and seed realistic data when a request reads a list.
import http from 'k6/http';
import { check } from 'k6';

const base = __ENV.BASE_URL;
const rate = Number(__ENV.RATE || 50);
const signInShare = Number(__ENV.SIGN_IN_SHARE || 0.05);
const json = { 'Content-Type': 'application/json' };
const steady = (perSecond, duration, startTime = '0s') =>
  ({ executor: 'constant-arrival-rate', rate: perSecond, timeUnit: '1s', duration, startTime, preAllocatedVUs: 50, maxVUs: 1000 });
// The starter's defaults, not this project's targets: set them from Scale in .klynt/project.md. A dropped iteration is a request
// k6 planned but could not start, because the server fell behind; it fails the test, or a server that hangs would pass.
const limits = { http_req_failed: ['rate<0.01'], http_req_duration: ['p(95)<500'], dropped_iterations: ['count==0'], checks: ['rate>0.99'] };
const recovered = [1, 2, 3, 4, 5, 6].map(i => `recovered_${i}`);

export const options = {
  capacity: {
    scenarios: { capacity: { executor: 'ramping-arrival-rate', startRate: 1, timeUnit: '1s', preAllocatedVUs: 50, maxVUs: 1000,
      stages: [{ target: rate, duration: '2m' }, { target: rate, duration: '1m' }] } },
    thresholds: limits,
  },
  spike: {
    scenarios: { before: steady(rate, '1m'), spike: steady(rate * 10, '1m', '1m'), recovering: steady(rate, '30s', '2m'),
      ...Object.fromEntries(recovered.map((name, i) => [name, steady(rate, '10s', `${150 + i * 10}s`)])) },
    thresholds: Object.fromEntries([   // the spike itself may drop and fail requests; the traffic around it may not
      ...['before', 'recovering', ...recovered].map(name => [`dropped_iterations{scenario:${name}}`, ['count==0']]),
      ...recovered.map(name => [`http_req_failed{scenario:${name}}`, ['rate<0.01']]),
    ]),
  },
  soak: { scenarios: { soak: steady(rate, `${__ENV.SOAK_MINUTES || 30}m`) }, thresholds: limits },
}[__ENV.SCENARIO || 'capacity'];

export function setup() {   // 20 accounts, each signed in with one order, each in its own jar like its own browser
  return Array.from({ length: 20 }, (_, i) => {
    const jar = new http.CookieJar();   // a shared jar would carry one account's antiforgery cookie into the next sign-in
    const user = JSON.stringify({ username: `load_${i}_${Date.now()}`, password: 'load-test-password' });
    http.post(`${base}/api/users/register`, user, { headers: json, jar });
    const login = http.post(`${base}/api/users/login`, user, { headers: json, jar });
    const headers = { Cookie: Object.entries(login.cookies).map(([name, values]) => `${name}=${values[0].value}`).join('; '),
      'X-XSRF-TOKEN': login.cookies['XSRF-TOKEN'][0].value };
    const order = http.post(`${base}/api/orders`, JSON.stringify({ reference: `LOAD-${i}`, quantity: 1 }), { headers: { ...json, ...headers }, jar });
    return { user, headers, id: order.json('id') };
  });
}

export default function (accounts) {
  const account = accounts[Math.floor(Math.random() * accounts.length)];
  const pick = Math.random();
  if (pick < signInShare) {
    // a new jar per sign-in, like a browser not yet signed in: one that is would need the CSRF header, and k6's default jar
    // would carry the cookies into every later request
    check(http.post(`${base}/api/users/login`, account.user, { headers: json, jar: new http.CookieJar() }), { 'sign-in 204': r => r.status === 204 });
  } else if (pick < signInShare + (1 - signInShare) / 2) {
    check(http.get(`${base}/api/orders/${account.id}`, { headers: account.headers }), { 'read 200': r => r.status === 200 });
  } else {
    const body = JSON.stringify({ reference: `LOAD-${Date.now()}`, quantity: 1 });
    check(http.post(`${base}/api/orders`, body, { headers: { ...json, ...account.headers } }), { 'write 201': r => r.status === 201 });
  }
}
