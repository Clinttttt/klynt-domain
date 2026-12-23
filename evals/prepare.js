// Sets up one experiment folder: a copy of Klynt for the agents to read (optionally with a variant skill), the fixture project and the job list.
// Usage: node evals/prepare.js <new work folder> --fixture <starter-api|weak-api> --jobs usecase:3,desktop:1 --accept <criteria.json> [--skill <SKILL.md>] [--file <source>=<path in the project>]... [--host codex] [--stop first-file]
// --stop first-file: each run ends at the first file it writes. Enough to see whether a guide arrived in time, at a fraction of the cost.
// A file's default Klynt path is replaced by this folder's Klynt copy. --accept: what the block must deliver, or "none" for a control, and the owner's instructions.
// run.js starts no model without it, and grade.js judges the runs by it (accept.js). candidates/delivery/accept-control.json is the control.
// The copy leaves out evals/, so no agent can read the hidden tests or the reference solutions.
const fs = require('fs'), path = require('path');
const { build } = require('./fixtures');
const tasks = require('./tasks.json'), klyntRoot = path.resolve(__dirname, '..');

const args = process.argv.slice(2), work = path.resolve(args[0] || ''), opt = { file: [] };
for (let i = 1; i < args.length; i += 2) {
  const key = args[i].replace(/^--/, '');
  if (key === 'file') opt.file.push(args[i + 1]); else opt[key] = args[i + 1];
}
if (!args[0] || !opt.fixture || !opt.jobs || !opt.accept) {
  console.error('Usage: node evals/prepare.js <new work folder> --fixture <starter-api|weak-api> --jobs usecase:3,desktop:1 --accept <criteria.json> [--skill <SKILL.md>] [--file <source>=<path in the project>]');
  process.exit(1);
}
if (fs.existsSync(work)) throw new Error(work + ' already exists');
if (new RegExp('^' + process.env.USERPROFILE.replace(/\\/g, '\\\\'), 'i').test(work)) throw new Error('Choose a work folder outside ' + process.env.USERPROFILE);
if (opt.stop && (opt.stop !== 'first-file' || opt.host)) throw new Error('--stop takes first-file, for Claude Code only');
const jobs = [];
for (const spec of opt.jobs.split(',')) {
  const [task, count] = spec.split(':');
  if (!tasks[task]) throw new Error('Unknown task: ' + task);
  for (let r = 0; r < (+count || 1); r++) jobs.push({ id: 'x' + (jobs.length + 1), task, ...(opt.host ? { host: opt.host } : {}), ...(opt.stop ? { stop: opt.stop } : {}) });
}

const klynt = path.join(work, 'klynt');
fs.cpSync(klyntRoot, klynt, { recursive: true, filter: f => !/[\\/](\.git|evals|_archive|\.obsidian|bin|obj|node_modules)$/.test(f) });
fs.rmSync(path.join(klynt, 'starter/dotnet-api/.claude/settings.json'));   // the owner gate: a headless run has nobody to approve its prompts
if (opt.skill) fs.copyFileSync(path.resolve(opt.skill), path.join(klynt, 'skill/engineering-judgment/SKILL.md'));
build(opt.fixture, path.join(work, 'base'));
for (const pair of opt.file) {
  const [source, target] = pair.split('=');
  fs.mkdirSync(path.dirname(path.join(work, 'base', target)), { recursive: true });   // e.g. .claude/rules/
  fs.writeFileSync(path.join(work, 'base', target), fs.readFileSync(path.resolve(source), 'utf8').replaceAll('C:\\Klynt Domain', () => klynt));
}
fs.copyFileSync(path.resolve(opt.accept), path.join(work, 'accept.json'));
fs.writeFileSync(path.join(work, 'mapping.json'), JSON.stringify(jobs, null, 2));
console.log(`Prepared ${work}: ${opt.fixture}, ${jobs.length} jobs (${opt.jobs})${opt.skill ? ', variant skill ' + opt.skill : ''}${opt.file.length ? ', files ' + opt.file.join(' ') : ''}`);
