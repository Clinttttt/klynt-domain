// Budget arithmetic for run.js, in whole micro-dollars: 3.5 - 1.5 - 4 * 0.4 in floating point is 0.3999999999999999, which skipped a job that fits.
// `node evals/budget.js` runs its checks; Test-KlyntEvals.ps1 calls it.
const micro = dollars => Math.round(dollars * 1e6), usd = m => (m / 1e6).toFixed(2), cent = 10000;
const known = cost => Number.isFinite(cost) && cost >= 0;   // a cost in dollars. Anything else, null included, is unknown and never $0
// The upper bound of the next job: what is left after spent, running and still-to-start jobs, never more than the task's cap.
// It is rounded down to a cent, the precision --max-budget-usd gets, so the bounds never add up to more than the budget. 0 means the job does not fit.
function boundFor({ budget, spent, reserved, later, cap, typical }) {
  const bound = Math.floor(Math.min(cap, budget - spent - reserved - later) / cent) * cent;
  return bound < typical ? 0 : bound;
}
module.exports = { micro, usd, known, boundFor };

if (require.main === module) {
  const assert = require('assert'), typical = micro(0.4), cap = micro(3);
  const left = { budget: micro(3.5), spent: 0, reserved: micro(1.5), later: 4 * typical, cap, typical };   // doc-pointer.md, job x2
  assert.strictEqual(boundFor(left), typical, 'a job that fits exactly starts');
  assert.strictEqual(boundFor({ ...left, spent: 1 }), 0, 'one micro-dollar short does not fit');
  assert.strictEqual(boundFor({ ...left, reserved: 0, later: 0, cap: micro(1) }), micro(1), 'the cap holds');
  assert.strictEqual(usd(boundFor({ ...left, reserved: 0, later: 0, spent: micro(2.534999) })), '0.96', 'a bound rounds down, never up');
  for (let budget = 40; budget <= 1000; budget++) for (const jobs of [1, 3, 6, 10]) {   // every budget from $0.40 to $10.00, all jobs running at once
    let reserved = 0, started = 0;
    for (let i = 0; i < jobs; i++) { const b = boundFor({ budget: budget * cent, spent: 0, reserved, later: (jobs - 1 - i) * typical, cap, typical }); reserved += b; started += b > 0; }
    assert(reserved <= budget * cent, `bounds exceed $${budget / 100}`);
    assert(budget * cent < jobs * typical || started === jobs, `$${budget / 100} covers ${jobs} jobs at their typical cost, but only ${started} started`);
  }
  for (const [cost, expected] of [[0, true], [0.4, true], [undefined, false], [null, false], ['0.4', false], [NaN, false], [Infinity, false], [-1, false]]) assert.strictEqual(known(cost), expected, `a cost of ${cost}`);
  console.log('budget checks passed');
}
