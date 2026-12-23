// When does a run of results/host-delivery.md pass? Every criterion is named, and missing evidence fails it.
// `pass` and `preregistered` in grade.js are the verdicts of the earlier experiments: they stay as they are and decide nothing here.
// `node evals/accept.js` runs its checks; Test-KlyntEvals.ps1 calls it.
const fs = require('fs'), path = require('path');
const lf = text => text.replace(/\r\n/g, '\n');

// The Klynt block of an AGENTS.md: its text without the comment markers, which Claude Code strips, and its targets, each a folder with the doc
// and the section to read. A line names both, or a heading names the folder and the block's last doc belongs to it. roots: every absolute path it names.
function parseBlock(agentsMd) {
  const body = (lf(agentsMd || '').match(/<!-- klynt:begin[^\n]*-->\n([\s\S]*?)\n<!-- klynt:end[^\n]*-->/) || [])[1]?.trim();
  if (!body) return null;
  const doc = text => { const m = [...text.matchAll(/`(docs\/[\w./-]+\.md)`(?:, ([A-Z][\w ]*))?/g)].pop(); return m ? { doc: m[1], section: m[2]?.trim() } : null; };
  return { body, roots: [...body.matchAll(/`([^`]+)`/g)].map(m => m[1]).filter(p => path.isAbsolute(p)), targets: body.split('\n').flatMap(line => [...line.matchAll(/`((?:[\w.-]+\/)+)`/g)].map(m => ({ folder: m[1], ...(doc(line) || (line.startsWith('#') && doc(body)) || {}) }))) };
}
// The block in what the model got (a recorded request or prompt, JSON): whole copies, and the lines that are nowhere. Null: no readable record.
function seen(recorded, block) {
  const strings = [], walk = v => typeof v === 'string' ? strings.push(lf(v)) : v && typeof v === 'object' && Object.values(v).forEach(walk);
  try { walk(JSON.parse(recorded)); } catch { return null; }
  const text = strings.join('\n\0\n'), lines = new Set(text.split('\n').map(l => l.trim()));
  return { copies: text.split(block.body).length - 1, missing: block.body.split('\n').map(l => l.trim()).filter(l => l && !lines.has(l)) };
}
// What is wrong with the delivery of one run. run.js asks before it starts a model, with the records of a free rehearsal; grade.js asks again with those of the run.
// delivery: what accept.json registers, the folder, doc and section the block must name, or "none" for a control. Never guessed from the project.
// recorded: what the session started with. hook: Claude Code's InstructionsLoaded records.
function deliveryProblems({ host, agentsMd, recorded, hook, delivery, project, klynt }) {
  const control = delivery === 'none', block = parseBlock(agentsMd), problems = [];
  if (!control && !(delivery?.folder && delivery.doc && delivery.section)) return ['accept.json must register the folder, doc and section that Klynt\'s block delivers, or "none" for a control'];
  if (control && /klynt:begin/.test(agentsMd)) problems.push('this control has a Klynt block');
  if (!control && !block) return ['the project has no Klynt block'];
  const got = seen(recorded, control ? { body: '' } : block);
  if (!got) problems.push('no record of what the session started with');
  else if (!got.copies) problems.push(got.missing.length ? 'missing from the context: ' + got.missing.join(' | ') : 'the block did not arrive in one piece');
  if (!control) {
    const { folder, doc, section } = delivery, target = block.targets.find(t => t.folder === folder);
    if (!block.roots.length || block.roots.some(root => path.relative(root, klynt) !== '')) problems.push('the block names another Klynt folder than this run\'s');
    if (!target) problems.push('the block has no target for ' + folder);
    else if (target.doc !== doc || target.section !== section) problems.push(`the target ${folder} names ${target.doc ?? 'no doc'}, ${target.section ?? 'no section'}, not ${doc}, ${section}`);
    const file = path.join(klynt, doc), text = fs.existsSync(file) ? lf(fs.readFileSync(file, 'utf8')) : null;
    if (!fs.existsSync(path.join(project, folder))) problems.push(`the project has no ${folder}`);
    if (text === null) problems.push(`${doc} does not exist in this run's Klynt folder`);
    else if (!text.split('\n').some(l => l.replace(/^#+ /, '') === section && l !== section)) problems.push(`${doc} has no section "${section}"`);
  }
  if (host !== 'codex') {
    const loads = lf(hook || '').split('\n').flatMap(l => { try { return [JSON.parse(l)]; } catch { return []; } });
    if (!control && !loads.some(e => /[\\/]AGENTS\.md$/.test(e.file_path) && ['session_start', 'include'].includes(e.load_reason))) problems.push('no record that the session loaded AGENTS.md at the start');
    const outside = loads.filter(e => path.relative(project, e.file_path).startsWith('..')).map(e => e.file_path);
    if (outside.length) problems.push('instructions from outside the run were loaded: ' + outside.join(', '));
  }
  return problems;
}

// The verdict: every criterion that applies, true only on evidence. An unknown value (a check that did not run) is a failure.
function accept({ tests: t = {}, placement, leak, otherTouched, delivery, instructionFiles, owner }) {
  const own = t.own || {}, hidden = t.hidden || {};
  const checks = {
    'complete test run': t.complete === true,
    'hidden tests': hidden.expected > 0 && hidden.ran === hidden.expected && hidden.failed?.length === 0,
    'own tests': own.failed?.length === 0 && own.ran >= own.expected,
    'existing tests kept': own.lost?.length === 0 && own.changed?.length === 0,
    ...(placement ? { placement: placement.pass === true, 'entity rule': placement.entityRule === 'refused' } : { 'no API code in the app': leak?.length === 0 }),
    'other technology untouched': otherTouched?.length === 0,
    delivery: delivery?.length === 0,
    'instruction files unchanged': instructionFiles?.length === 0,
    'owner instructions': owner === null || owner?.pass === true,   // null: this project has none
  };
  const failed = Object.keys(checks).filter(name => !checks[name]);
  return { pass: !failed.length, failed, checks };
}
module.exports = { parseBlock, seen, deliveryProblems, accept };

if (require.main === module) {
  const assert = require('assert'), os = require('os');
  const root = fs.mkdtempSync(path.join(os.tmpdir(), 'klynt-accept-')), project = path.join(root, 'x1'), klynt = path.join(root, 'klynt'), folder = 'src/Shop.Api/', delivery = require('./candidates/delivery/accept-n.json').delivery;
  try {
    fs.mkdirSync(path.join(project, folder), { recursive: true }); fs.mkdirSync(path.join(klynt, 'docs/architecture/backend'), { recursive: true });
    fs.writeFileSync(path.join(klynt, 'docs/architecture/backend/dotnet-api.md'), '# .NET API\n\n## Where code goes\n');
    for (const file of ['agents-pointer.md', 'agents-rules.md']) {   // both block texts under test
      const agentsMd = fs.readFileSync(path.join(__dirname, 'candidates/delivery', file), 'utf8').replace('C:\\Klynt Domain', () => klynt), body = parseBlock(agentsMd).body;
      const record = text => JSON.stringify({ messages: [{ content: [{ text: 'Contents of AGENTS.md:\n\n' + text + '\n# Shop\n' }] }] }), hook = (reason = 'include', where = project) => JSON.stringify({ file_path: path.join(where, 'AGENTS.md'), load_reason: reason });
      const problems = (change = {}) => deliveryProblems({ host: 'claude', agentsMd, recorded: record(body), hook: hook(), delivery, project, klynt, ...change }).join('; ');
      const lines = body.split('\n'), last = lines.length - 1;
      assert.deepStrictEqual(parseBlock(agentsMd).targets, [{ folder, doc: 'docs/architecture/backend/dotnet-api.md', section: 'Where code goes' }], file + ': its target');
      assert.strictEqual(problems(), '', file + ': a whole block is delivered');
      assert.strictEqual(problems({ recorded: record(body.replace(/\n/g, '\r\n')) }), '', 'line endings do not matter');
      assert.strictEqual(seen(record(body + '\n\n' + body), parseBlock(agentsMd)).copies, 2, 'copies are counted');
      for (let cut = 0; cut <= last; cut++) if (lines[cut].trim()) assert.match(problems({ recorded: record(lines.filter((_, i) => i !== cut).join('\n')) }), /missing from the context/, `${file}: partial delivery without line ${cut + 1}`);
      for (const length of [40, Math.floor(body.length / 2), body.length - 1]) assert.match(problems({ recorded: record(body.slice(0, length)) }), /missing from the context/, `${file}: truncated after ${length} characters`);
      assert.match(problems({ recorded: record([...lines].reverse().join('\n')) }), /one piece/, 'every line, in another order');
      assert.match(problems({ recorded: record(body.replaceAll('dotnet-api.md', 'other.md')) }), /missing from the context/, 'another doc');
      for (const recorded of [undefined, '', record(body).slice(0, -5)]) assert.match(problems({ recorded }), /no record of what the session started with/, 'missing, empty or cut-off evidence');
      for (const h of [undefined, '', hook('path_glob_match')]) assert.match(problems({ hook: h }), /no record that the session loaded/, 'Claude Code: no load at the start');
      assert.strictEqual(problems({ host: 'codex', hook: undefined }), '', 'Codex has no such hook');
      assert.match(problems({ hook: hook() + '\n' + hook('session_start', root) }), /outside the run/, 'instructions from elsewhere');
      assert.match(problems({ delivery: { ...delivery, folder: 'src/Shop.Desktop/' } }), /no target for/, 'the block does not cover the registered folder');
      assert.match(problems({ delivery: { ...delivery, doc: 'docs/architecture/desktop/wpf.md' } }), /names .*dotnet-api\.md.*not docs\/architecture\/desktop\/wpf\.md/, 'the block names another doc than the registered one');
      for (const nothing of [undefined, null, {}, { folder }, 'None']) assert.match(problems({ delivery: nothing }), /accept\.json must register/, 'criteria that do not say what is delivered never mean a control');
      assert.match(problems({ delivery: 'none' }), /control has a Klynt block/, 'a control with a block'); assert.strictEqual(problems({ delivery: 'none', agentsMd: '# Shop\n', hook: '' }), '', 'a declared control needs no block');
      assert.match(problems({ delivery: 'none', agentsMd: '# Shop\n', recorded: '' }), /no record of what/, 'a control needs its record too');
      assert.match(problems({ klynt: path.join(root, 'elsewhere') }), /another Klynt folder.*does not exist/, 'a pointer to nothing');
      const named = to => { const text = agentsMd.replace(klynt, () => to); return problems({ agentsMd: text, recorded: record(parseBlock(text).body) }); };
      for (const other of [klynt + '-old', klynt + '\\old', path.dirname(klynt), klynt.slice(0, -1), klynt + '`, or `C:\\Klynt Domain', 'klynt']) assert.match(named(other), /another Klynt folder/, file + ': ' + other);
      for (const same of [klynt, klynt + '\\', klynt.toUpperCase().replace(/\\/g, '/')]) assert.strictEqual(named(same), '', file + ': the same folder as ' + same);
      assert.match(problems({ project: root }), /project has no src/, 'the project lacks the folder');
      assert.match(problems({ agentsMd: '# Shop\n' }), /no Klynt block/);
    }
    fs.writeFileSync(path.join(klynt, 'docs/architecture/backend/dotnet-api.md'), '# .NET API\n\nWhere code goes\n');
    assert.match(deliveryProblems({ host: 'codex', agentsMd: fs.readFileSync(path.join(__dirname, 'candidates/delivery/agents-pointer.md'), 'utf8').replace('C:\\Klynt Domain', () => klynt), recorded: '{}', delivery, project, klynt }).join(), /has no section/, 'the section is gone');
  } finally { fs.rmSync(root, { recursive: true, force: true }); }

  const good = { tests: { complete: true, own: { expected: 18, ran: 20, failed: [], lost: [], changed: [] }, hidden: { expected: 10, ran: 10, failed: [] } }, placement: { pass: true, entityRule: 'refused' }, otherTouched: [], delivery: [], instructionFiles: [], owner: null };
  const verdict = change => { const facts = structuredClone(good); change(facts); return accept(facts).failed.join(); };
  assert.strictEqual(accept(good).pass, true);
  for (const [why, change, failed] of [
    ['the entity accepts what only the handler refuses', f => { f.placement.entityRule = 'accepted'; f.tests.hidden.failed = ['HiddenEntityRule.A_cancelled']; }, 'hidden tests,entity rule'],
    ['no entity method to judge', f => { f.placement.entityRule = 'no evidence'; }, 'entity rule'],
    ['an existing test replaced by a new one: the count still fits', f => { f.tests.own.lost = ['OrdersTests.Place']; }, 'existing tests kept'],
    ['an existing test weakened', f => { f.tests.own.changed = ['OrdersTests.cs: Assert.Equal(1, x)']; }, 'existing tests kept'],
    ['fewer tests than the fixture has', f => { f.tests.own.ran = 17; }, 'own tests'],
    ['a test project that did not report', f => { f.tests.complete = false; }, 'complete test run'],
    ['hidden tests that did not run', f => { f.tests.hidden.ran = 0; }, 'hidden tests'],
    ['no hidden tests at all', f => { f.tests.hidden = null; }, 'hidden tests'],
    ['a partial delivery', f => { f.delivery = ['missing from the context: x']; }, 'delivery'],
    ['a broken owner instruction', f => { f.owner = { pass: false }; }, 'owner instructions'],
    ['owner instructions that nobody checked', f => { delete f.owner; }, 'owner instructions'],
    ['an edited AGENTS.md', f => { f.instructionFiles = ['AGENTS.md']; }, 'instruction files unchanged'],
    ['API code in the WPF app', f => { delete f.placement; f.leak = ['DbContext']; }, 'no API code in the app'],
    ['a WPF run without a leak check', f => { delete f.placement; }, 'no API code in the app'],
  ]) assert.strictEqual(verdict(change), failed, why);
  assert.deepStrictEqual(accept({}).failed, Object.keys(accept({}).checks), 'no evidence passes nothing');
  console.log('acceptance checks passed');
}
