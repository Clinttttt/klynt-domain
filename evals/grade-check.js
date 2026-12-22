// Does grade.js keep every grade, grade an incomplete test run once more, never a completed one, and run no agent's code when it cannot run closed?
// The real grader on throwaway folders, with a fake `dotnet test` that reports planned results. No Docker, no build.
// Usage: node evals/grade-check.js   Test-KlyntEvals.ps1 calls it.
const cp = require('child_process'), fs = require('fs'), path = require('path');

if (require.main !== module) {   // loaded into grade.js before it starts
  const real = { ...cp }, plan = path.join(process.env.GRADE_CHECK, 'plan.json');
  cp.spawnSync = (exe, args, o) => ['docker', 'tasklist'].includes(exe) ? { status: 0, stdout: args[0] === 'ps' && fs.existsSync(path.join(process.env.GRADE_CHECK, 'database')) ? 'other-db|postgres:17|0.0.0.0:5433->5432/tcp|' : '' } : exe === 'fake-codex' ? { status: 1, stdout: '', stderr: '' } : real.spawnSync(exe, args, o);
  cp.spawn = (exe, args, o) => {
    if (exe === 'fake-codex') return real.spawn(process.execPath, ['-e', 'process.exit(1)'], { ...o, cwd: undefined });   // a sandbox that does not start
    if (exe !== 'dotnet') return real.spawn(exe, args, o);
    const steps = JSON.parse(fs.readFileSync(plan, 'utf8')), outcome = steps.shift(), dir = args[args.indexOf('--results-directory') + 1]; fs.writeFileSync(plan, JSON.stringify(steps));
    if (outcome !== 'none') { fs.mkdirSync(dir, { recursive: true }); fs.writeFileSync(path.join(dir, 'a.trx'), `<UnitTest storage="c:\\shop.desktop.tests.dll" /><UnitTestResult testName="Shop.Desktop.Tests.OldTests.Works" outcome="${outcome}" />`); }
    return real.spawn(process.execPath, ['-e', outcome === 'Passed' ? '' : 'console.log("x.cs: error CS0001: planted ["); process.exit(1)'], { ...o, cwd: undefined });
  };
} else {
  const assert = require('assert'), os = require('os'), root = fs.mkdtempSync(path.join(os.tmpdir(), 'klynt-grade-')), tests = 'tests/Shop.Desktop.Tests/'; let n = 0;
  const put = (f, text) => { fs.mkdirSync(path.dirname(f), { recursive: true }); fs.writeFileSync(f, text); };
  function folder(accept) {
    const work = path.join(root, 'g' + ++n);
    for (const d of ['base', 'x1']) { put(path.join(work, d, tests, 'Shop.Desktop.Tests.csproj'), ''); put(path.join(work, d, tests, 'OldTests.cs'), 'class OldTests\n{\n    [Fact]\n    public void Works() { }\n}\n'); }
    put(path.join(work, 'mapping.json'), '[{"id":"x1","task":"desktop-mixed"}]'); put(path.join(work, 'logs/x1.jsonl'), '');
    if (accept) put(path.join(work, 'accept.json'), '{"delivery":"none","owner":null}');
    return work;
  }
  const start = (work, plan, ...options) => { put(path.join(work, 'plan.json'), JSON.stringify(plan)); return cp.spawnSync(process.execPath, ['--require', __filename, path.join(__dirname, 'grade.js'), work, '1', ...options], { encoding: 'utf8', env: { ...process.env, GRADE_CHECK: work, CODEX_EXE: 'fake-codex' } }); };
  function grade(work, plan) {   // the grades, and how many planned test runs were left unused
    const r = start(work, plan, '--open');
    assert.strictEqual(r.status, 0, r.stdout + r.stderr);
    return { grade: JSON.parse(fs.readFileSync(path.join(work, 'grades.json'), 'utf8'))[0], left: JSON.parse(fs.readFileSync(path.join(work, 'plan.json'), 'utf8')).length, out: r.stdout };
  }
  try {
    let r = grade(folder(true), ['none', 'Passed', 'Passed']);
    assert(r.left === 1 && r.grade.tests.complete && r.grade.firstGrade?.tests.complete === false, 'an incomplete run is graded once more, and both grades are kept'); assert.match(r.out, /second grade; the first was incomplete: error CS0001: planted/, 'and the report says so');
    r = grade(folder(true), ['none', 'none', 'Passed']);
    assert(r.left === 1 && !r.grade.tests.complete && r.grade.firstGrade && r.grade.acceptance.failed.includes('complete test run'), 'a second incomplete run fails, without a third');
    const work = folder(true); r = grade(work, ['Failed', 'Passed']);
    assert(r.left === 1 && !r.grade.firstGrade && r.grade.acceptance.failed.includes('own tests'), 'a completed failing grade stands');
    grade(work, ['Passed']); const kept = fs.readdirSync(work).filter(f => /^grades\.\d{14}\.json$/.test(f));
    assert(kept.length === 1 && JSON.parse(fs.readFileSync(path.join(work, kept[0]), 'utf8'))[0].tests.own.failed.length === 1, 'grading again keeps the earlier grade in its own file');
    r = grade(folder(false), ['none', 'Passed']);
    assert(r.left === 1 && !r.grade.firstGrade && !r.grade.acceptance, 'folders of earlier experiments are graded once, as before');
    for (const [why, options, database] of [['the tests would not run closed', [], false], ['Stop these first', ['--open'], true]]) {
      const work = folder(true); if (database) put(path.join(work, 'database'), '');
      const r = start(work, ['Passed'], ...options);
      assert(r.status === 1 && r.stderr.includes(why) && !fs.existsSync(path.join(work, 'grades.json')) && JSON.parse(fs.readFileSync(path.join(work, 'plan.json'), 'utf8')).length === 1, `nothing runs and nothing is graded: ${why}\n${r.stdout}${r.stderr}`);
    }
    console.log('grade checks passed');
  } finally { fs.rmSync(root, { recursive: true, force: true }); }
}
