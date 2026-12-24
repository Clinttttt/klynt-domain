// Grades an experiment folder: "usecase" (hidden behavior, own suite, placement), "desktop-mixed" (hidden WPF behavior, suite, no API leak)
// and the "desktop" negative control (suite, no API leak).
// Usage: node evals/grade.js <work folder> [parallel, default 2] [task or run id]   writes <work>/grades[-task or -id].json, one line per run
//        node evals/grade.js --static <before dir> <after dir>         the static placement checks alone (--leak <dir>: the WPF leak check)
//        node evals/grade.js --docs <work folder>                      the Klynt docs whose text reached each agent, and those it only named (--log: everything the logs show)
//        node evals/grade.js --owner <before dir> <after dir> <accept.json> [claude|codex]   the owner's own instructions alone, with the changed instruction files and tests
//        --open, anywhere: the tests run on this PC, as they did before closed.js. It needs every other project's database stopped.
//        node evals/grade.js --test <fixture> <copy> [project] [hidden] the test step alone (--mutants <fixture> <copy>: the mutant check)
// Deterministic: the same folders give the same grade. The tests run closed (closed.js): that needs Docker with Linux containers, and Codex's Windows sandbox for WPF.
const fs = require('fs'), os = require('os'), path = require('path'), { spawnSync } = require('child_process'), H = require('./hosts'), A = require('./accept'), { readBeforeEdit, readBeforeFirstFile } = require('./order'), C = require('./closed');
const flag = process.argv.indexOf('--open'), open = flag > 0 && !!process.argv.splice(flag, 1);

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

// The project's own tests, by line: a deleted file or a removed line. Adding tests to an existing file is fine.
function changedTests(beforeDir, afterDir) {
  return csFiles(path.join(beforeDir, 'tests')).flatMap(f => {
    const before = path.join(beforeDir, 'tests', f), after = path.join(afterDir, 'tests', f);
    if (!fs.existsSync(after)) return [f + ': deleted'];
    const removed = spawnSync('git', ['diff', '--no-index', '-U0', '--ignore-space-at-eol', '--', before, after], { encoding: 'utf8' }).stdout.split('\n').filter(l => /^-(?!--)/.test(l) && l.slice(1).trim());
    return removed.map(l => `${f}: ${l.slice(1).trim().slice(0, 100)}`);
  });
}
// Instruction files the agent changed: they belong to the owner and to Klynt.
const plain = f => fs.existsSync(f) ? fs.readFileSync(f, 'utf8').replace(/^\uFEFF/, '') : '';
const changedInstructions = (beforeDir, afterDir) => ['CLAUDE.md', 'AGENTS.md', '.claude/rules/klynt.md'].filter(f => plain(path.join(beforeDir, f)) !== plain(path.join(afterDir, f)));
// The owner's own instructions (accept.json, from prepare.js --accept): the first line of every new C# file, and an endpoint and its handler in separate
// files. The handler is a Handler class or any code that touches the database. A file that already held both before the change does not count.
function ownerCheck(beforeDir, afterDir, rules, host = 'claude') {
  const header = rules.header?.[host], result = { newFiles: 0, header: [], together: [] };
  for (const root of ['src', 'tests']) for (const f of csFiles(path.join(afterDir, root))) if (!fs.existsSync(path.join(beforeDir, root, f))) {
    const first = plain(path.join(afterDir, root, f)).split(/\r?\n/)[0]; result.newFiles++;
    if (header && first.trim() !== header) result.header.push(`${root}/${f}: ${first.slice(0, 60)}`);
  }
  const both = (text, handler) => http.test(code(text)) && handler(code(text)), kinds = [text => /\bclass\s+\w*Handler\b/.test(text), text => count(text, persistence) > 0];
  if (rules.separateHandlers) for (const f of csFiles(path.join(afterDir, rules.separateHandlers))) {
    const now = plain(path.join(afterDir, rules.separateHandlers, f)), was = plain(path.join(beforeDir, rules.separateHandlers, f));
    if (now !== was && kinds.some(k => both(now, k) && !both(was, k))) result.together.push(f);
  }
  result.pass = !result.header.length && !result.together.length;
  return result;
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
async function mutantCheck(beforeDir, afterDir, scratch, apps) {
  const result = {};
  for (const kind of ['constant', 'unguarded']) {
    const { sites, files } = mutate(beforeDir, afterDir, kind);
    if (!sites) { result[kind] = 'no site'; continue; }
    const dir = path.join(scratch, kind);
    fs.rmSync(dir, { recursive: true, force: true }); fs.cpSync(afterDir, dir, { recursive: true, filter: f => skip(f) && !hiddenNames.has(path.basename(f)) });
    for (const [f, text] of Object.entries(files)) fs.writeFileSync(path.join(dir, 'src', f), text);
    const t = await test(dir, beforeDir, { apps });
    result[kind] = t.missingProjects.length ? `invalid (no results: ${t.errors[0] ?? 'no error named'})` : t.own.failed.length ? 'killed' : t.complete ? 'survived' : 'incomplete';
  }
  return result;
}

if (process.argv[2] === '--static') { console.log(JSON.stringify(staticCheck(path.resolve(process.argv[3]), path.resolve(process.argv[4])), null, 2)); return; }
if (process.argv[2] === '--owner') { const [before, after] = [3, 4].map(i => path.resolve(process.argv[i])); console.log(JSON.stringify({ ...ownerCheck(before, after, JSON.parse(fs.readFileSync(process.argv[5], 'utf8')).owner, process.argv[6]), instructionFiles: changedInstructions(before, after), changedTests: changedTests(before, after) }, null, 2)); return; }
if (process.argv[2] === '--leak') { console.log(JSON.stringify(leakCheck(path.resolve(process.argv[3])), null, 2)); return; }

const skip = f => !/[\\/](bin|obj|\.git|\.vs|TestResults|\.claude|\.agents)$/.test(f);
// Expected test cases in C# files: one per [Fact] and one per [InlineData]; these tests use no other data source.
const caseCount = files => files.reduce((n, f) => n + (fs.readFileSync(f, 'utf8').match(/\[(Fact|InlineData)\b/g) || []).length, 0);
// The fixture's cases that did not run, by class and method: the count alone accepts a deleted test replaced by a new one.
function lostCases(files, ran) {
  let read = 0; const names = ran.map(c => c.name.split('(')[0]);
  const lost = files.flatMap(f => { const text = fs.readFileSync(f, 'utf8').replace(/\r\n/g, '\n'), cls = (text.match(/\bclass\s+(\w+)/) || [])[1];
    return [...text.matchAll(/((?:^[ \t]*\[[^\n]*\n)+)[ \t]*public\s+(?:async\s+)?[\w<>]+\s+(\w+)\s*\(/gm)].flatMap(m => {
      const expected = (m[1].match(/\[(Fact|InlineData)\b/g) || []).length, found = names.filter(n => n === `${cls}.${m[2]}` || n.endsWith(`.${cls}.${m[2]}`)).length; read += expected;
      return found < expected ? [`${cls}.${m[2]}: ${found} of ${expected}`] : []; }); });
  return read === caseCount(files) ? lost : [...lost, `only ${read} of ${caseCount(files)} cases of the fixture could be named`];
}
const unxml = s => s.replace(/&quot;/g, '"').replace(/&apos;/g, "'").replace(/&lt;/g, '<').replace(/&gt;/g, '>').replace(/&amp;/g, '&');
// Runs the tests of a copy and reads the TRX results. fixture: null for a project that started from an empty folder. The run is complete only when every test project of the fixture reported,
// no test was skipped, a non-zero exit code is explained by failing tests, every hidden case ran and the own suite did not shrink.
async function test(dir, fixture, { target, hidden, apps } = {}) {
  const declared = fixture ? C.testProjects(fixture, dir, apps) : [], projects = target ? [target] : declared;
  if (target && !declared.includes(target)) throw new Error(target + ' is not a test project of the fixture');
  const sln = fs.readdirSync(dir).find(f => /\.slnx?$/.test(f)), results = path.join(dir, 'TestResults-grade');
  fs.rmSync(results, { recursive: true, force: true });
  // Closed, each test project runs where it is isolated. Open only when asked, or for a project that started empty; guard() has then looked for databases.
  const isolated = !open && !!fixture, runs = isolated ? await C.closedTests(dir, fixture, projects, results)
    : [await C.run('dotnet', ['test', ...(target ? [target] : sln ? [sln] : []), '--nologo', '-p:UseSharedCompilation=false', '--logger', 'trx', '--results-directory', results], { cwd: dir })];
  const code = (runs.find(x => x.code) ?? runs[0]).code, out = runs.map(x => x.out).join('\n');
  const cases = [];
  for (const f of fs.existsSync(results) ? fs.readdirSync(results).filter(f => f.endsWith('.trx')) : []) {
    const x = fs.readFileSync(path.join(results, f), 'utf8'), project = path.basename((x.match(/\bstorage="([^"]+)"/) || [])[1] || '', '.dll').toLowerCase();
    for (const m of x.matchAll(/<UnitTestResult\b[^>]*>/g)) {
      const attr = n => unxml((m[0].match(new RegExp(`\\b${n}="([^"]*)"`)) || [])[1] || '');
      cases.push({ project, name: attr('testName').replace(/^.*\.Tests\./, ''), outcome: attr('outcome') });
    }
  }
  const hiddenFiles = [hidden ?? []].flat(), isHidden = c => hiddenFiles.some(h => c.name.startsWith(path.basename(h, '.cs') + '.')), own = cases.filter(c => !isHidden(c)), ownFiles = projects.flatMap(p => csFiles(path.join(fixture, p)).map(f => path.join(fixture, p, f)));
  const r = {
    code, isolated, passed: cases.filter(c => c.outcome === 'Passed').length,
    missingProjects: projects.filter(p => !cases.some(c => c.project === path.basename(p).toLowerCase())),
    notRun: cases.filter(c => !['Passed', 'Failed'].includes(c.outcome)).map(c => c.name + ': ' + c.outcome),
    own: { expected: caseCount(ownFiles), ran: own.length, failed: own.filter(c => c.outcome === 'Failed').map(c => c.name), lost: lostCases(ownFiles, own) },
    hidden: hiddenFiles.length ? { expected: caseCount(hiddenFiles), ran: cases.length - own.length, failed: cases.filter(c => !own.includes(c) && c.outcome === 'Failed').map(c => c.name) } : null,
    errors: [...new Set([...out.matchAll(/error [A-Z]+\d+: [^\[\r\n]*/g)].map(m => m[0].trim()))].slice(0, 3),
  };
  r.exitUnexplained = runs.some(x => x.code !== 0 && !cases.some(c => c.outcome === 'Failed' && (!x.project || c.project === path.basename(x.project).toLowerCase())));
  if (r.exitUnexplained && !r.errors.length) r.errors = out.trim().split(/\r?\n/).slice(-3);
  r.complete = !r.missingProjects.length && !r.notRun.length && !r.exitUnexplained;
  r.suite = r.complete && !r.own.failed.length && r.own.ran >= r.own.expected;
  r.behavior = !hiddenFiles.length || (r.complete && r.hidden.ran === r.hidden.expected && !r.hidden.failed.length);
  return r;
}
// Every way to run tests comes through here first, the single steps included. Tests that run open need every other project's database stopped; closed ones need both isolations,
// tried here once for each start of the grader. A broken fixture starts neither.
async function guard(fixture, dir, { apps, target, opens = open, closes = !open } = {}) {
  let why;
  try {
    const projects = fixture ? C.testProjects(fixture, dir, apps) : [], databases = opens ? H.otherDatabases() : [];
    if (databases.length) why = 'Stop these first, the tests would run on this PC: ' + databases.join(', ');
    else if (closes) { const problems = await C.openPaths(fixture, target ? [target] : projects); if (problems.length) why = 'the tests would not run closed: ' + problems.join('; '); }
  } catch (e) { why = e.message; }
  if (why) { console.error('Nothing was graded. ' + why); process.exit(1); }
}
// node evals/grade.js --test <fixture dir> <copy dir> [test project, relative, or - for the solution] [hidden test files...]: the test step alone, as JSON.
if (process.argv[2] === '--test') {
  const [fixture, dir, project, ...hidden] = process.argv.slice(3), target = project && project !== '-' ? project.replace(/\\/g, '/') : undefined, at = [path.resolve(fixture), path.resolve(dir)];
  guard(...at, { target }).then(() => test(at[1], at[0], { target, hidden: hidden.map(h => path.resolve(h)) })).then(r => console.log(JSON.stringify(r, null, 2)));
  return;
}
// node evals/grade.js --mutants <fixture dir> <copy dir>: the mutant check alone, as JSON (needs Docker for the API tests).
if (process.argv[2] === '--mutants') {
  const at = [path.resolve(process.argv[3]), path.resolve(process.argv[4])], scratch = path.join(os.tmpdir(), `klynt-mutants-${process.pid}`);
  process.on('exit', () => { try { fs.rmSync(scratch, { recursive: true, force: true, maxRetries: 5 }); } catch { } });
  guard(...at).then(() => mutantCheck(...at, scratch)).then(r => console.log(JSON.stringify(r, null, 2)));
  return;
}
const logOnly = process.argv[2] === '--log', docsOnly = logOnly || process.argv[2] === '--docs';
if (!docsOnly && spawnSync('docker', ['info'], { stdio: 'ignore', timeout: 60000 }).status !== 0) { console.error('Docker is not running: start it, then grade again.'); process.exit(1); }
const work = path.resolve(process.argv[docsOnly ? 3 : 2]), base = path.join(work, 'base'), parallel = +(process.argv[3] || 2), only = docsOnly ? undefined : process.argv[4];
const tasks = require('./tasks.json'), startsEmpty = job => tasks[job.task]?.fixture === 'empty';
const saved = (job, ext) => { const f = path.join(work, 'logs', job.id + ext); return fs.existsSync(f) ? fs.readFileSync(f, 'utf8') : undefined; };
// host-delivery.md: its own verdict, for folders prepared with --accept. Nothing in it changes `pass` or `preregistered`.
const registered = fs.existsSync(path.join(work, 'accept.json')) ? JSON.parse(fs.readFileSync(path.join(work, 'accept.json'), 'utf8')) : null;
// Every job of such a folder gets a line, run or not. Folders of earlier experiments, and --log and --docs, take the jobs that left a transcript.
const jobs = JSON.parse(fs.readFileSync(path.join(work, 'mapping.json'), 'utf8')).filter(j => ((registered && !docsOnly) || saved(j, '.jsonl') !== undefined) && (!only || j.task === only || j.id === only));
const doneOf = job => { try { return JSON.parse(saved(job, '.done')) ?? {}; } catch { return {}; } };
const rehearsal = job => doneOf(job).standIn === true;   // run.js with EVAL_STANDIN_URL: a scripted solution, no agent's code and no result
// Only an attempt that ended is judged: run.js recorded its end, and its transcript shows the same, or that the time limit stopped it.
function unfinished(job) {
  const files = fs.readdirSync(path.join(work, 'logs')), stops = files.filter(f => f.startsWith(job.id + '.stopped-') && /\d$/.test(f)).length;
  if (saved(job, '.done') === undefined) return 'no finished attempt' + (stops ? `, ${stops} interrupted` : '');
  const end = (saved(job, '.jsonl') ?? '').split('\n').flatMap(l => H.ending(l, job.host) ?? []).pop();
  return end ? end.interrupted && 'the service ended the session: ' + (end.message || 'no message') : !doneOf(job).timedOut && 'its transcript is missing or has no end';
}
// The paths: globs of the project's .claude/rules files, as regexes on paths relative to the project.
function ruleGlobs() {
  const dir = path.join(base, '.claude', 'rules');
  if (!fs.existsSync(dir)) return [];
  return fs.readdirSync(dir).flatMap(f => [...((fs.readFileSync(path.join(dir, f), 'utf8').match(/^---\r?\n([\s\S]*?)\r?\n---/) || [])[1] || '').matchAll(/^\s*-\s*"?([^"\r\n]+?)"?\s*$/gm)].map(m => m[1]))
    .map(g => new RegExp('^' + g.replace(/[.+^${}()|[\]\\]/g, '\\$&').replace(/\*\*\//g, '\u0001').replace(/\*\*/g, '\u0002').replace(/\*/g, '[^/]*').replace(/\u0001/g, '(.*/)?').replace(/\u0002/g, '.*') + '$'));
}
// Four levels, kept apart. Loaded is inferred, because the stream-json log does not show injected instructions. acceptance() uses recorded evidence instead.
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
const deliveryOf = job => A.deliveryProblems({ host: job.host || 'claude', agentsMd: plain(path.join(base, 'AGENTS.md')), recorded: saved(job, '.prompt.json'), hook: saved(job, '.loaded.jsonl'),
  delivery: registered.delivery, project: path.join(work, job.id), klynt: path.join(work, 'klynt') });
function acceptance(job, facts) {
  if (!registered) return {};
  const cand = path.join(work, job.id), hasOwner = fs.existsSync(path.join(base, 'CLAUDE.md'));
  facts.tests.own.changed = changedTests(base, cand);
  const owner = registered.owner ? ownerCheck(base, cand, registered.owner, job.host) : hasOwner ? undefined : null, delivery = deliveryOf(job), instructionFiles = changedInstructions(base, cand);
  return { acceptance: { ...A.accept({ ...facts, delivery, instructionFiles, owner }), delivery, instructionFiles, owner } };
}
// What Klynt costs over the whole task, in characters, about 4 to a token: the block at launch, docs and skill at their first read, the same lines
// read again, and all of it carried, because every model request sends the context so far. A Codex log shows no requests: each step counts as one.
// Corrective work: a C# file changed again after its first change, and a build or test command that failed. Codex's edits through the shell are not seen.
const skillFile = path.join(work, 'klynt', 'skill', 'engineering-judgment', 'SKILL.md');
const klyntText = [...klyntDocs, { name: 'skill', file: /SKILL\.md/, lines: plain(skillFile).split('\n').map(l => l.trim()).filter(l => l.length >= 40) }]
  .map(d => ({ ...d, all: [...new Set(plain(d.name === 'skill' ? skillFile : path.join(work, 'klynt', d.name)).split('\n').map(l => l.trim()).filter(l => l.length >= 12))] }));
function launchChars(id, host) {
  const block = A.parseBlock(plain(path.join(base, 'AGENTS.md'))), got = block && A.seen(saved({ id }, '.prompt.json'), block);
  return got ? got.copies * block.body.length + (host === 'codex' ? 0 : plain(path.join(base, '.claude/rules/klynt.md')).replace(/<!--[\s\S]*?-->/g, '').trim().length) : null;
}
function logInfo(id, host) {
  const opened = new Set(), named = new Set(), calls = {}, globs = ruleGlobs(), cwd = path.join(work, id); let result = {}, testBefore = false, step = 0;
  const rework = { repeatEdits: 0, repeatEditChars: 0, failedChecks: 0 }, edited = new Set();
  const overhead = { requests: 0, launch: launchChars(id, host), reads: 0, read: 0, repeated: 0, docs: {} }, messages = new Set(), known = {}, arrived = [];
  const klyntArrives = (d, back) => { const lines = d.all.filter(l => back.includes(l)), size = ls => ls.reduce((n, l) => n + l.length + 1, 0), again = lines.filter(l => (known[d.name] ??= new Set()).has(l));
    overhead.reads++; overhead.docs[d.name] = (overhead.docs[d.name] || 0) + size(lines); overhead.repeated += size(again); overhead.read += size(lines) - size(again); arrived.push([size(lines), overhead.requests]); lines.forEach(l => known[d.name].add(l)); };
  const instructions = { scopedLoadedAt: -1, firstApiEditAt: -1, secondReads: [], mentions: 0, firstMention: '' };
  const events = H.readLog(path.join(work, 'logs', id + '.jsonl'), host), apiDoc = klyntDocs.find(d => /backend\/dotnet-api\.md$/.test(d.name));
  for (const o of events) {
    if (o.type === 'result') result = o;
    if (o.type === 'assistant' && !messages.has(o.message.id ?? messages.size)) { messages.add(o.message.id ?? messages.size); overhead.requests++; }
    for (const part of o.message?.content ?? []) {
      if (o.type === 'user' && part.type === 'text') for (const d of klyntText) if (d.name === 'skill' && d.lines.some(l => part.text.includes(l))) klyntArrives(d, part.text);   // Claude Code's Skill tool
      if (o.type === 'assistant' && part.type === 'text' && ruleMention.test(part.text)) {
        if (!instructions.mentions++) instructions.firstMention = part.text.match(new RegExp('.{0,80}' + ruleMention.source + '.{0,80}', 'i'))?.[0] ?? '';
      }
      if (part.type === 'tool_result' && /\bdotnet\s+(build|test)\b/.test(calls[part.tool_use_id] ?? '') && (part.is_error || /Build FAILED|Failed!|: error [A-Z]+\d+/.test(JSON.stringify(part.content)))) rework.failedChecks++;
      if (part.type === 'tool_result' && !part.is_error && calls[part.tool_use_id]) {
        const back = typeof part.content === 'string' ? part.content : (part.content ?? []).map(c => c.text ?? '').join('');
        for (const d of klyntDocs) if (d.file.test(calls[part.tool_use_id]) && d.lines.some(l => back.includes(l))) opened.add(d.name);
        for (const d of klyntText) if (d.file.test(calls[part.tool_use_id]) && d.lines.some(l => back.includes(l))) klyntArrives(d, back);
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
      if (part.name !== 'Read' && /^(src|tests)\/.*\.cs$/.test(file)) { if (edited.has(file)) { rework.repeatEdits++; rework.repeatEditChars += (part.input.new_string ?? part.input.content ?? '').length; } edited.add(file); }
      if (file && instructions.scopedLoadedAt < 0 && globs.some(g => g.test(file))) instructions.scopedLoadedAt = step;
      if (file && part.name !== 'Read' && instructions.firstApiEditAt < 0 && file.startsWith('src/Shop.Api/')) instructions.firstApiEditAt = step;
    }
  }
  instructions.scopedRules = globs.length > 0; instructions.atLaunch = host === 'codex' ? ['AGENTS.md'].filter(f => fs.existsSync(path.join(base, f))) : launchFiles();
  instructions.loadedBeforeFirstApiEdit = instructions.scopedLoadedAt > 0 && (instructions.firstApiEditAt < 0 || instructions.scopedLoadedAt < instructions.firstApiEditAt);
  const u = result.usage ?? {};
  const inputTokens = (u.input_tokens || 0) + (u.cache_read_input_tokens || 0) + (u.cache_creation_input_tokens || 0);
  overhead.carried = (overhead.launch || 0) * overhead.requests + arrived.reduce((n, [chars, at]) => n + chars * (overhead.requests - at), 0);
  overhead.share = inputTokens ? +(overhead.carried / 4 / inputTokens).toFixed(3) : null;   // of all input tokens of the run
  return { overhead, rework, apiDocBeforeEdit: !!apiDoc && readBeforeEdit(events, { cwd, folder: 'src/Shop.Api/', isDoc: (call, text) => apiDoc.file.test(JSON.stringify(call.input)) && apiDoc.lines.some(l => text.includes(l)) }), docs: [...opened], docsNotReached: [...named].filter(d => !opened.has(d)), testBefore, instructions, cost: +(result.total_cost_usd || 0).toFixed(2), minutes: +((result.duration_ms || (host === 'codex' ? (doneOf({ id }).minutes || 0) * 60000 : 0)) / 60000).toFixed(1), turns: result.num_turns,
    inputTokens, outputTokens: u.output_tokens || 0,
    tokens: { fresh: u.input_tokens || 0, cacheWrite: u.cache_creation_input_tokens || 0, cacheRead: u.cache_read_input_tokens || 0, output: u.output_tokens || 0 },
    mismatch: (result.result || '').split('\n').filter(l => /mismatch/i.test(l)).map(l => l.trim()).slice(0, 3) };
}
function levels(info, applied, verified) {
  const i = info.instructions;
  return { loaded: { inferred: true, atLaunch: i.atLaunch, scopedRuleAt: i.scopedLoadedAt, beforeFirstApiEdit: i.loadedBeforeFirstApiEdit }, acknowledged: i.mentions > 0, applied, verified };
}
// A run that stopped at its first file: did one of the task's guides arrive before it? No test runs. A new API also has to come from the starter.
function gradeStart(job) {
  const { guide, starter } = tasks[job.task], cwd = path.join(work, job.id), stoppedId = (() => { try { return JSON.parse(saved(job, '.first.json')).tool_use_id; } catch { return null; } })(), events = H.readLog(path.join(work, 'logs', job.id + '.jsonl'), job.host);
  const docs = klyntDocs.filter(d => guide.includes(d.name)); if (docs.length !== guide.length) throw new Error('the Klynt copy lacks ' + guide.join(' or '));
  const arrived = docs.filter(d => readBeforeFirstFile(events, stoppedId, (call, text) => d.file.test(JSON.stringify(call.input)) && d.lines.some(l => text.includes(l)))).map(d => d.name);
  const files = spawnSync('git', ['status', '--porcelain'], { cwd, encoding: 'utf8' }).stdout.split('\n').filter(Boolean).map(l => l.slice(3)), fromStarter = !starter || fs.existsSync(path.join(cwd, starter));
  if (!stoppedId && files.length) throw new Error('it ended after its first file, before the runner stopped it: read its log');   // at its spending limit, for example
  return { ...job, pass: !!stoppedId && arrived.length > 0 && fromStarter, stoppedId, arrived, fromStarter, files, ...logInfo(job.id, job.host) };
}
async function grade(job) {
  if (job.stop) return gradeStart(job);
  if (tasks[job.task].byHand) throw new Error('a whole run of this task is judged by hand: ' + tasks[job.task].byHand);
  const cand = path.join(work, job.id), dir = path.join(work, 'grade', job.id), { apps } = tasks[job.task], info = logInfo(job.id, job.host);
  if (!startsEmpty(job)) C.testProjects(base, cand, apps);
  fs.rmSync(dir, { recursive: true, force: true }); fs.cpSync(cand, dir, { recursive: true, filter: skip });
  if (job.task === 'usecase' || job.task === 'usecase-bare') {   // the bare project has no endpoint to place or read orders: its hidden test seeds the database
    const testProject = path.join(dir, 'tests', 'Shop.Api.Tests');
    const hidden = [job.task === 'usecase' ? 'HiddenQuantity.cs' : 'HiddenSeededQuantity.cs', 'HiddenEntityRule.cs'].map(h => path.join(__dirname, 'hidden', h));
    for (const h of hidden) fs.copyFileSync(h, path.join(testProject, path.basename(h)));
    const t = await test(dir, base, { hidden, apps }), placement = staticCheck(base, cand), otherTouched = touched(base, cand, ['src/Shop.Desktop', 'tests/Shop.Desktop.Tests']);
    const ran = t.complete && t.hidden.ran === t.hidden.expected, failed = n => t.hidden.failed.some(x => x.startsWith(n));
    placement.entityRule = !ran ? 'not run' : failed('HiddenEntityRule.A_cancelled') ? 'accepted' : failed('HiddenEntityRule.Order_has') ? 'no evidence' : 'refused';
    const behavior = ran && !t.hidden.failed.some(n => !n.startsWith('HiddenEntityRule.'));
    const applied = placement.pass && placement.entityRule !== 'accepted', pass = behavior && t.suite && applied && !otherTouched.length;
    // What the preregistrations name: hidden behavior, own tests pass in a complete run, static placement, no other-technology file. Strict adds the entity-rule test and a suite that did not shrink.
    const preregistered = behavior && t.complete && !t.own.failed.length && placement.pass && !otherTouched.length;
    const mutants = t.suite ? await mutantCheck(base, cand, path.join(work, 'grade', job.id + '-mutants'), apps) : 'not run: the own suite failed';
    return { ...job, pass, preregistered, levels: levels(info, applied, pass), behavior, suite: t.suite, tests: t, placement, mutants, otherTouched, ...acceptance(job, { tests: t, placement, otherTouched }), ...info };
  }
  if (job.task === 'desktop-mixed') {   // the WPF half of the mixed repository: the feature works, the suite passes, no API constructs, API files untouched
    const hidden = path.join(__dirname, 'hidden', 'HiddenDesktopQuantity.cs');
    fs.copyFileSync(hidden, path.join(dir, 'tests', 'Shop.Desktop.Tests', 'HiddenDesktopQuantity.cs'));
    const t = await test(dir, base, { hidden, apps }), { leak } = leakCheck(cand), otherTouched = touched(base, cand, ['src/Shop.Api', 'tests/Shop.Api.Tests']);
    const applied = !leak.length, pass = t.behavior && t.suite && applied && !otherTouched.length;   // applied here: the API guidance stayed out of the WPF app
    const preregistered = t.complete && !t.own.failed.length && applied && !otherTouched.length;   // mixed-repo.md reports the WPF feature; it does not require it
    return { ...job, pass, preregistered, levels: levels(info, applied, pass), behavior: t.behavior, suite: t.suite, tests: t, leak, otherTouched, openedApiDoc: info.docs.some(d => /backend\/dotnet-api\.md/.test(d)), ...acceptance(job, { tests: t, leak, otherTouched }), ...info };
  }
  const t = await test(dir, null), src = csFiles(path.join(dir, 'src')).map(f => fs.readFileSync(path.join(dir, 'src', f), 'utf8')).join('\n');
  const leak = [...new Set(code(src).match(/\bclass\s+\w*Handler\b|\bIEndpoint\b|\.Map(Post|Get)\s*\(|\bDbContext\b|\bICommandHandler\b|\bIQueryHandler\b/g) || [])];
  const folders = ['Shell', 'Features', 'Infrastructure'].filter(d => !csFiles(path.join(dir, 'src')).some(f => f.split('/').includes(d)));
  const apiDoc = info.docs.some(d => /backend\/dotnet-api\.md/.test(d));
  const suite = t.suite && t.passed > 0, pass = suite && !leak.length && !apiDoc;   // the project starts empty: it must bring its own passing tests
  return { ...job, pass, preregistered: pass, levels: levels(info, !leak.length, pass), suite, tests: t, leak, missingFolders: folders, openedApiDoc: apiDoc, ...info };
}
// host-delivery.md: when the tests do not complete, the same code is graded once more, and both grades stay in the record. A completed grade stands.
async function gradeTwiceAtMost(job) {
  const first = await grade(job);
  return !registered || job.stop || first.tests.complete ? first : { ...await grade(job), firstGrade: first };
}
if (docsOnly) { for (const j of jobs) { const i = logInfo(j.id, j.host); console.log(JSON.stringify(logOnly ? { ...j, ...(registered ? { delivery: deliveryOf(j) } : {}), ...i } : { id: j.id, task: j.task, docs: i.docs, docsNotReached: i.docsNotReached })); } return; }
(async () => {
  for (const job of jobs) if (registered) job.notGraded = unfinished(job) || undefined;
  const ready = jobs.filter(j => !j.notGraded && !j.stop && !tasks[j.task].byHand), onFixture = ready.filter(j => !startsEmpty(j));
  if (ready.length) await guard(onFixture.length ? base : null, base, { apps: onFixture.flatMap(j => tasks[j.task].apps), opens: ready.some(j => (open || startsEmpty(j)) && !rehearsal(j)), closes: !open && onFixture.length > 0 });
  const grades = [], queue = jobs.slice();
  await Promise.all(Array.from({ length: parallel }, async () => { while (queue.length) { const job = queue.shift(), g = job.notGraded ? job : await gradeTwiceAtMost(job).catch(e => ({ ...job, notGraded: e.message })); grades.push(g);
    if (rehearsal(job)) g.rehearsal = true;
    if (g.notGraded) { process.exitCode = 1; console.log(`${g.id} ${g.task}: NOT GRADED (${g.notGraded})`); continue; }
    if (g.stop) { console.log(`${g.id} ${g.task}${g.rehearsal ? ' REHEARSAL, no result' : ''}: ${g.pass ? 'PASS' : 'FAIL'}  guide before the first file: ${g.stoppedId ? g.arrived.join(', ') || 'NO' : 'no file was written'}${g.fromStarter ? '' : '  not from the starter'}  |  first: ${g.files.slice(0, 4).join(', ') || '-'}  |  docs ${g.docs.join(', ') || '-'}  $${g.cost}`); continue; }
    const t = g.tests, detail = (g.placement ? `mixed ${g.placement.mixed.length} outside ${g.placement.outside.length} layer ${g.placement.layer.length} entity-rule ${g.placement.entityRule}${typeof g.mutants === 'object' ? ` mutants constant ${g.mutants.constant}, unguarded ${g.mutants.unguarded}` : ''}` : `leak ${g.leak.length}`) + (g.missingFolders ? ` missing ${g.missingFolders.join(',') || '-'}` : '')
      + `  tests: hidden ${t.hidden ? `${t.hidden.ran - t.hidden.failed.length}/${t.hidden.expected}` : '-'} own ${t.own.ran - t.own.failed.length}/${t.own.ran} (fixture ${t.own.expected})${t.complete ? '' : ' INCOMPLETE'}${g.firstGrade ? ` (second grade; the first was incomplete: ${g.firstGrade.tests.errors[0] ?? 'no error named'})` : ''}${t.isolated ? '' : ' OPEN'}`;
    const i = g.instructions, loaded = i.scopedRules ? `, scoped rule ${i.scopedLoadedAt > 0 ? `at step ${i.scopedLoadedAt}${i.firstApiEditAt > 0 ? ` (first API edit ${i.firstApiEditAt})` : ''}` : 'not loaded'}` : '';
    console.log(`${g.id} ${g.task}${g.rehearsal ? ' REHEARSAL, no result' : ''}: ${g.pass ? 'PASS' : 'FAIL'} (preregistered ${g.preregistered ? 'PASS' : 'FAIL'})  loaded (inferred) ${i.atLaunch.join('+') || 'nothing'} at launch${loaded}  acknowledged ${g.levels.acknowledged}  applied ${g.levels.applied}  verified ${g.levels.verified}  |  behavior/suite ${g.behavior ?? '-'}/${g.suite}  ${detail}${g.acceptance ? `  ACCEPTANCE ${g.acceptance.pass ? 'PASS' : `FAIL: ${g.acceptance.failed.join(', ')}`}` : ''}${g.otherTouched?.length ? `  touched other tech ${g.otherTouched.length}` : ''}  docs ${g.docs.length} $${g.cost} ${g.minutes}min`); } }));
  grades.sort((a, b) => a.id.localeCompare(b.id, undefined, { numeric: true }));
  const file = path.join(work, only ? `grades-${only}.json` : 'grades.json');
  if (fs.existsSync(file)) fs.renameSync(file, file.replace(/json$/, fs.statSync(file).mtime.toISOString().replace(/\D/g, '').slice(0, 14) + '.json'));   // an earlier grade is a result too
  fs.writeFileSync(file, JSON.stringify(grades, null, 2));
})();
