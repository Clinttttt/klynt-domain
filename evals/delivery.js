// What does each host really send to its model? Checks a delivery design on the installed Claude Code and Codex, without a model or a cost:
// Codex prints its prompt input, and Claude Code talks to a local stand-in (standin.js). Each case counts the whole copies of the Klynt block at launch, and names its missing lines.
// Usage: node evals/delivery.js <new scratch folder outside your profile> [block.md, default candidates/delivery/agents-pointer.md]
// "unsupported" cases are known gaps: they pass while the gap is as documented, so a host that changes shows up either way.
const fs = require('fs'), path = require('path'), { spawn, spawnSync } = require('child_process'), H = require('./hosts'), A = require('./accept');
const scratch = path.resolve(process.argv[2] || ''), read = f => fs.readFileSync(f, 'utf8').replace(/\r\n/g, '\n'), cand = f => read(path.join(__dirname, 'candidates', 'delivery', f));
if (!process.argv[2] || fs.existsSync(scratch) || scratch.toLowerCase().startsWith(process.env.USERPROFILE.toLowerCase())) { console.error('Usage: node evals/delivery.js <new scratch folder outside your profile> [block.md]'); process.exit(1); }
const block = process.argv[3] ? read(process.argv[3]) : cand('agents-pointer.md'), bridge = cand('klynt.md'), wanted = A.parseBlock(block);
// Codex keeps the first 32 KiB of an AGENTS.md. With this much owner text first, the cut falls after the block's first sentence and before its target.
const beforeCut = 32 * 1024 - Buffer.byteLength(block.slice(0, block.indexOf('\n- `src/') > 0 ? block.indexOf('\n- `src/') : block.indexOf('\n- ')));
const claudeExe = process.env.CLAUDE_EXE || path.join(process.env.USERPROFILE, '.local', 'bin', 'claude.exe');
process.env.CODEX_EVAL_HOME = path.join(scratch, 'codex-home');
const ownC = 'OWNER-CLAUDE rule.\n', ownA = '\nOWNER-AGENTS rule.\n', filler = n => '\n' + ('x'.repeat(99) + '\n').repeat(Math.ceil(n / 100)).slice(0, n), api = 'src/Shop.Api', wpf = 'src/Shop.Desktop';
const B = { 'AGENTS.md': block, '.claude/rules/klynt.md': bridge }, BO = { ...B, 'CLAUDE.md': ownC, 'AGENTS.md': block + ownA };
const both = { pluginConfigs: { 'cc-plugin-agents-md@builtin': { options: { instructionFiles: 'claude-md-and-agents-md' } } } }, nested = { [api + '/AGENTS.md']: 'OWNER-NESTED rule.\n' };
// [case, files, start folder, expected block copies, owner texts expected (true) or missing (false), options]
const cases = {
  claude: [
    ['no owner files', B, '.', 1], ['no owner files', B, api, 1], ['no owner files', B, wpf, 1],
    ['owner CLAUDE.md and AGENTS.md', BO, '.', 1, { 'OWNER-CLAUDE': true, 'OWNER-AGENTS': true }],
    ['owner CLAUDE.md and AGENTS.md', BO, api, 0, { 'OWNER-CLAUDE': true, 'are in the root `AGENTS.md`': true }, { unsupported: 'headless start in a subfolder beside a CLAUDE.md: only the pointer to AGENTS.md arrives' }],
    ['owner CLAUDE.md and AGENTS.md', BO, wpf, 0, { 'OWNER-CLAUDE': true, 'are in the root `AGENTS.md`': true }, { unsupported: 'the same' }],
    ['owner text in AGENTS.md, no CLAUDE.md', { ...B, 'AGENTS.md': block + ownA }, '.', 1, { 'OWNER-AGENTS': true }], ['owner text in AGENTS.md, no CLAUDE.md', { ...B, 'AGENTS.md': block + ownA }, api, 1, { 'OWNER-AGENTS': true }],
    ['owner CLAUDE.md that imports AGENTS.md', { ...B, 'CLAUDE.md': ownC + '@AGENTS.md\n' }, '.', 1, { 'OWNER-CLAUDE': true }],
    ['personal CLAUDE.local.md', { ...B, 'CLAUDE.local.md': 'OWNER-LOCAL rule.\n' }, '.', 1, { 'OWNER-LOCAL': true }, { sources: 'project,local' }],
    ['set to read both files', BO, '.', 1, { 'OWNER-CLAUDE': true, 'OWNER-AGENTS': true }, { settings: both }],
    ['owner AGENTS.md of 40 KB', { ...BO, 'AGENTS.md': block + filler(40000) + ownA }, '.', 1, { 'OWNER-AGENTS': true }],
    ['without the import file', { 'AGENTS.md': block, 'CLAUDE.md': ownC }, '.', 0, { 'OWNER-CLAUDE': true }, { unsupported: 'AGENTS.md alone: Claude Code skips it when a CLAUDE.md exists' }],
  ],
  codex: [
    ['no owner files', B, '.', 1], ['no owner files', B, api, 1], ['no owner files', B, wpf, 1],
    ['owner CLAUDE.md and AGENTS.md', BO, '.', 1, { 'OWNER-AGENTS': true, 'OWNER-CLAUDE': false }], ['owner CLAUDE.md and AGENTS.md', BO, api, 1, { 'OWNER-AGENTS': true }], ['owner CLAUDE.md and AGENTS.md', BO, wpf, 1, { 'OWNER-AGENTS': true }],
    ['owner AGENTS.md nested in the API', { ...BO, ...nested }, api, 1, { 'OWNER-AGENTS': true, 'OWNER-NESTED': true }],
    ['owner AGENTS.md of 40 KB: the block survives', { ...BO, 'AGENTS.md': block + filler(40000) + ownA }, '.', 1, { 'OWNER-AGENTS': false }],
    ['owner AGENTS.md just under 32 KiB, before Klynt', { 'AGENTS.md': filler(32600) + ownA }, '.', 0, { 'OWNER-AGENTS': true }],
    ['the same file with the block', { ...B, 'AGENTS.md': block + filler(32600) + ownA }, '.', 1, { 'OWNER-AGENTS': false }, { unsupported: "the block pushes the owner's last lines past Codex's 32 KiB limit" }],
    ['Klynt\'s block after a long owner AGENTS.md: cut inside the block', { ...B, 'AGENTS.md': filler(beforeCut - 1) + block }, '.', 0, {}, { unsupported: 'only the first lines of the block arrive, so it goes before the owner\'s text', partial: true }],
    ['owner AGENTS.override.md', { ...BO, 'AGENTS.override.md': 'OWNER-OVERRIDE rule.\n' }, '.', 0, { 'OWNER-OVERRIDE': true }, { unsupported: 'the override hides AGENTS.md' }],
  ] };
const count = (text, needle) => text.split(JSON.stringify(needle).slice(1, -1)).length - 1;
function project(name, files) {
  const dir = path.join(scratch, name);
  for (const d of [api, wpf, '.claude/rules']) fs.mkdirSync(path.join(dir, d), { recursive: true });
  for (const [f, text] of Object.entries(files)) fs.writeFileSync(path.join(dir, f), text);
  spawnSync('git', ['init', '-q'], { cwd: dir });
  return dir;
}
const claude = (cwd, { sources = 'project', settings = {} } = {}) => H.claudePrompt(claudeExe, ['-p', 'hi', '--model', 'claude-sonnet-5', '--setting-sources', sources, '--strict-mcp-config', '--settings', JSON.stringify(settings), '--no-session-persistence'], cwd, process.env, path.join(scratch, 'claude-home'));
(async () => {
  let failed = 0; const gaps = [];
  for (const [host, exe] of [['claude', claudeExe], ['codex', H.codexExe()]]) {
    const version = fs.existsSync(exe) ? spawnSync(exe, ['--version'], { encoding: 'utf8', env: { ...H.cleanEnv(process.env), CODEX_HOME: scratch } }).stdout.trim() : '';
    if (!version) { console.log(`NOT RUN: ${host} is not installed`); continue; }
    console.log(`\n${host} ${version}`);
    const klynt = path.join(scratch, 'klynt'); fs.mkdirSync(klynt, { recursive: true });
    const send = (dir, start, opt) => host === 'claude' ? claude(path.join(dir, start), opt) : (H.prepareCodex({ klynt, repository: dir }), Promise.resolve(H.codexPrompt(path.join(dir, start), klynt)));
    const size = {}; let n = 0;
    for (const [name, files, start, copies, owner = {}, opt = {}] of cases[host]) {
      const text = await send(project(`${host[0]}${String(++n).padStart(2, '0')}`, files), start, opt), s = A.seen(text, wanted), got = s?.copies, part = !!s && !got && s.missing.length < wanted.body.split('\n').filter(l => l.trim()).length, wrong = Object.entries(owner).filter(([t, want]) => (count(text, t) > 0) !== want).map(([t]) => t);
      const ok = !!s && got === copies && part === !!opt.partial && !wrong.length; failed += !ok;
      if (opt.unsupported) gaps.push(`${host}: ${name}, started in ${start}: ${opt.unsupported}`);
      console.log(`${ok ? 'PASS' : 'FAIL'}: ${name}, started in ${start}: ${got} cop${got === 1 ? 'y' : 'ies'}${part ? `, only a part (missing: ${s.missing.join(' | ').slice(0, 90)})` : ''}${ok ? '' : !s ? ' (ERROR: the host sent nothing readable)' : ` (expected ${copies})${wrong.length ? ', wrong: ' + wrong.join(', ') : ''}`}${opt.unsupported ? '  [unsupported]' : ''}`);
    }
    for (const [k, files] of [['none', {}], ['klynt', B]]) size[k] = (await send(project(`${host[0]}-size-${k.padEnd(5, '_')}`, files), '.')).length;
    console.log(`Context added at launch: ${size.klynt - size.none} characters, about ${Math.round((size.klynt - size.none) / 4)} tokens`);
  }
  console.log('\nUnsupported, as documented:\n' + gaps.map(g => '- ' + g).join('\n'));
  console.log(failed ? `\nSUMMARY: ${failed} failed` : '\nSUMMARY: all as expected');
  process.exit(failed ? 1 : 0);
})();
