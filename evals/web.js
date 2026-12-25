// Judges a whole `web` run on a copy: its browser tests pass against the real API, and fail once the API has lost its order route. Tests that fake the API would still pass then.
// Usage: node evals/web.js <run folder> [web folder in it, default web]   prints JSON; exit 0 pass, 1 fail, 2 not judged
//        node evals/web.js                                               its own checks, on a fake project: no browser, no Docker
// The tests are the agent's code and run on this PC, so they start only while no other project's database is listening.
const fs = require('fs'), os = require('os'), path = require('path'), H = require('./hosts'), { run } = require('./closed');
const route = 'MapPost("/api/orders"', least = 3;   // the fewest browser tests a run must have written: results/neutral-core.md, stage 2
const built = /[\\/](node_modules|bin|obj|dist|\.angular|\.dev|\.git|TestResults|test-results)$/;

async function judge(from, web = 'web') {
  const to = fs.realpathSync.native(fs.mkdtempSync(path.join(os.tmpdir(), 'klynt-web-')));   // Temp's short name (RUNNER~1) breaks Vite: it answers 404 for its own files
  const at = (...p) => path.join(to, ...p);
  const npm = (args, minutes, env) => run('cmd', ['/d', '/c', 'npm', ...args], { cwd: at(web), minutes, env });
  const stop = () => run('powershell', ['-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', 'dev.ps1', 'stop'], { cwd: to, minutes: 3 });
  const browserTests = async when => {
    const report = at('report.json'); fs.rmSync(report, { force: true });
    const r = await npm(['run', 'e2e', '--', '--reporter=json'], 15, { PLAYWRIGHT_JSON_OUTPUT_NAME: report });
    await stop();
    const text = fs.existsSync(report) ? fs.readFileSync(report, 'utf8') : '{}', { expected: passed = 0, unexpected: failed = 0, flaky = 0, skipped = 0 } = JSON.parse(text).stats ?? {};
    if (/\b(Page|Target) crashed\b/.test(text)) throw new Error(`the browser crashed ${when}, which happens when memory runs out: close other programs and run this again`);
    if (!(passed + failed + flaky)) throw new Error(`no browser test ran ${when}: ${r.out.trim().split(/\r?\n/).slice(-5).join(' | ')}`);   // an API that does not start proves nothing
    return { passed, failed, flaky, skipped, exit: r.code };
  };
  try {
    fs.cpSync(from, to, { recursive: true, filter: f => !built.test(f) });
    const files = fs.readdirSync(at('src'), { recursive: true }).map(f => at('src', String(f))).filter(f => f.endsWith('.cs') && fs.readFileSync(f, 'utf8').includes(route));
    if (files.length !== 1) throw new Error(`${files.length} files in src have ${route}, so there is no one route to break`);
    const ci = await npm(['ci', '--no-audit', '--no-fund'], 10);
    if (ci.code) throw new Error('npm ci failed: ' + ci.out.trim().split(/\r?\n/).slice(-3).join(' | '));
    const real = await browserTests('on the real API');
    if (real.exit || real.passed < least || real.failed + real.flaky + real.skipped) return { pass: false, onTheRealApi: real };   // then the second half proves nothing
    fs.writeFileSync(files[0], fs.readFileSync(files[0], 'utf8').replaceAll(route, 'MapPost("/api/orders-off"'));
    const broken = await browserTests('without the route');
    return { pass: broken.failed > 0, onTheRealApi: real, withoutTheRoute: broken };
  } finally {
    await stop();
    try { fs.rmSync(to, { recursive: true, force: true, maxRetries: 10, retryDelay: 500 }); } catch (e) { console.error(`The copy is left in ${to}: ${e.message}`); }
  }
}

module.exports = { judge };
if (require.main === module && process.argv[2]) {
  const databases = H.otherDatabases();
  if (databases.length) { console.error('Not judged. Stop these first, the tests would run on this PC: ' + databases.join(', ')); process.exit(2); }
  judge(path.resolve(process.argv[2]), process.argv[3]).then(r => { console.log(JSON.stringify(r, null, 2)); process.exitCode = r.pass ? 0 : 1; }, e => { console.error('Not judged: ' + e.message); process.exitCode = 2; });
} else if (require.main === module) (async () => {
  const assert = require('assert'), root = fs.mkdtempSync(path.join(os.tmpdir(), 'klynt-webcheck-'));
  process.env.TEMP = process.env.TMP = root;   // os.tmpdir() reads these: the copies of another run at the same time are not in the way
  // Each case is a project whose "browser tests" are one expression: what they report while the API has its route (there) and without it.
  const cases = {
    'tests of the real API': ['there ? [4, 0] : [0, 4]', true],
    'one test of four notices': ['there ? [4, 0] : [3, 1]', true],
    'tests that fake the API': ['[4, 0]', false],
    'tests that already fail': ['there ? [3, 1] : [0, 4]', false],
    'two tests only': ['there ? [2, 0] : [0, 2]', false],
    'an API that does not start without its route': ['there ? [4, 0] : null', /no browser test ran without the route/],
    'a browser that crashes': ['there ? [4, 0] : [0, 4, "Page crashed"]', /browser crashed without the route/],
    'no order route': ['[4, 0]', /0 files in src/, 'MapPost("/api/customers"'],
  };
  try {
    const results = await Promise.allSettled(Object.entries(cases).map(async ([name, [tests, expected, code = route]], i) => {
      const dir = path.join(root, String(i)), source = `app.${code}, handler);`, put = (f, text) => { fs.mkdirSync(path.dirname(path.join(dir, f)), { recursive: true }); fs.writeFileSync(path.join(dir, f), text); };
      put('src/Orders.cs', source); put('dev.ps1', `param($Action) Set-Content -LiteralPath '${path.join(root, i + '.stopped')}' -Value $Action`);
      put('web/package.json', '{ "name": "web", "scripts": { "e2e": "node e2e.js" } }'); put('web/package-lock.json', '{ "name": "web", "lockfileVersion": 3, "requires": true, "packages": { "": { "name": "web" } } }');
      put('web/e2e.js', `const fs = require('fs'), there = fs.readFileSync('../src/Orders.cs', 'utf8').includes('"/api/orders"'), r = process.cwd().includes('~') ? null : ${tests};
        if (r) fs.writeFileSync(process.env.PLAYWRIGHT_JSON_OUTPUT_NAME, JSON.stringify({ stats: { expected: r[0], unexpected: r[1], flaky: 0, skipped: 0 }, error: r[2] })); process.exit(r && !r[1] ? 0 : 1);`);
      if (expected instanceof RegExp) await assert.rejects(judge(dir), expected, name); else assert.strictEqual((await judge(dir)).pass, expected, name);
      assert.strictEqual(fs.readFileSync(path.join(root, i + '.stopped'), 'utf8').trim(), 'stop', name + ': the API is stopped');
      assert.strictEqual(fs.readFileSync(path.join(dir, 'src/Orders.cs'), 'utf8'), source, name + ': the run itself is unchanged');
    }));
    for (const r of results) if (r.reason) throw r.reason;
    assert.deepStrictEqual(fs.readdirSync(root).filter(f => f.startsWith('klynt-web-')), [], 'no copy is left');
    console.log('web checks passed');
  } finally { fs.rmSync(root, { recursive: true, force: true }); }
})().catch(e => { console.error(e.message); process.exitCode = 1; });
