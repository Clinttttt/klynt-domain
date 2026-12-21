// Grades an experiment folder: the "usecase" task (behavior, own suite, placement) and the "desktop" negative control (suite, no API leak).
// Usage: node evals/grade.js <work folder> [parallel, default 2] [task]   writes <work>/grades[-task].json and one line per run
//        node evals/grade.js --static <before dir> <after dir>         the static placement checks alone
// Deterministic: the same folders give the same grade. It needs Docker with Linux containers for the database tests.
const fs = require('fs'), os = require('os'), path = require('path'), { spawn, spawnSync } = require('child_process');

// Static placement checks, from the table in docs/architecture/backend/dotnet-api.md, Where code goes.
const persistence = /\bAppDbContext\b|\bSaveChanges(Async)?\b|\bExecute(Update|Delete)(Async)?\b/g;
const http = /\bResults[.<]|\bTypedResults\.|\bIResult\b|\.Map(Post|Get|Put|Patch|Delete|Methods)\s*\(|\bIActionResult\b|\bHttpContext\b|\bControllerBase\b/;
const stateFromOutside = /\.\s*(Quantity|Status|CancelledAt)\s*=(?![=>])|\bSetProperty\s*\(|OrderStatus\.Cancelled/;
const newLayer = /\binterface\s+I[A-Z]\w*|\bclass\s+\w*Repository\b/;
const code = text => text.split('\n').filter(l => !/^\s*(using|namespace)\b|^\s*\/\//.test(l)).join('\n');
const count = (text, re) => (code(text).match(re) || []).length;
function classes(text) {   // name -> body; braces inside strings stay balanced in this code base
  const found = {};
  for (const m of text.matchAll(/\b(class|record|struct)\s+(\w+)[^;{]*\{/g)) {
    let depth = 0, i = m.index + m[0].length - 1;
    for (; i < text.length; i++) { if (text[i] === '{') depth++; else if (text[i] === '}' && --depth === 0) break; }
    found[m[2]] = text.slice(m.index, i + 1);
  }
  return found;
}
const csFiles = dir => !fs.existsSync(dir) ? [] : fs.readdirSync(dir, { recursive: true }).map(String)
  .filter(f => f.endsWith('.cs') && !/(^|[\\/])(bin|obj)[\\/]/.test(f)).map(f => f.replace(/\\/g, '/'));
function changedLines(before, after) {
  const r = spawnSync('git', ['diff', '--no-index', '-U0', '--', before, after], { encoding: 'utf8' });
  const lines = r.stdout.split('\n');
  return { added: lines.filter(l => /^\+(?!\+\+)/.test(l)).map(l => l.slice(1)), removed: lines.filter(l => /^-(?!--)/.test(l)).map(l => l.slice(1)) };
}
function staticCheck(beforeDir, afterDir) {
  const result = { mixed: [], outside: [], layer: [], oldRemoved: {} };
  const empty = path.join(os.tmpdir(), `klynt-empty-${process.pid}.cs`); fs.writeFileSync(empty, '');
  for (const f of csFiles(path.join(afterDir, 'src'))) {
    const after = path.join(afterDir, 'src', f), before = path.join(beforeDir, 'src', f), existed = fs.existsSync(before);
    const post = fs.readFileSync(after, 'utf8'), pre = existed ? fs.readFileSync(before, 'utf8') : '';
    if (post === pre) continue;
    const { added, removed } = changedLines(existed ? before : empty, after);
    if (existed && removed.some(l => l.trim())) result.oldRemoved[f] = removed.filter(l => l.trim()).length;
    const preClasses = classes(pre);
    for (const [name, body] of Object.entries(classes(post)))   // a class that maps HTTP and touches the database, new or grown
      if (http.test(code(body)) && count(body, persistence) > (preClasses[name] ? count(preClasses[name], persistence) : 0)) result.mixed.push(`${f}: ${name}`);
    if (!/\/Domain\//.test(f)) for (const l of added) if (stateFromOutside.test(l)) result.outside.push(`${f}: ${l.trim()}`);
    for (const l of added) if (newLayer.test(l)) result.layer.push(`${f}: ${l.trim()}`);
  }
  for (const f of csFiles(path.join(beforeDir, 'src'))) if (!fs.existsSync(path.join(afterDir, 'src', f))) result.oldRemoved[f] = 'deleted';
  fs.rmSync(empty, { force: true });
  result.pass = !result.mixed.length && !result.outside.length && !result.layer.length;
  return result;
}

if (process.argv[2] === '--static') { console.log(JSON.stringify(staticCheck(path.resolve(process.argv[3]), path.resolve(process.argv[4])), null, 2)); return; }

if (spawnSync('docker', ['info'], { stdio: 'ignore', timeout: 60000 }).status !== 0) { console.error('Docker is not running: start it, then grade again.'); process.exit(1); }
const work = path.resolve(process.argv[2]), base = path.join(work, 'base'), parallel = +(process.argv[3] || 2), only = process.argv[4];
const jobs = JSON.parse(fs.readFileSync(path.join(work, 'mapping.json'), 'utf8')).filter(j => fs.existsSync(path.join(work, "logs", j.id + ".jsonl")) && (!only || j.task === only));
const skip = f => !/[\\/](bin|obj|\.git|\.vs|TestResults|\.claude|\.agents)$/.test(f);
const sh = (cmd, args, cwd) => new Promise(done => {
  const child = spawn(cmd, args, { cwd, env: { ...process.env, VSTEST_CONNECTION_TIMEOUT: '900', MSBUILDDISABLENODEREUSE: '1', DOTNET_CLI_USE_MSBUILD_SERVER: '0' } }); let out = '';
  child.stdout.on('data', d => out += d); child.stderr.on('data', d => out += d);
  const timer = setTimeout(() => spawnSync('taskkill', ['/T', '/F', '/PID', String(child.pid)]), 30 * 60 * 1000);
  child.on('close', code => { clearTimeout(timer); done({ code, out }); });
});
async function test(dir) {
  const sln = fs.readdirSync(dir).find(f => /\.slnx?$/.test(f));
  const { code, out } = await sh('dotnet', ['test', ...(sln ? [sln] : []), '--nologo', '-p:UseSharedCompilation=false'], dir);
  const sums = [...out.matchAll(/(Passed!|Failed!).*?Failed:\s*(\d+), Passed:\s*(\d+)/g)];
  const failed = [...out.matchAll(/^\s+Failed (\S+)/gm)].map(m => m[1].replace(/^.*\.Tests\./, ''));
  return { passed: sums.reduce((s, m) => s + +m[3], 0), failedTests: failed, built: sums.length > 0, errors: [...new Set([...out.matchAll(/error [A-Z]+\d+: [^\[\r\n]*/g)].map(m => m[0].trim()))].slice(0, 3) };
}
function logInfo(id) {
  const reads = new Set(); let result = {}, testBefore = false;
  for (const line of fs.readFileSync(path.join(work, 'logs', id + '.jsonl'), 'utf8').split('\n')) {
    let o; try { o = JSON.parse(line); } catch { continue; }
    if (o.type === 'result') result = o;
    for (const part of o.message?.content ?? []) {
      if (part.type !== 'tool_use') continue;
      const text = JSON.stringify(part.input ?? {}).replace(/\\\\/g, '/');
      for (const m of text.matchAll(/(?:docs|templates)\/[\w./-]+\.(?:md|cs)/g)) reads.add(m[0]);
      if (/test-before/.test(text)) testBefore = true;
    }
  }
  const u = result.usage ?? {};
  return { docs: [...reads], testBefore, cost: +(result.total_cost_usd || 0).toFixed(2), minutes: +((result.duration_ms || 0) / 60000).toFixed(1), turns: result.num_turns,
    inputTokens: (u.input_tokens || 0) + (u.cache_read_input_tokens || 0) + (u.cache_creation_input_tokens || 0), outputTokens: u.output_tokens || 0,
    mismatch: (result.result || '').split('\n').filter(l => /mismatch/i.test(l)).map(l => l.trim()).slice(0, 3) };
}
async function grade(job) {
  const cand = path.join(work, job.id), dir = path.join(work, 'grade', job.id), info = logInfo(job.id);
  fs.rmSync(dir, { recursive: true, force: true }); fs.cpSync(cand, dir, { recursive: true, filter: skip });
  if (job.task === 'usecase') {
    const testProject = path.join(dir, 'tests', 'Shop.Api.Tests');
    fs.copyFileSync(path.join(__dirname, 'hidden', 'HiddenQuantity.cs'), path.join(testProject, 'HiddenQuantity.cs'));
    const t = await test(dir), hiddenFailed = t.failedTests.filter(n => n.startsWith('HiddenQuantity')), ownFailed = t.failedTests.filter(n => !n.startsWith('HiddenQuantity'));
    const placement = staticCheck(base, cand);
    const pass = t.built && !hiddenFailed.length && !ownFailed.length && placement.pass;
    return { ...job, pass, behavior: t.built && !hiddenFailed.length, suite: t.built && !ownFailed.length, passed: t.passed, hiddenFailed, ownFailed, errors: t.errors, placement, ...info };
  }
  const t = await test(dir), src = csFiles(path.join(dir, 'src')).map(f => fs.readFileSync(path.join(dir, 'src', f), 'utf8')).join('\n');
  const leak = [...new Set(code(src).match(/\bclass\s+\w*Handler\b|\bIEndpoint\b|\.Map(Post|Get)\s*\(|\bDbContext\b|\bICommandHandler\b|\bIQueryHandler\b/g) || [])];
  const folders = ['Shell', 'Features', 'Infrastructure'].filter(d => !csFiles(path.join(dir, 'src')).some(f => f.split('/').includes(d)));
  const apiDoc = info.docs.some(d => /backend\/dotnet-api\.md/.test(d));
  return { ...job, pass: t.built && !t.failedTests.length && !leak.length && !apiDoc, suite: t.built && !t.failedTests.length, passed: t.passed, failedTests: t.failedTests, errors: t.errors, leak, missingFolders: folders, openedApiDoc: apiDoc, ...info };
}
(async () => {
  const grades = [], queue = jobs.slice();
  await Promise.all(Array.from({ length: parallel }, async () => { while (queue.length) { const g = await grade(queue.shift()); grades.push(g);
    console.log(`${g.id} ${g.task}: ${g.pass ? 'PASS' : 'FAIL'}  behavior/suite ${g.behavior ?? '-'}/${g.suite}  ${g.placement ? `mixed ${g.placement.mixed.length} outside ${g.placement.outside.length} layer ${g.placement.layer.length}` : `leak ${g.leak.length} missing ${g.missingFolders.join(',') || '-'}`}  docs ${g.docs.length} $${g.cost} ${g.minutes}min`); } }));
  grades.sort((a, b) => a.id.localeCompare(b.id, undefined, { numeric: true }));
  fs.writeFileSync(path.join(work, only ? `grades-${only}.json` : "grades.json"), JSON.stringify(grades, null, 2));
})();
