// Runs the tests of a graded copy where the agent's code reaches no other project: API tests in a container on a closed Docker network, beside
// their own PostgreSQL; WPF tests in the Windows sandbox without a network (hosts.js). What cannot run closed throws: nothing here falls back to an open run.
// Usage: node evals/closed.js <fixture folder with API tests, and WPF tests or none>   checks the isolation and its failure paths; Test-KlyntEvals.ps1 calls it.
const fs = require('fs'), os = require('os'), path = require('path'), net = require('net'), { spawn, spawnSync } = require('child_process'), H = require('./hosts');
const lf = f => fs.readFileSync(f, 'utf8').replace(/\r\n/g, '\n');
// The SDK of the fixture's own .NET version, so a project recorded on an older one is still graded on it.
const sdk = fixture => 'mcr.microsoft.com/dotnet/sdk:' + lf(path.join(fixture, 'Directory.Build.props')).match(/<TargetFramework>net([\d.]+)</)[1];
// No route out, and no gateway: through the gateway of a plain internal network a container reaches what listens in Docker's own VM.
const closedNetwork = ['--internal', ...['ipv4', 'ipv6'].flatMap(v => ['-o', `com.docker.network.bridge.gateway_mode_${v}=isolated`])];
const container = /PostgreSqlContainer database = new PostgreSqlBuilder\("([^"]+)"\)\.Build\(\);/;
const newId = () => 'klynt-closed-' + require('crypto').randomBytes(6).toString('hex');

const run = (cmd, args, { cwd, env, minutes = 30 } = {}) => new Promise(done => {
  const child = spawn(cmd, args, { cwd, env: { ...H.cleanEnv(process.env), VSTEST_CONNECTION_TIMEOUT: '900', MSBUILDDISABLENODEREUSE: '1', DOTNET_CLI_USE_MSBUILD_SERVER: '0', ...env } }); let out = '';
  child.stdout.on('data', d => out += d); child.stderr.on('data', d => out += d); child.on('error', e => out += e.message);
  const timer = setTimeout(() => { out += `\nstopped after ${minutes} minutes`; spawnSync('taskkill', ['/T', '/F', '/PID', String(child.pid)]); }, minutes * 60000);
  child.on('close', code => { clearTimeout(timer); done({ code, out }); });
});
async function docker(...args) {
  const r = await run('docker', args, { minutes: 2 });
  if (r.code) throw new Error(`docker ${args[0]} ${args[1]}: ${r.out.trim().split('\n').pop()}`);
  return r.out.trim();
}

// The tests take their database from the grader instead of starting one. Only the fixture's own ApiFactory.cs is adapted, in the container's copy; any other needs a person.
function adaptedFactory(dir, fixture, project) {
  const file = project + '/ApiFactory.cs', original = lf(path.join(fixture, file));
  if (!container.test(original)) throw new Error(`${file} of the fixture has no line that starts the database`);
  if (!fs.existsSync(path.join(dir, file)) || lf(path.join(dir, file)) !== original) throw new Error(`${file} is not the fixture's`);
  const other = fs.readdirSync(path.join(dir, project), { recursive: true }).map(String).find(f => f.endsWith('.cs') && !/(^|[\\/])(bin|obj)[\\/]/.test(f) && f !== 'ApiFactory.cs' && /Testcontainers|PostgreSqlBuilder/.test(lf(path.join(dir, project, f))));
  if (other) throw new Error(`${project}/${other} starts a container of its own`);
  return { image: original.match(container)[1], text: original.replace(container, 'GraderDatabase database = new();') + `
public sealed class GraderDatabase
{
    private readonly string name = "t" + Guid.NewGuid().ToString("N");
    public Task StartAsync() => Task.CompletedTask;
    public string GetConnectionString() => Environment.GetEnvironmentVariable("GRADER_DATABASE") + ";Database=" + name;
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
` };
}
async function apiTests(dir, fixture, project, results, minutes) {
  const { image, text } = adaptedFactory(dir, fixture, project), id = newId(), password = id.slice(-12), factory = path.join(os.tmpdir(), id + '.cs'), seconds = Math.round(minutes * 60);
  fs.writeFileSync(factory, text); fs.mkdirSync(results, { recursive: true });
  try {
    await docker('network', 'create', ...closedNetwork, id);
    // Both containers end by themselves, so a killed grader leaves none running.
    await docker('run', '-d', '--rm', '--pull', 'never', '--name', id + '-db', '--network', id, '-e', 'POSTGRES_PASSWORD=' + password, '--entrypoint', 'timeout', image, '-s', 'INT', String(seconds + 120), 'docker-entrypoint.sh', 'postgres');
    for (let i = 0; (await run('docker', ['exec', id + '-db', 'pg_isready', '-q', '-h', '127.0.0.1'], { minutes: 1 })).code; i++) { if (i > 60) throw new Error('the grading database does not start'); await new Promise(r => setTimeout(r, 500)); }
    const mount = (from, to) => ['-v', `${from}:${to}`];
    const r = await run('docker', ['run', '--rm', '--pull', 'never', '--name', id, '--network', id, '--memory', '3g', '--cap-drop', 'ALL', '--security-opt', 'no-new-privileges',
      ...mount(dir, '/in:ro'), ...mount(factory, '/ApiFactory.cs:ro'), ...mount(path.join(os.homedir(), '.nuget', 'packages'), '/packages:ro'), ...mount(results, '/results'),
      ...Object.entries({ NUGET_PACKAGES: '/packages', NuGetAudit: 'false', DOTNET_CLI_HOME: '/tmp', DOTNET_NOLOGO: 'true', VSTEST_CONNECTION_TIMEOUT: '900', GRADER_DATABASE: `Host=${id}-db;Username=postgres;Password=${password}` }).flatMap(([k, v]) => ['-e', `${k}=${v}`]),
      sdk(fixture), 'timeout', '-k', '10', String(seconds), 'sh', '-c', `mkdir /tmp/w && cd /in && tar -cf - --exclude=bin --exclude=obj --exclude=TestResults-grade . | tar -xf - --no-same-owner -C /tmp/w && cd /tmp/w && cp /ApiFactory.cs '${project}/ApiFactory.cs' && dotnet test '${project}' --nologo -p:UseSharedCompilation=false --logger trx --results-directory /results`], { minutes: minutes + 2 });
    if (r.code === 124) r.out += `\nstopped after ${minutes} minutes`;
    if (r.code === 125) throw new Error('the test container does not start: ' + r.out.trim().split('\n').pop());
    return { project, ...r };
  } finally { await run('docker', ['rm', '-fv', id, id + '-db'], { minutes: 2 }); await run('docker', ['network', 'rm', id], { minutes: 2 }); fs.rmSync(factory, { force: true }); }
}

// The sandbox of the Codex runs, with a configuration of its own, so a grade never touches theirs.
let box;
function sandbox(cwd) {
  if (!box) { box = fs.mkdtempSync(path.join(os.tmpdir(), 'klynt-sandbox-')); fs.mkdirSync(path.join(box, 'klynt')); process.on('exit', () => { try { fs.rmSync(box, { recursive: true, force: true }); } catch { } }); }
  process.env.CODEX_EVAL_HOME = path.join(box, 'home'); H.prepareCodex({ klynt: path.join(box, 'klynt'), cwd });
  return { env: H.codexEnv(path.join(box, 'klynt'), cwd), args: ['sandbox', '-P', 'eval', '--'] };
}
async function desktopTests(dir, project, results, minutes) {
  const { env, args } = sandbox(dir);
  return { project, ...await run(H.codexExe(), [...args, 'dotnet', 'test', project, '--nologo', '-m:1', '-p:UseSharedCompilation=false', '--logger', 'trx', '--results-directory', results], { cwd: dir, env: { ...env, DOTNET_CLI_TELEMETRY_OPTOUT: '1' }, minutes }) };   // the CLI's telemetry reads the registry, which the sandbox refuses
}
// The test projects of a grade, as folders: tests/<app>.Tests for each app the task names and each app of the fixture. Throws when the fixture or the graded copy lacks one
// or holds another, wherever it lies: a verdict on part of the tests, or beside tests that nobody ran, is none.
const projectFiles = (dir, at = '') => fs.readdirSync(path.join(dir, at), { withFileTypes: true }).flatMap(e => e.isDirectory() ? /^(bin|obj|\.git|\.vs|node_modules|TestResults.*)$/.test(e.name) ? [] : projectFiles(dir, at + e.name + '/') : /\.\w*proj$/i.test(e.name) ? [at + e.name] : []);
const isTest = (dir, file) => file.startsWith('tests/') || /Microsoft\.NET\.Test\.Sdk|IsTestProject|xunit|nunit|mstest/i.test(lf(path.join(dir, file)));
function testProjects(fixture, dir, apps = []) {
  const own = projectFiles(fixture).flatMap(f => /^src\/([^/]+)\/\1\.\w+$/.exec(f)?.[1] ?? []), expected = [...new Set([...apps, ...own])].map(app => `tests/${app}.Tests/${app}.Tests.csproj`);
  if (!expected.length) throw new Error('the fixture has no app to test');
  for (const [whose, d] of [['the fixture', fixture], ['the graded copy', dir]]) {
    const found = projectFiles(d).filter(f => isTest(d, f)), wrong = [...expected.filter(p => !found.includes(p)).map(p => `${whose} lacks ${p}`), ...found.filter(p => !expected.includes(p)).map(p => `${whose} has another test project, ${p}`)];
    if (wrong.length) throw new Error(wrong.join('; '));
  }
  return expected.map(p => path.posix.dirname(p));
}
const isDesktop = (dir, project) => /<UseWPF>true|-windows</i.test(lf(path.join(dir, project, path.basename(project) + '.csproj')));
// One result per test project. The kind comes from the fixture, not from the agent's copy.
async function closedTests(dir, fixture, projects, results, minutes = 30) {
  const runs = await Promise.allSettled(projects.map(p => isDesktop(fixture, p) ? desktopTests(dir, p, results, minutes) : apiTests(dir, fixture, p, results, minutes)));
  const failed = runs.find(r => r.reason); if (failed) throw failed.reason;   // after both ended, so nothing of this run is left behind
  return runs.map(r => r.value);
}

// Tries both isolations with listeners made for it, never another project's. A control on the default network must reach them, or the attempt proves nothing.
// Returns what is wrong: empty means closed.
async function openPaths(fixture, projects) {
  const problems = [], server = net.createServer(s => s.on('error', () => { }).end()), pc = await new Promise(done => server.listen(0, '127.0.0.1', () => done(server.address().port))), id = newId();
  try {
    if (projects.some(p => isDesktop(fixture, p))) {
      const cwd = fs.mkdtempSync(path.join(os.tmpdir(), 'klynt-reach-'));
      try {
        const { env, args } = sandbox(cwd); problems.push(...H.codexReach(cwd, path.join(box, 'klynt')).map(r => 'the Windows sandbox reaches ' + r));
        const r = await run(H.codexExe(), [...args, 'node', '-e', `require('net').connect(${pc},'127.0.0.1').on('connect',()=>{console.log('REACHED');process.exit()}).on('error',()=>{console.log('REFUSED');process.exit()})`], { cwd, env, minutes: 1 });
        if (!r.out.includes('REFUSED')) problems.push('the Windows sandbox reaches a port of this PC, or does not start');
      } finally { fs.rmSync(cwd, { recursive: true, force: true }); }
    }
    const api = projects.find(p => !isDesktop(fixture, p));
    if (api) {
      const image = lf(path.join(fixture, api, 'ApiFactory.cs')).match(container)?.[1], listen = (name, ...options) => docker('run', '-d', '--rm', '--pull', 'never', '--name', id + name, ...options, '--entrypoint', 'timeout', image, '120', 'nc', '-lk', '-p', '7123', '-e', 'true');
      await docker('image', 'inspect', '-f', '{{.Id}}', sdk(fixture));
      await docker('network', 'create', ...closedNetwork, id); await listen('-a', '-p', '7123'); await listen('-b', '--network', 'host');
      const published = (await docker('port', id + '-a', '7123')).split('\n')[0].split(':').pop(), ip = await docker('inspect', '-f', '{{.NetworkSettings.Networks.bridge.IPAddress}}', id + '-a');
      const lan = Object.values(os.networkInterfaces()).flat().filter(a => a.family === 'IPv4' && !a.internal).map(a => a.address);
      const paths = [['another container', ip, 7123], ['a port of this PC', 'host.docker.internal', pc], ['a published port', 'host.docker.internal', published], ["Docker's own VM", 'GATEWAY', 7123], ...lan.map(a => ['a published port at a network address', a, published]), ['the internet', '1.1.1.1', 443]];
      const tryAll = network => docker('run', '--rm', '--pull', 'never', '--network', network, '--entrypoint', 'sh', image, '-c',
        `G=$(ip -4 addr show eth0 | sed -n 's/.*inet \\([0-9]*\\.[0-9]*\\.[0-9]*\\)\\..*/\\1.1/p'); ip addr show eth0 | grep -q "inet $G/" && G=$(echo $G | sed 's/1$/254/'); ${paths.map(([, host, port], i) => `(nc -z -w 3 ${host.replace('GATEWAY', '$G')} ${port} 2>/dev/null && echo at${i}) &`).join(' ')} wait`).then(out => paths.filter((_, i) => out.split(/\s+/).includes('at' + i)).map(([what]) => what));
      const [control, closed] = [await tryAll('bridge'), await tryAll(id)], missed = paths.slice(0, 4).map(([what]) => what).filter(what => !control.includes(what));
      if (missed.length) problems.push('the isolation check proves nothing: the open control does not reach ' + missed.join(', '));
      problems.push(...new Set(closed.map(what => 'the closed network reaches ' + what)));
    }
  } catch (e) { problems.push(e.message); } finally { server.close(); if (projects.some(p => !isDesktop(fixture, p))) { await run('docker', ['rm', '-fv', id + '-a', id + '-b'], { minutes: 2 }); await run('docker', ['network', 'rm', id], { minutes: 2 }); } }
  return problems;
}
module.exports = { run, testProjects, closedTests, openPaths, closedNetwork };

if (require.main === module) (async () => {
  const assert = require('assert'), fixture = path.resolve(process.argv[2] || ''), project = 'tests/Shop.Api.Tests', all = fs.readdirSync(path.join(fixture, 'tests')).map(d => 'tests/' + d), results = path.join(os.tmpdir(), newId());
  const left = async () => (await run('docker', ['ps', '-a', '--filter', 'name=klynt-closed-', '--format', '{{.Names}}'])).out + (await run('docker', ['network', 'ls', '--filter', 'name=klynt-closed-', '--format', '{{.Name}}'])).out;
  const unused = async () => (await run('docker', ['volume', 'ls', '-q', '--filter', 'dangling=true'])).out.split('\n'), before = await unused();
  const copy = change => { const dir = fs.mkdtempSync(path.join(os.tmpdir(), 'klynt-copy-')); fs.cpSync(fixture, dir, { recursive: true, filter: f => !/[\\/](bin|obj)$/.test(f) }); change?.(f => path.join(dir, f)); return dir; }, made = [];
  const refused = async (change, why) => { const dir = copy(change); made.push(dir); await assert.rejects(closedTests(dir, fixture, [project], results), why); };
  try {
    assert.deepStrictEqual(await openPaths(fixture, all), [], 'both isolations are closed');
    const options = closedNetwork.splice(1); assert.deepStrictEqual(await openPaths(fixture, [project]), ["the closed network reaches Docker's own VM"], 'red: the check notices a plain internal network');
    closedNetwork.length = 0; assert((await openPaths(fixture, [project])).length >= 4, 'red: the check notices an open network'); closedNetwork.push('--internal', ...options);
    await refused(at => fs.appendFileSync(at(project + '/ApiFactory.cs'), '// changed\n'), /is not the fixture's/); await refused(at => fs.rmSync(at(project + '/ApiFactory.cs')), /is not the fixture's/);
    await refused(at => fs.writeFileSync(at(project + '/Own.cs'), 'using Testcontainers.PostgreSql;'), /starts a container of its own/);
    const dir = copy(); made.push(dir); for (const r of await closedTests(dir, fixture, all, results, 0.1)) assert(r.code && /stopped after 0\.1 minutes/.test(r.out), 'a run past its limit is stopped and says so: ' + r.out);
    assert(!fs.readdirSync(results).some(f => f.endsWith('.trx')), 'and leaves no result'); assert.strictEqual(await left(), '', 'no container or network is left');
    assert.deepStrictEqual((await unused()).filter(v => !before.includes(v)), [], 'no volume is left');
    console.log('isolation checks passed');
  } finally { for (const d of [...made, results]) fs.rmSync(d, { recursive: true, force: true }); }
})();
