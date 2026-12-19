// Load tests for deploy.ps1 load, run by k6 in Docker. Record each result with the date and commit in .klynt/verification.md.
//   capacity (default)  ramps up to RATE requests a second and holds it: SIGN_IN_SHARE of them sign in, the rest split between reads and writes
//   spike               RATE, then 10 times RATE for a minute; passes when errors are back under 1% within 30 seconds of the spike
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
const limits = { http_req_failed: ['rate<0.01'], http_req_duration: ['p(95)<500'] };
const signInJar = new http.CookieJar();   // keeps a sign-in's cookies out of the jar k6 sends with every later request

export const options = {
  capacity: {
    scenarios: { capacity: { executor: 'ramping-arrival-rate', startRate: 1, timeUnit: '1s', preAllocatedVUs: 50, maxVUs: 1000,
      stages: [{ target: rate, duration: '2m' }, { target: rate, duration: '1m' }] } },
    thresholds: limits,
  },
  spike: {
    scenarios: { before: steady(rate, '1m'), spike: steady(rate * 10, '1m', '1m'), after: steady(rate, '1m', '2m30s') },
    thresholds: { 'http_req_failed{scenario:after}': ['rate<0.01'] },
  },
  soak: { scenarios: { soak: steady(rate, `${__ENV.SOAK_MINUTES || 30}m`) }, thresholds: limits },
}[__ENV.SCENARIO || 'capacity'];

export function setup() {   // 20 accounts, each signed in with one order, each in its own jar like its own browser
  return Array.from({ length: 20 }, (_, i) => {
    const jar = new http.CookieJar();   // a shared jar would carry one account's antiforgery cookie into the next sign-in
    const user = JSON.stringify({ username: `load_${i}_${Date.now()}`, password: 'load-test-password' });
    http.post(`${base}/api/auth/register`, user, { headers: json, jar });
    const login = http.post(`${base}/api/auth/login`, user, { headers: json, jar });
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
    check(http.post(`${base}/api/auth/login`, account.user, { headers: json, jar: signInJar }), { 'sign-in 200': r => r.status === 200 });
  } else if (pick < signInShare + (1 - signInShare) / 2) {
    check(http.get(`${base}/api/orders/${account.id}`, { headers: account.headers }), { 'read 200': r => r.status === 200 });
  } else {
    const body = JSON.stringify({ reference: `LOAD-${Date.now()}`, quantity: 1 });
    check(http.post(`${base}/api/orders`, body, { headers: { ...json, ...account.headers } }), { 'write 201': r => r.status === 201 });
  }
}
