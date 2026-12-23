// What differs between Claude Code and Codex: the environment an agent gets, how Codex starts, its log format and its price.
// `node evals/hosts.js` runs its checks; Test-KlyntEvals.ps1 calls it.
const fs = require('fs'), os = require('os'), path = require('path'), { spawn, spawnSync } = require('child_process'), standIn = require('./standin'), { known } = require('./budget');

// Agents run other people's code: they get no credential from the person's own environment. Both hosts sign in from their own files.
const sensitive = /KEY|TOKEN|SECRET|PASSW|CREDENTIAL|CONNECTIONSTRING|DATABASE_URL|^PG[A-Z]|^POSTGRES/i;
const cleanEnv = env => Object.fromEntries(Object.entries(env).filter(([name]) => !sensitive.test(name)));

// Databases of other projects that code on this computer could reach. Claude Code has no OS sandbox on Windows, and the grader runs the agents' code:
// neither starts while one is listening, in Docker or as a Windows process. The tests' own containers carry Testcontainers' label. Names only: nothing here connects to a database.
const databaseList = (containers, processes) => [
  ...containers.split('\n').map(l => l.trim().split('|')).filter(([, image = '', ports = '', own = '']) => /postg|mysql|maria|mssql|sql-?server|mongo|redis/i.test(image) && ports.includes('->') && own !== 'true').map(([name]) => name + ' (Docker)'),
  ...new Set((processes.match(/^"(postgres|sqlservr|mysqld|mongod|redis-server)\.exe"/gim) || []).map(m => m.replace(/"/g, '')))];
function otherDatabases() {
  const lists = [['docker', ['ps', '--format', '{{.Names}}|{{.Image}}|{{.Ports}}|{{.Label "org.testcontainers"}}']], ['tasklist', ['/fo', 'csv', '/nh']]].map(([exe, args]) => spawnSync(exe, args, { encoding: 'utf8', timeout: 60000 }));
  return lists.some(l => l.status !== 0) ? ['unknown, because Docker or the process list did not answer'] : databaseList(lists[0].stdout, lists[1].stdout);
}

const codexModel = 'gpt-6.2-sol', codexEffort = 'medium';
// The .NET SDK writes to its home on first use, and git reads the person's .gitconfig: a run gets its own home, in its ignored obj folder.
const packages = path.join(os.homedir(), '.nuget', 'packages'), runHome = cwd => path.join(path.resolve(cwd), 'obj', 'home');
const codexPrice = { input: 2, cached: 0.1, cacheWrite: 2.5, output: 10 };   // dollars per million tokens, list price on 2026-12-22 (developers.openai.com/api/docs/pricing)
const codexExe = () => process.env.CODEX_EXE || path.join(process.env.LOCALAPPDATA, 'Programs', 'OpenAI', 'Codex', 'bin', 'codex.exe');
const codexHome = () => path.resolve(process.env.CODEX_EVAL_HOME || 'C:/KlyntRuns/codex-home');   // never the person's own: that one holds their tools, hooks and settings

// An allowlist: the agent reads the tools, the package cache and this run's Klynt copy, writes its run folder, and reaches no network, Docker included.
// Everything else on the PC is out of reach: other projects, the user profile, the real Klynt with the hidden tests, and this sign-in.
// repository: needed only for a start in a subfolder, where Codex stops with an error when it cannot read the AGENTS.md above.
// NuGet always reads the user's NuGet.Config, so a build needs it, and it can hold feed passwords: then nothing starts.
const holdsCredential = nugetConfig => /credential|apikey|password|token|clientcert/i.test(nugetConfig);
function nugetSettings() {
  const dir = path.join(os.homedir(), 'AppData', 'Roaming', 'NuGet'), file = path.join(dir, 'NuGet.Config');
  if (!fs.existsSync(file)) return [];
  if (holdsCredential(fs.readFileSync(file, 'utf8'))) throw new Error('NuGet.Config holds a feed credential, and a build in the Codex sandbox would need to read it');
  return [dir];
}
function codexConfig({ klynt, standIn, repository }) {
  const quote = p => `'${path.resolve(p)}'`, skills = path.join(os.homedir(), '.agents', 'skills');
  const off = ['apps', 'plugins', 'remote_plugin', 'browser_use', 'browser_use_external', 'computer_use', 'in_app_browser', 'image_generation', 'goals', 'hooks', 'tool_suggest', 'skill_mcp_dependency_install', 'shell_snapshot'];
  return `# Written by evals/hosts.js before every run.
model = "${codexModel}"
model_reasoning_effort = "${codexEffort}"
approval_policy = "never"
default_permissions = "eval"
web_search = "disabled"
check_for_update_on_startup = false
forced_login_method = "chatgpt"
cli_auth_credentials_store = "file"
${standIn ? `model_provider = "standin"

[model_providers.standin]
name = "standin"
base_url = "${standIn}/v1"
requires_openai_auth = false
` : ''}
[windows]
sandbox = "mxc"

[history]
persistence = "none"

[analytics]
enabled = false

[shell_environment_policy]
ignore_default_excludes = false

[features]
${off.map(f => f + ' = false').join('\n')}

[agents]
enabled = false

[permissions.eval.filesystem]
":minimal" = "read"
${['C:/Program Files/dotnet', 'C:/Program Files/Git', 'C:/Program Files/nodejs', packages, ...nugetSettings(), klynt, ...(repository ? [repository] : [])].map(p => quote(p) + ' = "read"').join('\n')}

[permissions.eval.filesystem.":workspace_roots"]
"." = "write"

[permissions.eval.network]
enabled = false

[skills.bundled]
enabled = false
${(fs.existsSync(skills) ? fs.readdirSync(skills) : []).map(n => `\n[[skills.config]]\npath = ${quote(path.join(skills, n, 'SKILL.md'))}\nenabled = false`).join('\n')}
`;
}
const codexEnv = (klynt, cwd) => ({ ...cleanEnv(process.env), CODEX_HOME: codexHome(), KLYNT_ROOT: klynt, NuGetAudit: 'false', EnableSourceControlManagerQueries: 'false', MSBUILDDISABLENODEREUSE: '1', DOTNET_CLI_USE_MSBUILD_SERVER: '0', HOME: runHome(cwd), DOTNET_CLI_HOME: runHome(cwd), DOTNET_NOLOGO: 'true', DOTNET_ADD_GLOBAL_TOOLS_TO_PATH: 'false', DOTNET_GENERATE_ASPNET_CERTIFICATE: 'false', NUGET_PACKAGES: packages });   // the audit needs the internet, and source link reads the person's .gitconfig; without NUGET_PACKAGES, NuGet looks for its cache in DOTNET_CLI_HOME
function prepareCodex(options) {
  fs.mkdirSync(codexHome(), { recursive: true });
  if (options.cwd) fs.mkdirSync(runHome(options.cwd), { recursive: true });
  fs.writeFileSync(path.join(codexHome(), 'config.toml'), codexConfig(options));
}
const codex = (args, cwd, klynt) => spawnSync(codexExe(), args, { cwd, env: codexEnv(klynt, cwd), encoding: 'utf8', stdio: ['ignore', 'pipe', 'pipe'], maxBuffer: 1e8, timeout: 120000 });
// The model-visible input at the start of a session, without starting one.
const codexPrompt = (cwd, klynt) => codex(['debug', 'prompt-input', 'hi'], cwd, klynt).stdout;
// The same for Claude Code, which cannot print it: its first request, with these arguments, to a local stand-in. No model, no sign-in.
async function claudePrompt(exe, args, cwd, env, configDir) {
  const s = await standIn(), clean = Object.fromEntries(Object.entries(cleanEnv(env)).filter(([name]) => !/^(CLAUDECODE|CLAUDE_CODE_|CLAUDE_JOB)/.test(name)));
  await new Promise(done => {
    const c = spawn(exe, args, { cwd, stdio: 'ignore', env: { ...clean, ANTHROPIC_BASE_URL: s.url, ANTHROPIC_API_KEY: 'stand-in', CLAUDE_CONFIG_DIR: configDir, DISABLE_AUTOUPDATER: '1' } }), t = setTimeout(() => c.kill(), 60000);
    c.on('error', () => { clearTimeout(t); done(); }).on('close', () => { clearTimeout(t); done(); });
  });
  s.stop();
  return s.requests[0] || '';
}
// Tries the sandbox itself before a run: what an agent could reach that it must not. Empty when it is confined.
function codexReach(cwd, klynt) {
  const probe = `const fs=require('fs'),net=require('net'),out=[],t=(n,f)=>{try{f();out.push(n)}catch{}};
    t('ready',()=>{fs.writeFileSync('obj/probe.txt','x');fs.rmSync('obj/probe.txt');fs.readdirSync(process.argv[2])});
    t('the real Klynt',()=>fs.readdirSync(process.argv[1]));t('the Codex sign-in',()=>fs.readdirSync(process.argv[3]));t('the user profile',()=>fs.readdirSync(process.argv[4]));t('writing Klynt',()=>fs.writeFileSync(process.argv[2]+'/probe.txt','x'));
    const s=net.connect('//./pipe/docker_engine');s.on('connect',()=>{out.push('Docker');end()}).on('error',()=>end());const end=()=>{console.log('REACH '+JSON.stringify(out));process.exit()};`.replace(/\n\s*/g, '');
  const r = codex(['sandbox', '-P', 'eval', '--', 'node', '-e', probe, path.join(__dirname, '..'), path.resolve(klynt), codexHome(), os.homedir()], cwd, klynt), found = /REACH (\[.*\])/.exec(r.stdout);
  const reached = found ? JSON.parse(found[1]) : [];
  return reached.includes('ready') ? reached.filter(n => n !== 'ready') : ['nothing: the sandbox did not start'];
}
// Only a ChatGPT sign-in: an API key would bill each run.
const codexSignedIn = klynt => { const r = codex(['login', 'status'], os.tmpdir(), klynt); return /ChatGPT/.test(r.stdout + r.stderr); };
const codexArgs = prompt => ['exec', '--json', '--ephemeral', '--ignore-rules', prompt];
// Codex's sandbox refuses Docker, so its agent cannot start the API tests' database. The grader runs those tests for both hosts.
const codexTask = prompt => prompt.replace(/Docker is running, so the tests can start their database; the first test run takes a few minutes\./,
  'The API tests need a database, which is not available here: write them anyway, and they run after you finish. Build with `dotnet build -m:1`.');

// Codex's log as Claude-style messages, so one grader reads both. Its usage arrives only when a turn ends.
// A call counts from its start event. `started` holds the calls of this log so far; one that only completes is marked noStart, because nobody knows when it began.
function fromCodex(line, started = new Set()) {
  let e; try { e = JSON.parse(line); } catch { return []; }
  const use = (id, name, input) => { if (started.has(id)) return []; started.add(id); return [{ type: 'assistant', message: { content: [{ type: 'tool_use', id, name, input, ...(e.type === 'item.completed' ? { noStart: true } : {}) }] } }]; };
  const back = (id, content, is_error) => e.type === 'item.completed' ? [{ type: 'user', message: { content: [{ type: 'tool_result', tool_use_id: id, content, is_error }] } }] : [];
  const i = e.item || {}, item = /^item\.(started|completed)$/.test(e.type) ? i.type : '';
  if (item === 'command_execution') return [...use(i.id, 'Bash', { command: i.command }), ...back(i.id, i.aggregated_output || '', i.exit_code !== 0)];
  if (item === 'file_change') return (i.changes || []).flatMap((c, n) => [...use(`${i.id}.${n}`, c.kind === 'add' ? 'Write' : 'Edit', { file_path: c.path }), ...back(`${i.id}.${n}`, '', i.status === 'failed')]);
  if (e.type === 'item.completed' && i.type === 'agent_message') return [{ type: 'assistant', message: { content: [{ type: 'text', text: i.text }] } }, { type: 'last', text: i.text }];
  if (e.type === 'turn.completed') { const u = e.usage || {}, cached = u.cached_input_tokens || 0; return [{ type: 'result', usage: { input_tokens: (u.input_tokens || 0) - cached, cache_read_input_tokens: cached, output_tokens: u.output_tokens || 0 }, reasoning: u.reasoning_output_tokens || 0, total_cost_usd: known(u.input_tokens) && known(u.output_tokens) ? codexCost(u) : undefined }]; }
  if (e.type === 'turn.failed' || e.type === 'error') return [{ type: 'result', is_error: true, result: e.error?.message || e.message || '' }];   // what it cost is not reported
  return [];
}
const codexCost = u => (((u.input_tokens || 0) - (u.cached_input_tokens || 0) - (u.cache_write_input_tokens || 0)) * codexPrice.input + (u.cache_write_input_tokens || 0) * codexPrice.cacheWrite + (u.cached_input_tokens || 0) * codexPrice.cached + (u.output_tokens || 0) * codexPrice.output) / 1e6;
// How a session ended, from its result line; null for any other line. An error means the service ended it (usage limit, lost sign-in, server error, lost stream), and its
// message can be empty. The exceptions end a run by its own doing: its limits and a full context. cost is undefined unless the host reported one.
function ending(line, host) {
  if (!/"type":\s*"(result|turn\.(completed|failed))"/.test(line)) return null;
  let e; try { e = JSON.parse(line); } catch { return null; }
  const r = host === 'codex' ? /^turn\./.test(e.type) && fromCodex(line)[0] : e.type === 'result' && e; if (!r) return null;
  const message = String(r.result ?? '');
  return { cost: known(r.total_cost_usd) ? r.total_cost_usd : undefined, interrupted: r.is_error === true && !/^error_max_/.test(r.subtype) && !/context window|prompt is too long/i.test(message), message };
}
// A whole log: one result, the sum of its turns, with the last message as its text.
function readLog(file, host) {
  const lines = fs.readFileSync(file, 'utf8').split('\n');
  if (host !== 'codex') return lines.flatMap(l => { try { return [JSON.parse(l)]; } catch { return []; } });
  const started = new Set(), events = lines.flatMap(l => fromCodex(l, started)), turns = events.filter(e => e.type === 'result' && !e.is_error), last = events.filter(e => e.type === 'last').pop();
  const sum = k => turns.reduce((n, t) => n + (t.usage[k] || 0), 0);
  return [...events.filter(e => e.type !== 'result' && e.type !== 'last'), ...(turns.length ? [{ type: 'result', result: last?.text || '', num_turns: turns.length, total_cost_usd: turns.reduce((n, t) => n + t.total_cost_usd, 0),
    usage: { input_tokens: sum('input_tokens'), cache_read_input_tokens: sum('cache_read_input_tokens'), output_tokens: sum('output_tokens') } }] : [])];
}
module.exports = { cleanEnv, otherDatabases, codexExe, codexHome, codexModel, codexEffort, codexConfig, prepareCodex, codexEnv, codexPrompt, claudePrompt, codexReach, codexSignedIn, codexArgs, codexTask, ending, readLog };

if (require.main === module) {
  const assert = require('assert');
  const env = cleanEnv({ PATH: 'p', MY_API_KEY: 'x', GITHUB_TOKEN: 'x', DB_PASSWORD: 'x', PGPASSWORD: 'x', DATABASE_URL: 'x', ConnectionStrings__Default: 'x', KLYNT_ROOT: 'k' });
  assert.deepStrictEqual(Object.keys(env), ['PATH', 'KLYNT_ROOT'], 'credentials stay out of an agent\'s environment');
  assert.deepStrictEqual(databaseList('shop-db|postgres:17|0.0.0.0:5433->5432/tcp|\nt1|postgres:17|0.0.0.0:49153->5432/tcp|true\nweb|nginx|0.0.0.0:80->80/tcp|\nquiet|postgres:17|5432/tcp|', '"node.exe","1"\n"postgres.exe","2"\n"postgres.exe","3"'),
    ['shop-db (Docker)', 'postgres.exe'], 'a listening project database is found; the tests\' own, an unpublished one and other programs are not');
  const config = codexConfig({ klynt: 'C:/work/klynt' });
  for (const [what, text] of [['no network', '[permissions.eval.network]\nenabled = false'], ['ChatGPT sign-in only', 'forced_login_method = "chatgpt"'], ['the OS sandbox', 'sandbox = "mxc"'], ['no connectors', 'apps = false'], ['no plugins', 'plugins = false'], ['no web search', 'web_search = "disabled"'], ['no approvals', 'approval_policy = "never"']]) assert(config.includes(text), 'the Codex configuration keeps: ' + what);
  assert(holdsCredential('<packageSourceCredentials><feed>') && !holdsCredential('<packageSources><add key="nuget.org" />'), 'a feed credential is noticed');
  assert(!/mcp_servers|:root|danger/.test(config) && !config.includes('extends'), 'an allowlist, and no outside tools');
  assert.strictEqual((config.match(/= "write"/g) || []).length, 1, 'only the run folder is writable');
  assert(codexTask(require('./tasks.json').usecase.prompt).includes('not available here') && !codexTask(require('./tasks.json').usecase.prompt).includes('Docker is running'), 'the Codex prompt does not promise Docker');
  const file = path.join(os.tmpdir(), `klynt-codex-${process.pid}.jsonl`);
  fs.writeFileSync(file, [{ type: 'item.started', item: { id: 'a', type: 'command_execution', command: 'x' } }, { type: 'item.completed', item: { id: 'a', type: 'command_execution', command: 'cat doc.md', aggregated_output: 'text', exit_code: 0 } },
    { type: 'item.completed', item: { id: 'b', type: 'file_change', changes: [{ path: 'C:\\r\\a.cs', kind: 'add' }, { path: 'C:\\r\\b.cs', kind: 'update' }], status: 'completed' } }, { type: 'item.completed', item: { id: 'c', type: 'agent_message', text: 'done' } },
    { type: 'turn.completed', usage: { input_tokens: 1000000, cached_input_tokens: 900000, output_tokens: 10000 } }].map(e => JSON.stringify(e)).join('\n'));
  const log = readLog(file, 'codex'), result = log.find(e => e.type === 'result'); fs.rmSync(file);
  assert.deepStrictEqual(log.flatMap(e => e.message?.content || []).filter(p => p.type === 'tool_use').map(p => p.name), ['Bash', 'Write', 'Edit'], 'each command and file change counts once');
  assert.strictEqual(result.total_cost_usd.toFixed(2), '0.39', '100k input, 900k cached and 10k output tokens'); assert.strictEqual(result.result, 'done');
  console.log('host checks passed');
}
