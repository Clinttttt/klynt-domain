// Builds the projects agents work on, from this repository's starter, so a fixture always matches today's Klynt.
// Usage: node evals/fixtures.js <starter-api|weak-api|bare-api|mixed> <new folder>
//   starter-api  the starter (Shop.Api) with Klynt installed for both agents: good examples and architecture tests.
//   weak-api     the same, but Orders is one OrderEndpoints.cs with AppDbContext inline, the entity has public setters,
//                and there are no architecture tests: a project whose nearby code breaks Klynt's placement rules.
//   bare-api     weak-api with no use case to copy: no OrderEndpoints.cs, no Accounts features or timed job, no tests that call them.
//   mixed        weak-api plus a WPF back-office app (src/Shop.Desktop, Klynt's desktop layout) and its view-model tests, in one solution.
const fs = require('fs'), path = require('path'), { spawnSync } = require('child_process');
const klynt = path.resolve(__dirname, '..');

function ps(script, args) {
  const r = spawnSync('powershell', ['-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', path.join(klynt, script), ...args], { encoding: 'utf8' });
  if (r.status !== 0) throw new Error(`${script} failed: ${r.stdout}${r.stderr}`);
}

function build(kind, dest) {
  if (!['starter-api', 'weak-api', 'bare-api', 'mixed'].includes(kind)) throw new Error('Unknown fixture: ' + kind);
  if (fs.existsSync(dest)) throw new Error(dest + ' already exists');
  ps('starter/New-KlyntApi.ps1', ['-Name', 'Shop.Api', '-Path', dest]);
  ps('scripts/Install-Klynt.ps1', ['-Project', dest, '-Agent', 'Both', '-Activation', 'Automatic']);
  if (kind !== 'starter-api') {
    for (const f of fs.readFileSync(path.join(__dirname, 'fixtures', 'weak-api.remove'), 'utf8').split('\n').map(s => s.trim()).filter(Boolean))
      fs.rmSync(path.join(dest, f));
    fs.rmSync(path.join(dest, 'src/Shop.Api/Modules/Orders/Features'), { recursive: true });
    fs.cpSync(path.join(__dirname, 'fixtures', 'weak-api'), dest, { recursive: true });
    const tests = path.join(dest, 'tests/Shop.Api.Tests/Shop.Api.Tests.csproj');
    fs.writeFileSync(tests, fs.readFileSync(tests, 'utf8').replace(/^.*NetArchTest\.Rules.*\r?\n/m, ''));
  }
  const edit = (file, from, to) => { const f = path.join(dest, file), text = fs.readFileSync(f, 'utf8'); if (!text.includes(from)) throw new Error(`${file}: missing ${from}`); fs.writeFileSync(f, text.replace(from, to)); };
  if (kind === 'bare-api') {
    for (const f of ['src/Shop.Api/Modules/Orders/OrderEndpoints.cs', 'src/Shop.Api/Modules/Accounts/Features', 'src/Shop.Api/Modules/Accounts/Background', 'tests/Shop.Api.Tests/AccountsTests.cs', 'tests/Shop.Api.Tests/OrdersTests.cs'])
      fs.rmSync(path.join(dest, f), { recursive: true });
    const wiring = 'src/Shop.Api/DependencyInjection/AuthenticationServices.cs';   // what it registers from the folders just removed
    for (const line of ['using Shop.Api.Modules.Accounts.Background;\n', 'using Shop.Api.Modules.Accounts.Features.Login;\n', '        services.AddSingleton<SignInFailures>();\n', '\n            .AddHostedService<ExpiredSessionCleanup>()'])
      edit(wiring, line, '');
  }
  if (kind === 'mixed') {
    fs.cpSync(path.join(__dirname, 'fixtures', 'mixed'), dest, { recursive: true, filter: f => !/[\\/](bin|obj)$/.test(f) });   // an editor may have restored the project here
    edit('Directory.Packages.props', '<ItemGroup>', '<ItemGroup>\n    <PackageVersion Include="CommunityToolkit.Mvvm" Version="8.4.0" />\n    <PackageVersion Include="Microsoft.Extensions.Hosting" Version="10.0.15" />');
    edit('Shop.Api.slnx', '<Project Path="src/Shop.Api/Shop.Api.csproj" />', '<Project Path="src/Shop.Api/Shop.Api.csproj" />\n    <Project Path="src/Shop.Desktop/Shop.Desktop.csproj" />');
    edit('Shop.Api.slnx', '<Project Path="tests/Shop.Api.Tests/Shop.Api.Tests.csproj" />', '<Project Path="tests/Shop.Api.Tests/Shop.Api.Tests.csproj" />\n    <Project Path="tests/Shop.Desktop.Tests/Shop.Desktop.Tests.csproj" />');
  }
}

module.exports = { build };
if (require.main === module) {
  const [kind, dest] = process.argv.slice(2);
  if (!kind || !dest) { console.error('Usage: node evals/fixtures.js <starter-api|weak-api|bare-api|mixed> <new folder>'); process.exit(1); }
  build(kind, path.resolve(dest));
  console.log(`Built ${kind} in ${path.resolve(dest)}`);
}
