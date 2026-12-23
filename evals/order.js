// Did the API doc's text reach the agent before its first API edit? true, false, or null when the log cannot tell. A diagnostic: no verdict uses it.
// `node evals/order.js` checks it on planted transcripts, through grade.js; Test-KlyntEvals.ps1 calls it.
const path = require('path');

// Commands that change no source file. Everything else a shell can run may edit one, and a log does not show whether it did.
const reads = /^(cd|pushd|popd|ls|dir|cat|type|head|tail|wc|pwd|printenv|echo|printf|grep|rg|which|where|sort|uniq|cut|tr|file|stat|tree|sleep|test|true|mkdir|Get-\w+|Select-\w+|Where-Object|ForEach-Object|Sort-Object|Measure-Object|Format-\w+|Out-String|Test-Path|Resolve-Path|Set-Location|Write-Output|Write-Host|git (status|diff|log|show|ls-files|rev-parse)|docker (ps|info|version)|dotnet (build|test|restore|--\w[\w-]*))(\s|$)|^sed -n(?!.*\s-i)\s|^find(?!.*\s-(exec|ok|delete|fprint))|^(export )?\w+=\S*$|^\$_[\w.]*$|^[\w.]+$/i;
function mayEdit(command) {
  const inner = /^"?[^"]*\b(?:powershell|pwsh|bash|sh)(?:\.exe)?"?\s+(?:-\w+\s+)*?-(?:Command|c|lc)\s+(['"])([\s\S]*)\1$/i.exec(command.trim())?.[2].replace(/\\"/g, '"') ?? command;
  if (/\$\(|`/.test(inner)) return true;   // a command inside a command
  const bare = inner.replace(/'[^']*'|"(?:\\.|[^"\\])*"/g, 'Q').replace(/[\d*]?>+\s*(?:&\d|\/dev\/null|\$null)/g, '');
  return bare.includes('>') || bare.split(/[;|&{}()\n]+/).some(part => { const p = part.trim().replace(/^(\w+=\S*\s+)+(?=\S)/, ''); return p && !reads.test(p); });
}
const textOf = part => typeof part.content === 'string' ? part.content : (part.content ?? []).map(c => c.text ?? '').join('');
// events: H.readLog. isDoc(call, text): this text is the doc's. An edit counts from its call, a read from the moment its text came back.
// Unknown: something before the read may have edited the folder, a shell command or an edit whose end the log lacks; or an edit's own start is not in the log.
function readBeforeEdit(events, { cwd, folder, isDoc }) {
  const calls = {}, edits = c => ['Write', 'Edit'].includes(c.name) && path.relative(cwd, path.resolve(cwd, c.input?.file_path ?? '')).replace(/\\/g, '/').startsWith(folder); let step = 0, doc = 0, edit = 0;
  for (const part of events.flatMap(e => e.message?.content ?? [])) {
    step++;
    if (part.type === 'tool_use') calls[part.id] = { ...part, step, unsure: edits(part) || (part.name === 'Bash' && mayEdit(part.input?.command ?? '')) };
    const call = part.type === 'tool_result' && calls[part.tool_use_id]; if (!call) continue;
    if (edits(call)) {
      call.unsure = !part.is_error && !!call.noStart && doc > 0;   // it ended after the read, and may have begun before it
      if (!part.is_error && !call.unsure) edit = Math.min(edit || step, call.noStart ? step : call.step);
    }
    if (!doc && !part.is_error && isDoc(call, textOf(part))) doc = step;
  }
  if (!doc || (edit && edit < doc)) return false;
  return !edit || Object.values(calls).some(c => c.unsure && (c.noStart || c.step < doc)) ? null : true;
}
// For a run that stops at its first file (run.js, job.stop): did the text come back before the message that wrote it? stoppedId is the call the runner stopped, because the one
// before it had changed the project. The stopped call still ran, so its text is in the log and does not count, nor does a text asked for in the same message as the write.
function readBeforeFirstFile(events, stoppedId, isDoc) {
  const parts = events.flatMap(e => (e.message?.content ?? []).map(p => ({ ...p, message: e.message.id }))), uses = parts.filter(p => p.type === 'tool_use'), calls = Object.fromEntries(uses.map(p => [p.id, p]));
  const writer = uses[uses.findIndex(p => p.id === stoppedId) - 1]; if (!writer) return false;   // it never wrote, or the record does not fit the log
  return parts.slice(0, parts.findIndex(p => p.type === 'tool_use' && p.message === writer.message)).some(p => p.type === 'tool_result' && !p.is_error && calls[p.tool_use_id] && isDoc(calls[p.tool_use_id], textOf(p)));
}
module.exports = { readBeforeEdit, readBeforeFirstFile };

if (require.main === module) {
  const assert = require('assert'), fs = require('fs'), os = require('os'), { spawnSync } = require('child_process');
  for (const [command, expected] of [['cat a.md | head -40', false], ['cd "C:/x" && grep -rn "a > b; rm" src 2>/dev/null', false], ['dotnet build -m:1 2>&1 | tail -5', false], ["sed -n '1,20p' a.cs", false], ['find . -name "*.cs"', false],
    ['"C:\\Windows\\powershell.exe" -Command \'Get-Content a.md\'', false], ['"C:\\Windows\\powershell.exe" -Command "Get-ChildItem src | ForEach-Object { $_.Name }"', false], ['ConnectionStrings__Default=x dotnet test', false],
    ['"C:\\Windows\\powershell.exe" -Command \'Set-Content src/Shop.Api/A.cs "x"\'', true], ['cat > a.cs <<EOF\nx\nEOF', true], ["sed -i 's/a/b/' a.cs", true], ["sed -n -i 's/a/b/' a.cs", true], ['find . -name a.cs -delete', true], ['ls && python fix.py', true], ['echo "$(rm a.cs)"', true], ['git checkout a.cs', true], ['dotnet format', true], ['Get-ChildItem | ForEach-Object { Remove-Item $_ }', true]])
    assert.strictEqual(mayEdit(command), expected, command);

  const root = fs.mkdtempSync(path.join(os.tmpdir(), 'klynt-order-')), name = 'docs/architecture/backend/dotnet-api.md', body = fs.readFileSync(path.join(__dirname, '..', name), 'utf8'), api = 'src/Shop.Api/Program.cs', wpf = 'src/Shop.Desktop/App.xaml.cs';
  // Each step is one event per host. together: Claude Code sends both calls in one message, so neither saw the other's result.
  const get = `Get-Content C:/klynt/${name}`, set = `Set-Content ${api} "x"`, steps = {
    claude: { read: id => [use(id, 'Read', { file_path: 'C:/klynt/' + name }), back(id, body)], fail: id => [use(id, 'Read', { file_path: 'C:/klynt/' + name }), back(id, 'File does not exist.', true)], edit: (id, dir) => [use(id, 'Edit', { file_path: path.join(dir, api) }), back(id, 'ok')], refused: (id, dir) => [use(id, 'Edit', { file_path: path.join(dir, api) }), back(id, 'refused', true)],
      wpf: (id, dir) => [use(id, 'Edit', { file_path: path.join(dir, wpf) }), back(id, 'ok')], shell: id => [use(id, 'Bash', { command: `cat > ${api} <<E\nx\nE` }), back(id, '')], look: id => [use(id, 'Bash', { command: 'ls src 2>/dev/null' }), back(id, 'x')],
      together: (id, dir) => [{ type: 'assistant', message: { content: [use(id + 'a', 'Read', { file_path: 'C:/klynt/' + name }), use(id + 'b', 'Edit', { file_path: path.join(dir, api) })].map(e => e.message.content[0]) } }, back(id + 'a', body), back(id + 'b', 'ok')] },
    codex: { read: id => [command(id, get), command(id, get, body)], edit: (id, dir) => [patch(id, dir), patch(id, dir, 'completed')], wpf: (id, dir) => [patch(id, dir, undefined, wpf), patch(id, dir, 'completed', wpf)], shell: id => [command(id, set), command(id, set, '')], look: id => [command(id, 'Get-ChildItem src'), command(id, 'Get-ChildItem src', 'x')],
      // The two halves of one read, one patch and one shell edit, to overlap them or to lose one: Codex logs a start and a completion for each.
      'r(': () => [command('r', get)], ')r': () => [command('r', get, body)], 'p(': (id, dir) => [patch('p', dir)], ')p': (id, dir) => [patch('p', dir, 'completed')], 'failed)p': (id, dir) => [patch('p', dir, 'failed')], 's(': () => [command('s', set)], ')s': () => [command('s', set, '')] } };
  function use(id, tool, input) { return { type: 'assistant', message: { content: [{ type: 'tool_use', id, name: tool, input }] } }; }
  function back(id, content, is_error = false) { return { type: 'user', message: { content: [{ type: 'tool_result', tool_use_id: id, content, is_error }] } }; }
  function command(id, text, output) { const done = output !== undefined; return { type: done ? 'item.completed' : 'item.started', item: { id, type: 'command_execution', command: `"C:\\Windows\\powershell.exe" -Command '${text}'`, aggregated_output: output ?? '', exit_code: done ? 0 : null, status: done ? 'completed' : 'in_progress' } }; }
  function patch(id, dir, status, file = api) { return { type: status ? 'item.completed' : 'item.started', item: { id, type: 'file_change', changes: [{ path: path.join(dir, file), kind: 'update' }], status: status ?? 'in_progress' } }; }
  const cases = [['edit read', false], ['read edit', true], ['look read edit', true], ['shell read', null], ['shell read edit', null], ['read shell', null], ['read', null], ['wpf read', null], ['edit', false], ['look', false], ['read shell edit', true], ['edit shell read', false], ['together', false, 'claude'], ['fail edit', false, 'claude'], ['fail edit read', false, 'claude'], ['refused read edit', true, 'claude'],
    ['r( )r p( )p', true, 'codex'], ['p( )p r( )r', false, 'codex'], ['r( p( )r )p', false, 'codex'], ['p( r( )r )p', false, 'codex'], ['r( p( )p )r', false, 'codex'], ['p( r( )r failed)p edit', true, 'codex'],
    ['s( r( )r )s edit', null, 'codex'], ['r( )r s( )s edit', true, 'codex'], ['r( )r )p', null, 'codex'], [')p r( )r', false, 'codex'], ['r( )r )s edit', null, 'codex'], ['p( r( )r', null, 'codex'], ['p( r( )r edit', null, 'codex'], [')r edit', true, 'codex']];
  try {
    const jobs = cases.flatMap(([plan, expected, only]) => Object.keys(steps).filter(h => !only || h === only).map(host => ({ plan, expected, host }))).map((j, i) => ({ id: 'x' + (i + 1), task: 'usecase', ...j }));
    for (const d of ['logs', 'base', 'klynt/' + path.dirname(name)]) fs.mkdirSync(path.join(root, d), { recursive: true });
    fs.writeFileSync(path.join(root, 'klynt', name), body); fs.writeFileSync(path.join(root, 'mapping.json'), JSON.stringify(jobs));
    for (const j of jobs) fs.writeFileSync(path.join(root, 'logs', j.id + '.jsonl'), j.plan.split(' ').flatMap((s, i) => steps[j.host][s]('t' + i, path.join(root, j.id))).map(e => JSON.stringify(e)).join('\n'));
    const read = spawnSync(process.execPath, [path.join(__dirname, 'grade.js'), '--log', root], { encoding: 'utf8', maxBuffer: 1e8 }).stdout.trim().split('\n').map(l => JSON.parse(l));
    const wrong = jobs.filter((j, i) => read[i].apiDocBeforeEdit !== j.expected).map(j => `${j.host}, ${j.plan}: expected ${j.expected}, got ${read[jobs.indexOf(j)].apiDocBeforeEdit}`);
    assert.strictEqual(wrong.length, 0, '\n' + wrong.join('\n'));
    // A run that stops at its first file (run.js). Each word is one message; "+" joins calls of one message. The stopped call is marked "!": it still ran, and its text is in the log.
    const plans = [['guide write look!', true], ['guide write+write!', true], ['look guide shell guide!', true], ['write guide!', false], ['shell guide!', false], ['guide+write look!', false], ['look write+guide!', false], ['missing write guide!', false], ['guide look', false], ['guide!', false]];
    for (const [plan, expected] of plans) {
      let n = 0, stopped; const events = plan.split(' ').flatMap((message, m) => { const parts = message.split('+').map(w => { const id = 'c' + n++, name = w.replace('!', ''); if (w.endsWith('!')) stopped = id; return { id, name }; });
        return [...parts.map(({ id, name }) => ({ type: 'assistant', message: { id: 'm' + m, content: [{ type: 'tool_use', id, name: { write: 'Write', shell: 'Bash' }[name] ?? 'Read', input: { file_path: name === 'guide' || name === 'missing' ? 'guide.md' : 'other' } }] } })), ...parts.map(({ id, name }) => back(id, name === 'guide' ? 'THE GUIDE' : 'x', name === 'missing'))]; });
      assert.strictEqual(readBeforeFirstFile(events, stopped, (call, text) => /guide\.md/.test(call.input.file_path) && text.includes('THE GUIDE')), expected, 'first file: ' + plan);
    }
    console.log(`order checks passed, ${jobs.length} transcripts, ${plans.length} that stop at the first file`);
  } finally { fs.rmSync(root, { recursive: true, force: true }); }
}
