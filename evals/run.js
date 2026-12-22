// Runs the jobs of one experiment folder made by evals/prepare.js: one headless Claude Code session per job, Sonnet 5 at medium effort.
// Usage: BUDGET=<dollars> node evals/run.js <work folder> [parallel, default 1]
// lock.js keeps each agent in its own job folder; it may also read <work>/klynt. The runner stops starting jobs at the budget,
// at the usage limit or when Docker stops; run it again to finish. A run the service ended is deleted and rerun, not counted.
// Each job starts with an upper bound: its --max-budget-usd is the budget left after the jobs still to start are reserved at their
// typical cost (never more than the task's cap). A run that leaves no result line (killed by the host or the timer) is counted at that bound.
const fs = require('fs'), path = require('path'), { spawn, spawnSync } = require('child_process');
const work = path.resolve(process.argv[2] || ''), parallel = +(process.argv[3] || 1), { micro, usd, boundFor } = require('./budget'), budget = micro(+process.env.BUDGET);   // money is in micro-dollars from here on
if (!process.argv[2] || !fs.existsSync(path.join(work, 'mapping.json'))) { console.error('Usage: BUDGET=<dollars> node evals/run.js <work folder made by evals/prepare.js> [parallel]'); process.exit(1); }
if (!(budget > 0)) { console.error("Set BUDGET to the dollar cap in the experiment's preregistration."); process.exit(1); }
if (new RegExp('^' + process.env.USERPROFILE.replace(/\\/g, '\\\\'), 'i').test(work)) throw new Error('Choose a work folder outside ' + process.env.USERPROFILE);
const tasks = require('./tasks.json'), klynt = path.join(work, 'klynt'), base = path.join(work, 'base');
const claude = process.env.CLAUDE_EXE || path.join(process.env.USERPROFILE, '.local', 'bin', 'claude.exe');   // CLAUDE_EXE pins a version: a baseline holds only for the version it ran on
const mapFile = path.join(work, 'mapping.json'), jobs = JSON.parse(fs.readFileSync(mapFile, 'utf8')), logOf = (job, ext) => path.join(work, 'logs', job.id + ext);
fs.mkdirSync(path.join(work, 'logs'), { recursive: true });
// "limited" covers every run the service ended (usage limit, lost sign-in): such a run is not a result.
const parseResult = line => { try { const r = JSON.parse(line); return { cost: r.total_cost_usd || 0, limited: r.is_error === true && (r.api_error_status === 429 || r.terminal_reason === 'api_error' || /hit your .*limit|not logged in/i.test(String(r.result))) }; } catch { return null; } };
let spent = 0, reserved = 0, stopped = '';
// The API tasks' tests need PostgreSQL in Docker: an agent without it cannot check its work, so its run would not be a fair result.
const dockerUp = () => spawnSync('docker', ['info'], { stdio: 'ignore', timeout: 60000 }).status === 0;
for (const job of jobs) {
  if (fs.existsSync(logOf(job, '.done'))) {
    job.done = true;
    const counted = (() => { try { return JSON.parse(fs.readFileSync(logOf(job, '.done'), 'utf8')).cost; } catch { return undefined; } })();
    if (counted !== undefined) spent += micro(counted);
    else for (const l of fs.readFileSync(logOf(job, '.jsonl'), 'utf8').split('\n')) if (l.includes('"type":"result"')) spent += micro(parseResult(l)?.cost || 0);
  } else if (fs.existsSync(logOf(job, '.started'))) {   // the runner itself was stopped mid-run: the attempt's cost is unknown
    const bound = micro(+fs.readFileSync(logOf(job, '.started'), 'utf8'));
    spent += bound;
    fs.renameSync(logOf(job, '.started'), logOf(job, `.stopped-${Date.now()}`));
    console.log(`${job.id} ${job.task}: an earlier attempt stopped without a result; its cost is unknown, counted at its bound $${usd(bound)}`);
  }
}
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

const run = job => new Promise(done => {
  if (job.done) return done();
  if (!stopped && !dockerUp()) stopped = 'Docker is not running';
  if (stopped) { console.log(`${job.id} ${job.task} not started (${stopped})`); return done(); }
  const later = jobs.filter(j => j !== job && !j.done && !j.started && !j.skipped).reduce((sum, j) => sum + micro(tasks[j.task].typical), 0);
  const bound = boundFor({ budget, spent, reserved, later, cap: micro(tasks[job.task].cap), typical: micro(tasks[job.task].typical) });
  if (!bound) { job.skipped = true; console.log(`${job.id} ${job.task} SKIPPED, $${usd(spent)} of $${usd(budget)} spent, $${usd(reserved)} reserved for running jobs`); return done(); }
  job.started = true; reserved += bound;
  fs.writeFileSync(logOf(job, '.started'), usd(bound));
  const cwd = path.join(work, job.id);
  fs.rmSync(cwd, { recursive: true, force: true });   // leftovers of an interrupted attempt
  prepare(job, cwd);
  const settings = logOf(job, '.settings.json');
  fs.writeFileSync(settings, JSON.stringify({ hooks: { PreToolUse: [{ matcher: '*', hooks: [{ type: 'command', command: `node "${path.join(__dirname, 'lock.js')}" "${cwd}" "${klynt}"`.replace(/\\/g, '/') }] }] } }));
  const started = Date.now(), log = logOf(job, '.jsonl');
  const child = spawn(claude, ['-p', tasks[job.task].prompt, '--model', 'claude-sonnet-5', '--effort', 'medium', '--setting-sources', 'project', '--strict-mcp-config', '--permission-mode', 'acceptEdits', '--settings', settings,
    '--tools', 'Bash,Read,Edit,Write,Glob,Grep,Skill,TaskOutput,TaskStop',
    '--allowedTools', 'Skill,Bash(dotnet *),Bash(git *),Bash(find *),Bash(cd *),Bash(ls *),Bash(cat *),Bash(head *),Bash(tail *),Bash(sed -n *),Bash(wc *),Bash(echo *),Bash(pwd),Bash(mkdir *),Bash(ConnectionStrings__Default=* dotnet *),Bash(export ConnectionStrings__Default=*),Bash(grep *),Bash(docker ps*),Bash(docker info*),Bash(npm *),Bash(npx *),Bash(node *),Bash(powershell *),Bash(pwsh *),Read(' + klynt.replace(/\\/g, '/').replace(/^([A-Za-z]):/, (_, d) => '//' + d.toLowerCase()) + '/**)',
    '--output-format', 'stream-json', '--verbose', '--no-session-persistence', '--max-budget-usd', usd(bound)],
    { cwd, stdio: ['ignore', 'pipe', 'pipe'], env: { ...process.env, DISABLE_AUTOUPDATER: '1', VSTEST_CONNECTION_TIMEOUT: '900', ConnectionStrings__Default: 'Host=localhost;Port=1;Database=none;Username=none;Password=none', KLYNT_ROOT: klynt, BASH_DEFAULT_TIMEOUT_MS: '900000', BASH_MAX_TIMEOUT_MS: '1200000' } });
  const timer = setTimeout(() => spawnSync('taskkill', ['/T', '/F', '/PID', String(child.pid)]), 75 * 60 * 1000);   // the whole tree: a hung test host otherwise keeps the run open for hours
  const out = fs.createWriteStream(log); let pending = '', resultLine = '';
  child.stdout.pipe(out);
  child.stdout.on('data', d => { const parts = (pending + d).split('\n'); pending = parts.pop(); for (const l of parts) if (l.includes('"type":"result"')) resultLine = l; });
  child.stderr.pipe(fs.createWriteStream(logOf(job, '.err')));
  child.on('close', code => {
    clearTimeout(timer);
    if (pending.includes('"type":"result"')) resultLine = pending;
    const result = parseResult(resultLine) || { cost: bound / 1e6, limited: false, unknown: true }, minutes = ((Date.now() - started) / 60000).toFixed(1);
    spent += micro(result.cost); reserved -= bound;
    fs.rmSync(logOf(job, '.started'), { force: true });
    out.end(() => {
      if (result.limited) {
        stopped = 'usage limit';
        try { fs.rmSync(cwd, { recursive: true, force: true }); } catch { }   // a build process may still hold files; the next start clears it
        for (const ext of ['.jsonl', '.err', '.settings.json']) fs.rmSync(logOf(job, ext), { force: true });
        console.log(`${job.id} ${job.task} hit the usage limit after ${minutes} min, $${result.cost.toFixed(2)}; it reruns on the next start`);
      } else {
        fs.writeFileSync(logOf(job, '.done'), JSON.stringify({ cost: result.cost, unknown: !!result.unknown, bound: bound / 1e6 }));
        console.log(`${job.id} ${job.task} exit ${code}, ${minutes} min, $${result.cost.toFixed(2)}${result.unknown ? ' (no result line: cost unknown, counted at its bound)' : ''} (total $${usd(spent)})`);
      }
      done();
    });
  });
});

(async () => {
  const queue = jobs.slice();
  await Promise.all(Array.from({ length: parallel }, async () => { while (queue.length) await run(queue.shift()); }));
  const left = jobs.filter(j => !j.done && !fs.existsSync(logOf(j, '.done'))).length;
  console.log(!left ? `ALL DONE, $${usd(spent)}` : stopped ? `STOPPED (${stopped}) with ${left} jobs left, $${usd(spent)}. Run the same command again${stopped === 'usage limit' ? ' after the limit resets' : ' once Docker runs'}.`
    : `${left} jobs skipped at the budget, $${usd(spent)} spent. Raise BUDGET only if the preregistration allows it.`);
})();
