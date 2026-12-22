// Does run.js hold its budget over restarts, and refuse a wrong delivery setup before a model starts?
// The real runner, on throwaway folders, with a fake model that plays planned outcomes. No model, no Docker, no cost.
// Usage: node evals/run-check.js   Test-KlyntEvals.ps1 calls it.
const cp = require('child_process'), fs = require('fs'), path = require('path'), os = require('os'), http = require('http');
const scenario = process.env.RUN_CHECK && path.resolve(process.env.RUN_CHECK), at = f => path.join(scenario, f);
// What the session starts with: the project's AGENTS.md, or, in a truncated delivery, without the line that names the doc.
const context = cwd => { const text = fs.readFileSync(path.join(cwd, 'AGENTS.md'), 'utf8'); return JSON.stringify({ system: fs.existsSync(at('truncate')) ? text.split('\n').filter(l => !l.includes('dotnet-api.md')).join('\n') : text }); };

if (process.argv[2] === 'model') {   // the fake model process: a rehearsal that sends its first request, or a launch that costs money
  const args = process.argv.slice(3), settings = args[args.indexOf('--settings') + 1];
  if (process.env.ANTHROPIC_BASE_URL) {
    if (!fs.existsSync(at('no-hook'))) fs.appendFileSync(settings.replace('.settings.json', '.loaded.jsonl'), JSON.stringify({ file_path: path.join(process.cwd(), 'AGENTS.md'), load_reason: 'include' }) + '\n');
    http.request(process.env.ANTHROPIC_BASE_URL + '/v1/messages', { method: 'POST' }, r => r.resume()).end(JSON.stringify({ ...JSON.parse(context(process.cwd())), tools: [{}] }));
  } else {
    const steps = JSON.parse(fs.readFileSync(at('steps.json'), 'utf8')), n = fs.existsSync(at('launches')) ? fs.readFileSync(at('launches'), 'utf8').split('\n').length - 1 : 0, step = steps[n];
    fs.appendFileSync(at('launches'), 'x\n');
    if (step.crash) process.kill(process.ppid);   // the runner dies while its agent works
    else if (args[0] === 'exec') console.log(JSON.stringify(step.limit ? { type: 'turn.failed', error: { message: 'usage limit reached' } } : { type: 'turn.completed', usage: { input_tokens: 0, output_tokens: step.cost * 1e5 } }));   // $10 per million
    else console.log(JSON.stringify({ type: 'result', is_error: !!step.limit, ...(step.limit ? { api_error_status: 429, result: "You've hit your limit" } : { result: 'done' }), total_cost_usd: step.cost, usage: {} }));
  }
} else if (require.main !== module) {   // loaded into run.js before it starts
  const real = { ...cp }, codex = { login: () => 'Logged in using ChatGPT', debug: o => context(o.cwd), sandbox: () => 'REACH ["ready"]' };
  cp.spawnSync = (exe, args = [], o) => ['docker', 'tasklist', 'fake-claude'].includes(exe) ? { status: 0, stdout: '' } : exe === 'fake-codex' ? { status: 0, stderr: '', stdout: codex[args[0]]?.(o) ?? '' } : real.spawnSync(exe, args, o);
  cp.spawn = (exe, args, o) => /^fake-/.test(exe) ? real.spawn(process.execPath, [__filename, 'model', ...args], o) : real.spawn(exe, args, o);
} else {
  const root = fs.mkdtempSync(path.join(os.tmpdir(), 'klynt-run-')), doc = 'docs/architecture/backend/dotnet-api.md'; let failed = 0, count = 0;
  const check = (name, ok, output) => { console.log(`${ok ? 'PASS' : 'FAIL'}: ${name}`); if (!ok) { failed++; console.log(String(output).trim()); } };
  const target = { folder: 'src/Shop.Api/', doc, section: 'Where code goes' };
  function folder({ jobs = ['usecase'], host, steps = [{ cost: 0.5 }], accept = { delivery: target, owner: null }, change = () => { } }) {
    const work = path.join(root, 's' + ++count), put = (f, text) => { fs.mkdirSync(path.dirname(path.join(work, f)), { recursive: true }); fs.writeFileSync(path.join(work, f), text); };
    put('klynt/' + doc, '# .NET API\n\n## Where code goes\n'); put('base/src/Shop.Api/Program.cs', '');
    for (const f of ['klynt', 'base/.claude', 'base/.agents']) put(f + (f === 'klynt' ? '/skill' : '/skills') + '/engineering-judgment/SKILL.md', 'skill');
    put('base/AGENTS.md', fs.readFileSync(path.join(__dirname, 'candidates/delivery/agents-pointer.md'), 'utf8').replace(/\r\n/g, '\n').replace('C:\\Klynt Domain', () => path.join(work, 'klynt')));
    put('steps.json', JSON.stringify(steps)); put('mapping.json', JSON.stringify(jobs.map((task, i) => ({ id: 'x' + (i + 1), task, ...(host ? { host } : {}) }))));
    if (accept) put('accept.json', JSON.stringify(accept));
    change(work, put, (f, from, to) => put(f, fs.readFileSync(path.join(work, f), 'utf8').replace(from, () => to)));
    return work;
  }
  const start = (work, budget) => new Promise(done => {
    const env = { ...process.env, RUN_CHECK: work, BUDGET: String(budget), USERPROFILE: path.join(root, 'home'), CLAUDE_EXE: 'fake-claude', CODEX_EXE: 'fake-codex', CODEX_EVAL_HOME: path.join(work, 'codex-home') }; delete env.EVAL_STANDIN_URL; delete env.ANTHROPIC_BASE_URL;
    const c = cp.spawn(process.execPath, ['--require', __filename, path.join(__dirname, 'run.js'), work], { env }); let out = '';
    c.stdout.on('data', d => out += d); c.stderr.on('data', d => out += d); c.on('close', () => done(out));
  });
  const launches = work => fs.existsSync(path.join(work, 'launches')) ? fs.readFileSync(path.join(work, 'launches'), 'utf8').split('\n').length - 1 : 0;
  const total = out => +(/\$([\d.]+)[^$]*$/.exec(out.trim().split('\n').pop()) || [])[1];
  // Every start of one folder, then what was launched and what the last start reports.
  async function budget(name, { budget, starts = 3, launched, spent, ...rest }) {
    const work = folder(rest); let out = '';
    for (let i = 0; i < starts; i++) out += await start(work, budget) + '---\n';
    const last = total(out.trim().replace(/---$/, ''));
    check(`${name}: ${launched} launches, $${spent.toFixed(2)} of $${budget}`, launches(work) === launched && last === spent, `${launches(work)} launches, reported $${last}\n${out}`);
  }
  async function setup(name, starts, expected, options) {
    for (const host of [undefined, 'codex']) {
      const work = folder({ host, ...options }), out = await start(work, 2), ok = launches(work) === (starts ? 1 : 0) && expected.test(out);
      check(`${host ?? 'claude'}, ${name}: ${starts ? 'the model starts' : 'no model starts'}`, ok, `${launches(work)} launches\n${out}`);
    }
  }
  const three = ['usecase', 'usecase', 'usecase'], agents = 'base/AGENTS.md', control = { delivery: 'none', owner: null };
  const noBlock = (work, put) => put(agents, '# Shop\n');
  const checks = [
    () => budget('a usage limit after $0.65, then a restart', { budget: 2, jobs: three, steps: [{ cost: 0.65, limit: true }, { cost: 0.5 }, { cost: 0.5 }, { cost: 0.5 }], launched: 3, spent: 1.65 }),
    () => budget('the runner is killed, then two restarts', { budget: 2, jobs: three, steps: [{ crash: true }, { cost: 0.4 }, { cost: 0.4 }, { cost: 0.4 }], launched: 3, spent: 2 }),
    () => budget('one job killed, then limited, then finished', { budget: 3, starts: 4, jobs: ['desktop-mixed'], steps: [{ crash: true }, { cost: 0.3, limit: true }, { cost: 0.5 }], launched: 3, spent: 2.3 }),
    async () => {   // the $2 folder runs out; the $3 folder beside it, started in turn, keeps all of its own
      const steps = [{ cost: 0.9, limit: true }, { cost: 0.9 }, { cost: 0.9 }, { cost: 0.9 }], n = folder({ jobs: three, steps }), o = folder({ jobs: three, steps }); let two, all;
      for (let i = 0; i < 3; i++) { two = await start(n, 2); all = await start(o, 3); }
      check('two folders, $2 and $3, each limited once and started in turn: each holds its own budget', launches(n) === 2 && total(two) === 1.8 && launches(o) === 3 && total(all) === 2.7, `${launches(n)} and ${launches(o)} launches\n${two}\n${all}`);
    },
    () => budget('Codex reports no cost when it is limited: its bound counts', { budget: 2, host: 'codex', jobs: ['usecase'], steps: [{ cost: 0.1, limit: true }], launched: 1, spent: 2 }),
    () => budget('killed between its result and the end of its reservation: counted once', { budget: 3, starts: 2, jobs: ['usecase'], change: (work, put) => { put('logs/x1.done', '{"cost":0.5}'); put('logs/x1.started', '1.20'); }, launched: 0, spent: 0.5 }),
    async () => { const work = folder({ change: (w, put) => put('logs/x1.stopped-1', '') }), out = await start(work, 2); check('an attempt whose cost cannot be read stops the runner', launches(work) === 0 && /cannot be read/.test(out), out); },
    () => setup('a whole block with its target', true, /ALL DONE/, {}),
    () => setup('a truncated prompt', false, /missing from the context/, { change: (w, put) => put('truncate', '') }),
    () => setup('no block in the project', false, /no Klynt block/, { change: noBlock }),
    () => setup('no block and no criteria', false, /accept\.json/, { accept: null, change: noBlock }),
    () => setup('criteria that do not say what is delivered', false, /accept\.json/, { accept: { owner: null }, change: noBlock }),
    () => setup('a declared control', true, /ALL DONE/, { accept: control, change: noBlock }),
    () => setup('a control that has a block', false, /control/, { accept: control }),
    () => setup('another folder as the target', false, /no target/, { change: (w, put, edit) => edit(agents, 'src/Shop.Api/', 'src/Shop.Web/') }),
    () => setup('a folder the project does not have', false, /has no src/, { change: w => fs.rmSync(path.join(w, 'base/src'), { recursive: true }) }),
    () => setup('another Klynt folder', false, /another Klynt folder/, { change: (w, put, edit) => edit(agents, path.join(w, 'klynt'), 'C:\\Elsewhere') }),
    () => setup('another doc that exists', false, /names .*wpf\.md/, { change: (w, put, edit) => { put('klynt/docs/architecture/desktop/wpf.md', '## Where code goes\n'); edit(agents, doc, 'docs/architecture/desktop/wpf.md'); } }),
    () => setup('a missing doc', false, /does not exist/, { change: w => fs.rmSync(path.join(w, 'klynt', doc)) }),
    () => setup('a doc without the heading', false, /has no section/, { change: (w, put) => put('klynt/' + doc, '# .NET API\n\nWhere code goes\n') }),
    () => setup('a pointer without its section', false, /names .*no section/, { change: (w, put, edit) => edit(agents, ', Where code goes', '') }),
    async () => { const work = folder({ change: (w, put) => put('no-hook', '') }), out = await start(work, 2); check('claude, a rehearsal that never loads AGENTS.md: no model starts', launches(work) === 0 && /no record that .* loaded AGENTS\.md/.test(out), out); },
  ];
  (async () => {
    try { await Promise.all([0, 1, 2, 3].map(async () => { while (checks.length) await checks.shift()(); })); } finally { fs.rmSync(root, { recursive: true, force: true }); }
    console.log(failed ? `SUMMARY: ${failed} failed` : 'runner checks passed'); process.exit(failed ? 1 : 0);
  })();
}
