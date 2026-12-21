// Builds the projects agents work on, from this repository's starter, so a fixture always matches today's Klynt.
// Usage: node evals/fixtures.js <starter-api|weak-api> <new folder>
//   starter-api  the starter (Shop.Api) with Klynt installed for both agents: good examples and architecture tests.
//   weak-api     the same, but Orders is one OrderEndpoints.cs with AppDbContext inline, the entity has public setters,
//                and there are no architecture tests: a project whose nearby code breaks Klynt's placement rules.
const fs = require('fs'), path = require('path'), { spawnSync } = require('child_process');
const klynt = path.resolve(__dirname, '..');

function ps(script, args) {
  const r = spawnSync('powershell', ['-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', path.join(klynt, script), ...args], { encoding: 'utf8' });
  if (r.status !== 0) throw new Error(`${script} failed: ${r.stdout}${r.stderr}`);
}

function build(kind, dest) {
  if (!['starter-api', 'weak-api'].includes(kind)) throw new Error('Unknown fixture: ' + kind);
  if (fs.existsSync(dest)) throw new Error(dest + ' already exists');
  ps('starter/New-KlyntApi.ps1', ['-Name', 'Shop.Api', '-Path', dest]);
  ps('scripts/Install-Klynt.ps1', ['-Project', dest, '-Agent', 'Both', '-Activation', 'Automatic']);
  if (kind === 'weak-api') {
    for (const f of fs.readFileSync(path.join(__dirname, 'fixtures', 'weak-api.remove'), 'utf8').split('\n').map(s => s.trim()).filter(Boolean))
      fs.rmSync(path.join(dest, f));
    fs.rmSync(path.join(dest, 'src/Shop.Api/Modules/Orders/Features'), { recursive: true });
    fs.cpSync(path.join(__dirname, 'fixtures', 'weak-api'), dest, { recursive: true });
    const tests = path.join(dest, 'tests/Shop.Api.Tests/Shop.Api.Tests.csproj');
    fs.writeFileSync(tests, fs.readFileSync(tests, 'utf8').replace(/^.*NetArchTest\.Rules.*\r?\n/m, ''));
  }
}

module.exports = { build };
if (require.main === module) {
  const [kind, dest] = process.argv.slice(2);
  if (!kind || !dest) { console.error('Usage: node evals/fixtures.js <starter-api|weak-api> <new folder>'); process.exit(1); }
  build(kind, path.resolve(dest));
  console.log(`Built ${kind} in ${path.resolve(dest)}`);
}
