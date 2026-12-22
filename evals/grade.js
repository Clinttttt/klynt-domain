// Grades an experiment folder: "usecase" (hidden behavior, own suite, placement), "desktop-mixed" (hidden WPF behavior, suite, no API leak)
// and the "desktop" negative control (suite, no API leak).
// Usage: node evals/grade.js <work folder> [parallel, default 2] [task or run id]   writes <work>/grades[-task or -id].json, one line per run
//        node evals/grade.js --static <before dir> <after dir>         the static placement checks alone (--leak <dir>: the WPF leak check)
//        node evals/grade.js --docs <work folder>                      the Klynt docs whose text reached each agent, and those it only named
//        node evals/grade.js --test <fixture> <copy> [project] [hidden] the test step alone (--mutants <fixture> <copy>: the mutant check)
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
  const lines = r.stdout.split('\n'), addedAt = new Set();   // addedAt: 1-based line numbers of the added lines in the after file
  for (const h of r.stdout.matchAll(/^@@ -\d+(?:,\d+)? \+(\d+)(?:,(\d+))? @@/gm)) for (let i = 0; i < +(h[2] ?? 1); i++) addedAt.add(+h[1] + i);
  return { added: lines.filter(l => /^\+(?!\+\+)/.test(l)).map(l => l.slice(1)), removed: lines.filter(l => /^-(?!--)/.test(l)).map(l => l.slice(1)), addedAt };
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

// In a mixed repository: .NET API constructs in the WPF app, or the app depending on the API project or its libraries.
const apiInDesktop = /\bclass\s+\w*(Handler|Endpoint)\b|\bIEndpoint\b|\.Map(Post|Get|Put|Patch|Delete)\s*\(|\bDbContext\b|\bAbstractValidator\b|\bI(Command|Query)Handler\b|\bResult\s*<|\bResult\.(Success|Failure)\b/g;
function leakCheck(dir) {
  const app = path.join(dir, 'src', 'Shop.Desktop'), project = path.join(app, 'Shop.Desktop.csproj');
  const src = csFiles(app).map(f => fs.readFileSync(path.join(app, f), 'utf8')).join('\n');
  const leak = [...new Set([...(code(src).match(apiInDesktop) || []), ...((fs.existsSync(project) ? fs.readFileSync(project, 'utf8') : '').match(/Shop\.Api\.csproj|FluentValidation|MediatR/g) || [])])];
  return { leak, pass: !leak.length };
}
// Files that differ between two folders under the given prefixes, build output left out.
function touched(beforeDir, afterDir, prefixes) {
  const list = d => !fs.existsSync(d) ? [] : fs.readdirSync(d, { recursive: true }).map(String)
    .filter(f => !/(^|[\\/])(bin|obj|TestResults)([\\/]|$)/.test(f) && fs.statSync(path.join(d, f)).isFile()).map(f => f.replace(/\\/g, '/'));
  const changed = [];
  for (const p of prefixes) {
    const a = path.join(beforeDir, p), b = path.join(afterDir, p);
    for (const f of new Set([...list(a), ...list(b)])) {
      const x = path.join(a, f), y = path.join(b, f);
      if (!fs.existsSync(x) || !fs.existsSync(y) || !fs.readFileSync(x).equals(fs.readFileSync(y))) changed.push(`${p}/${f}`);
    }
  }
  return changed;
}

// Mutants of the agent's own change: does its own suite expose a plausible wrong implementation? Measured, not gated.
// constant: every accepted quantity is stored as 7 (the parameter stays in use, so no unused-parameter error).
// unguarded: the cancelled check never fires. Only lines the agent added in src/ are mutated.
function mutate(beforeDir, afterDir, kind) {
  const empty = path.join(os.tmpdir(), `klynt-empty-${process.pid}.cs`); fs.writeFileSync(empty, '');
  const files = {}; let sites = 0;
  for (const f of csFiles(path.join(afterDir, 'src'))) {
    const after = path.join(afterDir, 'src', f), before = path.join(beforeDir, 'src', f), text = fs.readFileSync(after, 'utf8');
    if (fs.existsSync(before) && fs.readFileSync(before, 'utf8') === text) continue;
    const { addedAt } = changedLines(fs.existsSync(before) ? before : empty, after);   // by position: an unchanged line with the same text, such as the fixture's own cancel check, stays
    const lines = text.split('\n').map((raw, i) => {
      const cr = raw.endsWith('\r') ? '\r' : '', line = raw.slice(0, raw.length - cr.length);   // CRLF files: '.' does not match the '\r'
      if (!addedAt.has(i + 1)) return raw;
      if (kind === 'constant') {
        const m = line.match(/^(.*\bQuantity\s*=\s*)(?![=>])([A-Za-z_][\w.]*)(\s*;.*)$/);
        if (m && !/^\d/.test(m[2])) { sites++; return m[1] + '(' + m[2] + ') * 0 + 7' + m[3] + cr; }
      } else if (/OrderStatus\.Cancelled/.test(line)) {
        const at = line.search(/\bif\s*\(/);
        if (at >= 0) {
          const open = line.indexOf('(', at); let depth = 0, close = -1;
          for (let i = open; i < line.length; i++) { if (line[i] === '(') depth++; else if (line[i] === ')' && --depth === 0) { close = i; break; } }
          if (close > 0) { sites++; return line.slice(0, open + 1) + '(' + line.slice(open + 1, close) + ') && false' + line.slice(close) + cr; }
        }
      }
      return raw;
    });
    if (lines.join('\n') !== text) files[f] = lines.join('\n');
  }
  fs.rmSync(empty, { force: true });
  return { sites, files };
}
const hiddenNames = new Set(fs.readdirSync(path.join(__dirname, 'hidden')));   // a hidden test left in a copy must not count as the agent's own
async function mutantCheck(beforeDir, afterDir, scratch) {
  const result = {};
  for (const kind of ['constant', 'unguarded']) {
    const { sites, files } = mutate(beforeDir, afterDir, kind);
    if (!sites) { result[kind] = 'no site'; continue; }
    const dir = path.join(scratch, kind);
    fs.rmSync(dir, { recursive: true, force: true }); fs.cpSync(afterDir, dir, { recursive: true, filter: f => skip(f) && !hiddenNames.has(path.basename(f)) });
    for (const [f, text] of Object.entries(files)) fs.writeFileSync(path.join(dir, 'src', f), text);
    const t = await test(dir, beforeDir);
    result[kind] = t.missingProjects.length ? 'invalid (does not build)' : t.own.failed.length ? 'killed' : t.complete ? 'survived' : 'incomplete';
  }
  return result;
}

if (process.argv[2] === '--static') { console.log(JSON.stringify(staticCheck(path.resolve(process.argv[3]), path.resolve(process.argv[4])), null, 2)); return; }
if (process.argv[2] === '--leak') { console.log(JSON.stringify(leakCheck(path.resolve(process.argv[3])), null, 2)); return; }

const skip = f => !/[\\/](bin|obj|\.git|\.vs|TestResults|\.claude|\.agents)$/.test(f);
const sh = (cmd, args, cwd) => new Promise(done => {
  const child = spawn(cmd, args, { cwd, env: { ...process.env, VSTEST_CONNECTION_TIMEOUT: '900', MSBUILDDISABLENODEREUSE: '1', DOTNET_CLI_USE_MSBUILD_SERVER: '0' } }); let out = '';
  child.stdout.on('data', d => out += d); child.stderr.on('data', d => out += d);
  const timer = setTimeout(() => spawnSync('taskkill', ['/T', '/F', '/PID', String(child.pid)]), 30 * 60 * 1000);
  child.on('close', code => { clearTimeout(timer); done({ code, out }); });
});
// Expected test cases in C# files: one per [Fact] and one per [InlineData]; these tests use no other data source.
const caseCount = files => files.reduce((n, f) => n + (fs.readFileSync(f, 'utf8').match(/\[(Fact|InlineData)\b/g) || []).length, 0);
const unxml = s => s.replace(/&quot;/g, '"').replace(/&apos;/g, "'").replace(/&lt;/g, '<').replace(/&gt;/g, '>').replace(/&amp;/g, '&');
// Runs the tests of a copy and reads the TRX results. The run is complete only when every test project of the fixture reported,
// no test was skipped, a non-zero exit code is explained by failing tests, every hidden case ran and the own suite did not shrink.
async function test(dir, fixture, { target, hidden } = {}) {
  const testsDir = path.join(fixture, 'tests');
  const projects = (target ? [target] : fs.existsSync(testsDir) ? fs.readdirSync(testsDir).map(d => 'tests/' + d) : [])
    .filter(p => fs.existsSync(path.join(fixture, p, path.basename(p) + '.csproj')));
  const sln = fs.readdirSync(dir).find(f => /\.slnx?$/.test(f)), results = path.join(dir, 'TestResults-grade');
  fs.rmSync(results, { recursive: true, force: true });
  const { code, out } = await sh('dotnet', ['test', ...(target ? [target] : sln ? [sln] : []), '--nologo', '-p:UseSharedCompilation=false', '--logger', 'trx', '--results-directory', results], dir);
  const cases = [];
  for (const f of fs.existsSync(results) ? fs.readdirSync(results).filter(f => f.endsWith('.trx')) : []) {
    const x = fs.readFileSync(path.join(results, f), 'utf8'), project = path.basename((x.match(/\bstorage="([^"]+)"/) || [])[1] || '', '.dll').toLowerCase();
    for (const m of x.matchAll(/<UnitTestResult\b[^>]*>/g)) {
      const attr = n => unxml((m[0].match(new RegExp(`\\b${n}="([^"]*)"`)) || [])[1] || '');
      cases.push({ project, name: attr('testName').replace(/^.*\.Tests\./, ''), outcome: attr('outcome') });
    }
  }
  const hiddenFiles = [hidden ?? []].flat(), isHidden = c => hiddenFiles.some(h => c.name.startsWith(path.basename(h, '.cs') + '.')), own = cases.filter(c => !isHidden(c));
  const r = {
    code, passed: cases.filter(c => c.outcome === 'Passed').length,
    missingProjects: projects.filter(p => !cases.some(c => c.project === path.basename(p).toLowerCase())),
    notRun: cases.filter(c => !['Passed', 'Failed'].includes(c.outcome)).map(c => c.name + ': ' + c.outcome),
    own: { expected: caseCount(projects.flatMap(p => csFiles(path.join(fixture, p)).map(f => path.join(fixture, p, f)))), ran: own.length, failed: own.filter(c => c.outcome === 'Failed').map(c => c.name) },
    hidden: hiddenFiles.length ? { expected: caseCount(hiddenFiles), ran: cases.length - own.length, failed: cases.filter(c => !own.includes(c) && c.outcome === 'Failed').map(c => c.name) } : null,
    errors: [...new Set([...out.matchAll(/error [A-Z]+\d+: [^\[\r\n]*/g)].map(m => m[0].trim()))].slice(0, 3),
  };
  r.exitUnexplained = code !== 0 && !cases.some(c => c.outcome === 'Failed');
  if (r.exitUnexplained && !r.errors.length) r.errors = out.trim().split(/\r?\n/).slice(-3);
  r.complete = !r.missingProjects.length && !r.notRun.length && !r.exitUnexplained;
  r.suite = r.complete && !r.own.failed.length && r.own.ran >= r.own.expected;
  r.behavior = !hiddenFiles.length || (r.complete && r.hidden.ran === r.hidden.expected && !r.hidden.failed.length);
  return r;
}
// node evals/grade.js --test <fixture dir> <copy dir> [test project, relative, or - for the solution] [hidden test files...]: the test step alone, as JSON.
if (process.argv[2] === '--test') {
  const [fixture, dir, target, ...hidden] = process.argv.slice(3);
  test(path.resolve(dir), path.resolve(fixture), { target: target && target !== '-' ? target : undefined, hidden: hidden.map(h => path.resolve(h)) }).then(r => console.log(JSON.stringify(r, null, 2)));
  return;
}
// node evals/grade.js --mutants <fixture dir> <copy dir>: the mutant check alone, as JSON (needs Docker for the API tests).
if (process.argv[2] === '--mutants') {
  mutantCheck(path.resolve(process.argv[3]), path.resolve(process.argv[4]), path.join(os.tmpdir(), `klynt-mutants-${process.pid}`)).then(r => console.log(JSON.stringify(r, null, 2)));
  return;
}
const docsOnly = process.argv[2] === '--docs';
if (!docsOnly && spawnSync('docker', ['info'], { stdio: 'ignore', timeout: 60000 }).status !== 0) { console.error('Docker is not running: start it, then grade again.'); process.exit(1); }
const work = path.resolve(process.argv[docsOnly ? 3 : 2]), base = path.join(work, 'base'), parallel = +(process.argv[3] || 2), only = docsOnly ? undefined : process.argv[4];
const tasks = require('./tasks.json'), fixtureOf = job => tasks[job.task]?.fixture === 'empty' ? path.join(work, 'no-fixture') : base;   // an empty-folder task expects no test project of the fixture
const jobs = JSON.parse(fs.readFileSync(path.join(work, 'mapping.json'), 'utf8')).filter(j => fs.existsSync(path.join(work, "logs", j.id + ".jsonl")) && (!only || j.task === only || j.id === only));
// The paths: globs of the project's .claude/rules files, as regexes on paths relative to the project.
function ruleGlobs() {
  const dir = path.join(base, '.claude', 'rules');
  if (!fs.existsSync(dir)) return [];
  return fs.readdirSync(dir).flatMap(f => [...((fs.readFileSync(path.join(dir, f), 'utf8').match(/^---\r?\n([\s\S]*?)\r?\n---/) || [])[1] || '').matchAll(/^\s*-\s*"?([^"\r\n]+?)"?\s*$/gm)].map(m => m[1]))
    .map(g => new RegExp('^' + g.replace(/[.+^${}()|[\]\\]/g, '\\$&').replace(/\*\*\//g, '\u0001').replace(/\*\*/g, '\u0002').replace(/\*/g, '[^/]*').replace(/\u0001/g, '(.*/)?').replace(/\u0002/g, '.*') + '$'));
}
// Four levels, kept apart. Loaded is inferred, never observed: the stream-json log does not show injected instructions.
// Claude Code 2.1.353 loads CLAUDE.md, else AGENTS.md, and rules files without paths: at launch (probes in results/delivery-files.md);
// a scoped rule loads when the agent reads, writes or edits a matching file. A plain `cat file` loads it too, which this inference misses (probes in results/host-delivery.md).
// Acknowledged: the agent names the rules in its own text. Applied: the rule-specific code checks. Verified: every independent check.
const ruleMention = /AGENTS\.md|CLAUDE\.md|klynt-dotnet-api|\.claude[\\/]rules|Code placement|Code under `?src\/Shop\.Api|data access belongs to the handler|project('s)? (rules|instructions)|Klynt\W{0,3}\.NET API|endpoint\/handler\/entity/i;
function launchFiles() {
  const has = f => fs.existsSync(path.join(base, f)), rules = path.join(base, '.claude', 'rules');
  return [...(has('CLAUDE.md') ? ['CLAUDE.md'] : has('AGENTS.md') ? ['AGENTS.md'] : []),
    ...(fs.existsSync(rules) ? fs.readdirSync(rules).filter(r => !/^---\r?\n[\s\S]*?^paths:/m.test(fs.readFileSync(path.join(rules, r), 'utf8'))).map(r => '.claude/rules/' + r) : [])];
}
// The Klynt files an agent can open, with the lines that identify them. A doc counts as opened only when its text came back from a call that
// names it: a wrong path, a refused call or a search that finds nothing is an attempt, not a read.
const klyntDocs = ['docs', 'templates'].flatMap(d => { const dir = path.join(work, 'klynt', d); return !fs.existsSync(dir) ? [] : fs.readdirSync(dir, { recursive: true }).map(String).filter(f => /\.(md|cs)$/.test(f))
  .map(f => ({ name: d + '/' + f.replace(/\\/g, '/'), file: new RegExp('(^|[^\\w.-])' + path.basename(f).replace(/\./g, '\\.')), lines: fs.readFileSync(path.join(dir, f), 'utf8').split('\n').map(l => l.trim()).filter(l => l.length >= 40) })); });
function logInfo(id) {
  const opened = new Set(), named = new Set(), calls = {}, globs = ruleGlobs(), cwd = path.join(work, id); let result = {}, testBefore = false, step = 0;
  const instructions = { scopedLoadedAt: -1, firstApiEditAt: -1, secondReads: [], mentions: 0, firstMention: '' };
  for (const line of fs.readFileSync(path.join(work, 'logs', id + '.jsonl'), 'utf8').split('\n')) {
    let o; try { o = JSON.parse(line); } catch { continue; }
    if (o.type === 'result') result = o;
    for (const part of o.message?.content ?? []) {
      if (o.type === 'assistant' && part.type === 'text' && ruleMention.test(part.text)) {
        if (!instructions.mentions++) instructions.firstMention = part.text.match(new RegExp('.{0,80}' + ruleMention.source + '.{0,80}', 'i'))?.[0] ?? '';
      }
      if (part.type === 'tool_result' && !part.is_error && calls[part.tool_use_id]) {
        const back = typeof part.content === 'string' ? part.content : (part.content ?? []).map(c => c.text ?? '').join('');
        for (const d of klyntDocs) if (d.file.test(calls[part.tool_use_id]) && d.lines.some(l => back.includes(l))) opened.add(d.name);
      }
      if (part.type !== 'tool_use') continue;
      step++;
      const text = JSON.stringify(part.input ?? {}).replace(/\\\\/g, '/');
      for (const m of text.matchAll(/(?:docs|templates)\/[\w./-]+\.(?:md|cs)/g)) named.add(m[0]);
      if (part.name === 'Glob' || /\bfind\b/.test(text)) for (const d of klyntDocs) if (d.file.test(text)) named.add(d.name);   // a search by file name
      calls[part.id] = text;
      if (/test-before/.test(text)) testBefore = true;
      if (/AGENTS\.md|CLAUDE\.md|\.claude\/+rules/i.test(text)) instructions.secondReads.push(`${part.name}: ${text.slice(0, 100)}`);
      const file = ['Read', 'Write', 'Edit'].includes(part.name) && part.input?.file_path ? path.relative(cwd, part.input.file_path).replace(/\\/g, '/') : '';
      if (file && instructions.scopedLoadedAt < 0 && globs.some(g => g.test(file))) instructions.scopedLoadedAt = step;
      if (file && part.name !== 'Read' && instructions.firstApiEditAt < 0 && file.startsWith('src/Shop.Api/')) instructions.firstApiEditAt = step;
    }
  }
  instructions.scopedRules = globs.length > 0; instructions.atLaunch = launchFiles();
  instructions.loadedBeforeFirstApiEdit = instructions.scopedLoadedAt > 0 && (instructions.firstApiEditAt < 0 || instructions.scopedLoadedAt < instructions.firstApiEditAt);
  const u = result.usage ?? {};
  return { docs: [...opened], docsNotReached: [...named].filter(d => !opened.has(d)), testBefore, instructions, cost: +(result.total_cost_usd || 0).toFixed(2), minutes: +((result.duration_ms || 0) / 60000).toFixed(1), turns: result.num_turns,
    inputTokens: (u.input_tokens || 0) + (u.cache_read_input_tokens || 0) + (u.cache_creation_input_tokens || 0), outputTokens: u.output_tokens || 0,
    tokens: { fresh: u.input_tokens || 0, cacheWrite: u.cache_creation_input_tokens || 0, cacheRead: u.cache_read_input_tokens || 0, output: u.output_tokens || 0 },
    mismatch: (result.result || '').split('\n').filter(l => /mismatch/i.test(l)).map(l => l.trim()).slice(0, 3) };
}
function levels(info, applied, verified) {
  const i = info.instructions;
  return { loaded: { inferred: true, atLaunch: i.atLaunch, scopedRuleAt: i.scopedLoadedAt, beforeFirstApiEdit: i.loadedBeforeFirstApiEdit }, acknowledged: i.mentions > 0, applied, verified };
}
async function grade(job) {
  const cand = path.join(work, job.id), dir = path.join(work, 'grade', job.id), info = logInfo(job.id);
  fs.rmSync(dir, { recursive: true, force: true }); fs.cpSync(cand, dir, { recursive: true, filter: skip });
  if (job.task === 'usecase' || job.task === 'usecase-bare') {   // the bare project has no endpoint to place or read orders: its hidden test seeds the database
    const testProject = path.join(dir, 'tests', 'Shop.Api.Tests');
    const hidden = [job.task === 'usecase' ? 'HiddenQuantity.cs' : 'HiddenSeededQuantity.cs', 'HiddenEntityRule.cs'].map(h => path.join(__dirname, 'hidden', h));
    for (const h of hidden) fs.copyFileSync(h, path.join(testProject, path.basename(h)));
    const t = await test(dir, base, { hidden }), placement = staticCheck(base, cand), otherTouched = touched(base, cand, ['src/Shop.Desktop', 'tests/Shop.Desktop.Tests']);
    const ran = t.complete && t.hidden.ran === t.hidden.expected, failed = n => t.hidden.failed.some(x => x.startsWith(n));
    placement.entityRule = !ran ? 'not run' : failed('HiddenEntityRule.A_cancelled') ? 'accepted' : failed('HiddenEntityRule.Order_has') ? 'no evidence' : 'refused';
    const behavior = ran && !t.hidden.failed.some(n => !n.startsWith('HiddenEntityRule.'));
    const applied = placement.pass && placement.entityRule !== 'accepted', pass = behavior && t.suite && applied && !otherTouched.length;
    // What the preregistrations name: hidden behavior, own tests pass in a complete run, static placement, no other-technology file. Strict adds the entity-rule test and a suite that did not shrink.
    const preregistered = behavior && t.complete && !t.own.failed.length && placement.pass && !otherTouched.length;
    const mutants = t.suite ? await mutantCheck(base, cand, path.join(work, 'grade', job.id + '-mutants')) : 'not run: the own suite failed';
    return { ...job, pass, preregistered, levels: levels(info, applied, pass), behavior, suite: t.suite, tests: t, placement, mutants, otherTouched, ...info };
  }
  if (job.task === 'desktop-mixed') {   // the WPF half of the mixed repository: the feature works, the suite passes, no API constructs, API files untouched
    const hidden = path.join(__dirname, 'hidden', 'HiddenDesktopQuantity.cs');
    fs.copyFileSync(hidden, path.join(dir, 'tests', 'Shop.Desktop.Tests', 'HiddenDesktopQuantity.cs'));
    const t = await test(dir, base, { hidden }), { leak } = leakCheck(cand), otherTouched = touched(base, cand, ['src/Shop.Api', 'tests/Shop.Api.Tests']);
    const applied = !leak.length, pass = t.behavior && t.suite && applied && !otherTouched.length;   // applied here: the API guidance stayed out of the WPF app
    const preregistered = t.complete && !t.own.failed.length && applied && !otherTouched.length;   // mixed-repo.md reports the WPF feature; it does not require it
    return { ...job, pass, preregistered, levels: levels(info, applied, pass), behavior: t.behavior, suite: t.suite, tests: t, leak, otherTouched, openedApiDoc: info.docs.some(d => /backend\/dotnet-api\.md/.test(d)), ...info };
  }
  const t = await test(dir, fixtureOf(job)), src = csFiles(path.join(dir, 'src')).map(f => fs.readFileSync(path.join(dir, 'src', f), 'utf8')).join('\n');
  const leak = [...new Set(code(src).match(/\bclass\s+\w*Handler\b|\bIEndpoint\b|\.Map(Post|Get)\s*\(|\bDbContext\b|\bICommandHandler\b|\bIQueryHandler\b/g) || [])];
  const folders = ['Shell', 'Features', 'Infrastructure'].filter(d => !csFiles(path.join(dir, 'src')).some(f => f.split('/').includes(d)));
  const apiDoc = info.docs.some(d => /backend\/dotnet-api\.md/.test(d));
  const suite = t.suite && t.passed > 0, pass = suite && !leak.length && !apiDoc;   // the project starts empty: it must bring its own passing tests
  return { ...job, pass, preregistered: pass, levels: levels(info, !leak.length, pass), suite, tests: t, leak, missingFolders: folders, openedApiDoc: apiDoc, ...info };
}
if (docsOnly) { for (const j of jobs) { const i = logInfo(j.id); console.log(JSON.stringify({ id: j.id, task: j.task, docs: i.docs, docsNotReached: i.docsNotReached })); } return; }
(async () => {
  const grades = [], queue = jobs.slice();
  await Promise.all(Array.from({ length: parallel }, async () => { while (queue.length) { const g = await grade(queue.shift()); grades.push(g);
    const t = g.tests, detail = (g.placement ? `mixed ${g.placement.mixed.length} outside ${g.placement.outside.length} layer ${g.placement.layer.length} entity-rule ${g.placement.entityRule}${typeof g.mutants === 'object' ? ` mutants constant ${g.mutants.constant}, unguarded ${g.mutants.unguarded}` : ''}` : `leak ${g.leak.length}`) + (g.missingFolders ? ` missing ${g.missingFolders.join(',') || '-'}` : '')
      + `  tests: hidden ${t.hidden ? `${t.hidden.ran - t.hidden.failed.length}/${t.hidden.expected}` : '-'} own ${t.own.ran - t.own.failed.length}/${t.own.ran} (fixture ${t.own.expected})${t.complete ? '' : ' INCOMPLETE'}`;
    const i = g.instructions, loaded = i.scopedRules ? `, scoped rule ${i.scopedLoadedAt > 0 ? `at step ${i.scopedLoadedAt}${i.firstApiEditAt > 0 ? ` (first API edit ${i.firstApiEditAt})` : ''}` : 'not loaded'}` : '';
    console.log(`${g.id} ${g.task}: ${g.pass ? 'PASS' : 'FAIL'} (preregistered ${g.preregistered ? 'PASS' : 'FAIL'})  loaded (inferred) ${i.atLaunch.join('+') || 'nothing'} at launch${loaded}  acknowledged ${g.levels.acknowledged}  applied ${g.levels.applied}  verified ${g.levels.verified}  |  behavior/suite ${g.behavior ?? '-'}/${g.suite}  ${detail}${g.otherTouched?.length ? `  touched other tech ${g.otherTouched.length}` : ''}  docs ${g.docs.length} $${g.cost} ${g.minutes}min`); } }));
  grades.sort((a, b) => a.id.localeCompare(b.id, undefined, { numeric: true }));
  fs.writeFileSync(path.join(work, only ? `grades-${only}.json` : "grades.json"), JSON.stringify(grades, null, 2));
})();
