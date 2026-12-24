// Runs the jobs of one experiment folder made by evals/prepare.js: one headless session per job, Claude Code (Sonnet 5) or Codex (hosts.js), at medium effort.
// Usage: BUDGET=<dollars> node evals/run.js <work folder> [parallel, default 1]
// lock.js keeps each Claude Code agent in its own job folder; it may also read <work>/klynt. Codex runs in its own OS sandbox. The runner stops starting jobs at the budget,
// when a session is interrupted or when Docker stops; run it again to finish. A session is a result when it ended by itself or at its own limit. One that the service ended
// (usage limit, lost sign-in, server error) or that vanished is no result: its cost counts, its log moves to .stopped-<time>.jsonl, and the job runs again.
// A model starts only when accept.json says what Klynt's block must deliver, or that this folder is a control, and a free rehearsal shows exactly that.
// Each job starts with an upper bound: its --max-budget-usd is the budget left after the jobs still to start are reserved at their
// typical cost (never more than the task's cap). A cost that nobody reported is unknown and counted at that bound, never at zero.
// The bounds divide the budget; they are no billing limit. Claude Code checks its own estimate after a response, so a run can end above its bound.
// Codex has no spending limit at all and reports its use only at the end, so its runs go one at a time, each stopped after 30 minutes.
const fs = require('fs'), path = require('path'), { spawn, spawnSync } = require('child_process');
const work = path.resolve(process.argv[2] || ''), parallel = +(process.argv[3] || 1), { micro, usd, known, boundFor } = require('./budget'), budget = micro(+process.env.BUDGET);   // money is in micro-dollars from here on
if (!process.argv[2] || !fs.existsSync(path.join(work, 'mapping.json'))) { console.error('Usage: BUDGET=<dollars> node evals/run.js <work folder made by evals/prepare.js> [parallel]'); process.exit(1); }
if (!(budget > 0)) { console.error("Set BUDGET to the dollar cap in the experiment's preregistration."); process.exit(1); }
if (new RegExp('^' + process.env.USERPROFILE.replace(/\\/g, '\\\\'), 'i').test(work)) throw new Error('Choose a work folder outside ' + process.env.USERPROFILE);
const H = require('./hosts'), A = require('./accept'), tasks = require('./tasks.json'), klynt = path.join(work, 'klynt'), base = path.join(work, 'base');
const claude = process.env.CLAUDE_EXE || path.join(process.env.USERPROFILE, '.local', 'bin', 'claude.exe');   // CLAUDE_EXE pins a version: a baseline holds only for the version it ran on
const mapFile = path.join(work, 'mapping.json'), jobs = JSON.parse(fs.readFileSync(mapFile, 'utf8')), logOf = (job, ext) => path.join(work, 'logs', job.id + ext);
fs.mkdirSync(path.join(work, 'logs'), { recursive: true });
const standIn = process.env.EVAL_STANDIN_URL;   // a local stand-in for the model API: a dry run of this whole path, without a model
const refuse = why => { console.error(why); process.exit(1); };
const typical = job => micro(Math.min(tasks[job.task].typical, job.stop ? 0.45 : Infinity));   // a run that stops at its first file: $0.13 to $0.58 in 15 runs
let spent = 0, reserved = 0, stopped = '';
// Spending survives a restart: every attempt leaves one record. While it runs, .started holds its bound. Then .done (a result) or .stopped-<time> (none) holds its cost.
const save = (file, text) => { fs.writeFileSync(file + '.tmp', text); fs.renameSync(file + '.tmp', file); };   // never half a record
const stop = (job, cost) => {
  if (cost !== undefined) save(logOf(job, '.started'), (cost / 1e6).toFixed(6));
  const record = logOf(job, `.stopped-${Date.now()}`); fs.renameSync(logOf(job, '.started'), record);
  for (const ext of ['.jsonl', '.err']) if (fs.existsSync(logOf(job, ext))) fs.renameSync(logOf(job, ext), record + ext);   // what it left stays, but not as the job's log
};
const criteria = fs.existsSync(path.join(work, 'accept.json')) ? JSON.parse(fs.readFileSync(path.join(work, 'accept.json'), 'utf8')) : {};
const text = file => fs.existsSync(file) ? fs.readFileSync(file, 'utf8') : '';
// The API tasks' tests need PostgreSQL in Docker: an agent without it cannot check its work, so its run would not be a fair result.
const dockerUp = () => spawnSync('docker', ['info'], { stdio: 'ignore', timeout: 60000 }).status === 0;
for (const job of jobs) {
  if (fs.existsSync(logOf(job, '.done'))) {
    job.done = true; fs.rmSync(logOf(job, '.started'), { force: true });   // the runner was stopped between the two
    const record = (() => { try { return JSON.parse(text(logOf(job, '.done'))) ?? {}; } catch { return {}; } })();
    if (!!record.standIn !== !!standIn) refuse(`logs/${job.id}.done is of a ${record.standIn ? 'rehearsal' : 'paid run'}: rehearsals and paid runs need folders of their own`);
    const ends = text(logOf(job, '.jsonl')).split('\n').flatMap(l => H.ending(l, job.host) ?? []);   // the oldest records hold no cost: it is in the transcript
    const cost = known(record.cost) ? record.cost : ends.length ? ends.reduce((sum, e) => sum + e.cost, 0) : undefined;
    if (!known(cost)) refuse(`logs/${job.id}.done: the cost of this run cannot be read. Write {"cost": <its upper bound in dollars>} there.`);
    spent += micro(cost);
  } else if (fs.existsSync(logOf(job, '.started'))) {   // the runner itself was stopped mid-run: the attempt's cost is unknown
    console.log(`${job.id} ${job.task}: an earlier attempt stopped without a result; its cost is unknown, counted at its bound $${text(logOf(job, '.started'))}`);
    stop(job);
  }
}
const interrupted = fs.readdirSync(path.join(work, 'logs')).filter(f => /\.stopped-\d+$/.test(f)).map(f => {
  const cost = text(path.join(work, 'logs', f)).trim();
  if (!cost || !(+cost >= 0)) refuse(`logs/${f}: the cost of this attempt cannot be read. Write its upper bound in dollars there.`);
  return micro(+cost);
}), completed = spent;
spent += interrupted.reduce((sum, cost) => sum + cost, 0);
if (interrupted.length) console.log(`${interrupted.length} interrupted attempts without a result cost $${usd(spent - completed)}, counted in the total`);
const skill = fs.readFileSync(path.join(klynt, 'skill/engineering-judgment/SKILL.md'), 'utf8').replace('C:\\Klynt Domain', klynt);

function prepare(job, cwd) {
  if (tasks[job.task].fixture === 'empty') {
    fs.mkdirSync(cwd, { recursive: true });
    for (const d of ['.claude/skills', '.agents/skills']) fs.cpSync(path.join(base, d), path.join(cwd, d), { recursive: true });
  } else {
    fs.cpSync(base, cwd, { recursive: true });
    fs.rmSync(path.join(cwd, '.claude/settings.json'), { force: true });   // the owner gate: nobody can approve its prompts here
  }
  for (const d of ['.claude', '.agents']) fs.writeFileSync(path.join(cwd, d, 'skills/engineering-judgment/SKILL.md'), skill);   // the variant, pointing at the copy
  for (const a of [['init', '-q'], ['config', 'user.name', 'agent'], ['config', 'user.email', 'agent@example.invalid'], ['add', '-A'], ['commit', '-q', '--allow-empty', '-m', 'Start']])
    if (spawnSync('git', a, { cwd }).status) throw new Error('git ' + a);
}

// An interrupted agent leaves its project's API and database running, and they hold the folder: its own script stops them.
const clear = cwd => {
  if (fs.existsSync(path.join(cwd, '.dev'))) spawnSync('powershell', ['-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', path.join(cwd, 'dev.ps1'), 'stop'], { stdio: 'ignore', timeout: 60000 });
  fs.rmSync(cwd, { recursive: true, force: true });
};

const run = job => new Promise(async done => {
  if (job.done) return done();
  const codex = job.host === 'codex';
  if (codex && parallel > 1) throw new Error('Run Codex jobs one at a time: they have no spending limit');
  if (!stopped && !codex && !standIn && !dockerUp()) stopped = 'Docker is not running';
  const databases = codex || standIn || stopped ? [] : H.otherDatabases();   // Codex's sandbox has no network
  if (databases.length) stopped = 'databases of other projects are reachable: ' + databases.join(', ');
  if (!stopped && codex) { H.prepareCodex({ klynt, standIn }); if (!standIn && !H.codexSignedIn(klynt)) stopped = `Codex is not signed in with ChatGPT in ${H.codexHome()}`; }
  if (stopped) { console.log(`${job.id} ${job.task} not started (${stopped})`); return done(); }
  const later = jobs.filter(j => j !== job && !j.done && !j.started && !j.skipped).reduce((sum, j) => sum + typical(j), 0);
  const bound = boundFor({ budget, spent, reserved, later, cap: micro(tasks[job.task].cap), typical: typical(job) });
  if (!bound) { job.skipped = true; console.log(`${job.id} ${job.task} SKIPPED, $${usd(spent)} of $${usd(budget)} spent, $${usd(reserved)} reserved for running jobs`); return done(); }
  job.started = true; reserved += bound;
  const cwd = path.join(work, job.id);
  clear(cwd);   // leftovers of an interrupted attempt
  prepare(job, cwd);
  const version = spawnSync(codex ? H.codexExe() : claude, ['--version'], { encoding: 'utf8', env: codex ? H.codexEnv(klynt, cwd) : H.cleanEnv(process.env) }).stdout?.trim();
  const settings = logOf(job, '.settings.json');
  // InstructionsLoaded records which instruction files Claude Code really loaded, and why.
  const loaded = logOf(job, '.loaded.jsonl').replace(/\\/g, '/'); fs.rmSync(loaded, { force: true });
  fs.writeFileSync(settings, JSON.stringify({ hooks: { InstructionsLoaded: [{ hooks: [{ type: 'command', command: `(cat; echo) >> "${loaded}"` }] }], PreToolUse: [{ matcher: '*', hooks: [{ type: 'command', command: `node "${path.join(__dirname, 'lock.js')}" "${cwd}" "${klynt}"`.replace(/\\/g, '/') }] }] } }));
  if (job.stop) {   // before each call: once the project has a changed file, end the session and keep which call was stopped (order.js). A normal end, with its cost.
    const first = logOf(job, '.first.json').replace(/\\/g, '/'), hooks = JSON.parse(fs.readFileSync(settings, 'utf8')); fs.rmSync(first, { force: true });
    hooks.hooks.PreToolUse[0].hooks.push({ type: 'command', command: `cd "${cwd.replace(/\\/g, '/')}" && [ -z "$(git status --porcelain 2>&1)" ] || { [ -e "${first}" ] || cat > "${first}"; echo '{"continue":false,"stopReason":"first file written"}'; }` });
    fs.writeFileSync(settings, JSON.stringify(hooks));
  }
  const log = logOf(job, '.jsonl');
  if (codex) H.prepareCodex({ klynt, standIn, cwd });
  const args = codex ? H.codexArgs(H.codexTask(tasks[job.task].prompt)) : ['-p', tasks[job.task].prompt, '--model', 'claude-sonnet-5', '--effort', 'medium', '--setting-sources', 'project', '--strict-mcp-config', '--permission-mode', 'acceptEdits', '--settings', settings,
    '--tools', 'Bash,Read,Edit,Write,Glob,Grep,Skill,TaskOutput,TaskStop',
    '--allowedTools', 'Skill,Bash(dotnet *),Bash(git *),Bash(find *),Bash(cd *),Bash(ls *),Bash(cat *),Bash(head *),Bash(tail *),Bash(sed -n *),Bash(wc *),Bash(echo *),Bash(pwd),Bash(mkdir *),Bash(ConnectionStrings__Default=* dotnet *),Bash(export ConnectionStrings__Default=*),Bash(grep *),Bash(docker ps*),Bash(docker info*),Bash(npm *),Bash(npx *),Bash(node *),Bash(powershell *),Bash(pwsh *),Read(' + klynt.replace(/\\/g, '/').replace(/^([A-Za-z]):/, (_, d) => '//' + d.toLowerCase()) + '/**)',
    '--output-format', 'stream-json', '--verbose', '--no-session-persistence', '--max-budget-usd', usd(bound)];
  const env = codex ? H.codexEnv(klynt, cwd) : { ...H.cleanEnv(process.env), ...(standIn ? { ANTHROPIC_BASE_URL: standIn, ANTHROPIC_API_KEY: 'stand-in', CLAUDE_CONFIG_DIR: path.join(work, 'claude-config') } : {}), DISABLE_AUTOUPDATER: '1', VSTEST_CONNECTION_TIMEOUT: '900', ConnectionStrings__Default: 'Host=localhost;Port=1;Database=none;Username=none;Password=none', KLYNT_ROOT: klynt, BASH_DEFAULT_TIMEOUT_MS: '900000', BASH_MAX_TIMEOUT_MS: '1200000' };
  // Before anything is spent: what the session starts with, whether that is what accept.json registers, and for Codex whether the sandbox holds.
  const prompt = codex ? H.codexPrompt(cwd, klynt) : await H.claudePrompt(claude, args, cwd, env, path.join(work, 'claude-config'));
  const problems = !prompt ? [`${codex ? 'Codex' : 'Claude Code'} does not start in the project`] : [...(codex ? H.codexReach(cwd, klynt) : []).map(r => 'the Codex sandbox reaches ' + r),
    ...A.deliveryProblems({ host: job.host, agentsMd: text(path.join(base, 'AGENTS.md')), recorded: prompt, hook: text(loaded), delivery: criteria.delivery, project: cwd, klynt })];
  fs.writeFileSync(logOf(job, '.prompt.json'), prompt || ''); fs.rmSync(loaded, { force: true });   // the hook records of this rehearsal are not the run's
  if (problems.length || stopped) { stopped ||= problems.join('; '); reserved -= bound; job.started = false; console.log(`${job.id} ${job.task} not started (${stopped})`); return done(); }
  save(logOf(job, '.started'), usd(bound));
  const started = Date.now(), child = spawn(codex ? H.codexExe() : claude, args, { cwd, stdio: ['ignore', 'pipe', 'pipe'], env });
  let timedOut = false; const timer = setTimeout(() => { timedOut = true; spawnSync('taskkill', ['/T', '/F', '/PID', String(child.pid)]); }, (codex ? 30 : 75) * 60 * 1000);   // the whole tree: a hung test host otherwise keeps the run open for hours
  const out = fs.createWriteStream(log); let pending = '', end = null;
  child.stdout.pipe(out);
  child.stdout.on('data', d => { const parts = (pending + d).split('\n'); pending = parts.pop(); for (const l of parts) end = H.ending(l, job.host) ?? end; });
  child.stderr.pipe(fs.createWriteStream(logOf(job, '.err')));
  child.on('close', code => {
    clearTimeout(timer);
    end = H.ending(pending, job.host) ?? end;
    const unknown = end?.cost === undefined, cost = unknown ? bound : micro(end.cost), minutes = ((Date.now() - started) / 60000).toFixed(1);
    const price = `$${usd(cost)}${unknown ? ' (cost unknown, counted at its bound)' : codex ? ' (estimated from its tokens)' : ''}`;
    spent += cost; reserved -= bound;
    out.end(() => {
      if (end ? end.interrupted : !timedOut) {
        stopped = end ? `the service ended the session: ${end.message.slice(0, 200) || 'no message'}` : 'the session ended without a result'; stop(job, cost);
        try { clear(cwd); } catch { }   // a build process may still hold files; the next start clears it
        console.log(`${job.id} ${job.task} interrupted after ${minutes} min, ${price}: ${stopped}. It runs again on the next start`);
      } else {
        save(logOf(job, '.done'), JSON.stringify({ cost: cost / 1e6, unknown, bound: bound / 1e6, minutes: +((Date.now() - started) / 60000).toFixed(1), version, ...(end ? {} : { timedOut }), ...(standIn ? { standIn: true } : {}) })); fs.rmSync(logOf(job, '.started'), { force: true });
        console.log(`${job.id} ${job.task} ${end ? `exit ${code}` : 'stopped at its time limit'}, ${minutes} min, ${price} (total $${usd(spent)})`);
      }
      done();
    });
  });
});

(async () => {
  const queue = jobs.slice();
  await Promise.all(Array.from({ length: parallel }, async () => { while (queue.length) await run(queue.shift()); }));
  const left = jobs.filter(j => !j.done && !fs.existsSync(logOf(j, '.done'))).length;
  console.log(!left ? `ALL DONE, $${usd(spent)}` : stopped ? `STOPPED (${stopped}) with ${left} jobs left, $${usd(spent)}. Run the same command again once that is fixed.`
    : `${left} jobs skipped at the budget, $${usd(spent)} spent. Raise BUDGET only if the preregistration allows it.`);
})();
