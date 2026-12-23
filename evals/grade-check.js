// Does grade.js keep every grade, grade an incomplete test run once more, never a completed one, judge only a finished attempt on the declared test projects,
// and run no agent's code when it cannot run closed?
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
    if (outcome !== 'none') for (const [app, result] of [['Api', 'Passed'], ['Desktop', outcome]]) { fs.mkdirSync(dir, { recursive: true }); fs.writeFileSync(path.join(dir, app + '.trx'), `<UnitTest storage="c:\\shop.${app}.tests.dll" /><UnitTestResult testName="Shop.${app}.Tests.OldTests.Works" outcome="${result}" />`); }
    return real.spawn(process.execPath, ['-e', outcome === 'Passed' ? '' : 'console.log("x.cs: error CS0001: planted ["); process.exit(1)'], { ...o, cwd: undefined });
  };
} else {
  const assert = require('assert'), os = require('os'), root = fs.mkdtempSync(path.join(os.tmpdir(), 'klynt-grade-')), wpf = 'tests/Shop.Desktop.Tests/', ended = '{"type":"result","result":"done","usage":{},"total_cost_usd":0.3}'; let n = 0;
  const put = (f, text) => { fs.mkdirSync(path.dirname(f), { recursive: true }); fs.writeFileSync(f, text); };
  function folder(accept) {
    const work = path.join(root, 'g' + ++n);
    for (const d of ['base', 'x1']) for (const app of ['Api', 'Desktop']) { put(path.join(work, d, `src/Shop.${app}/Shop.${app}.csproj`), ''); put(path.join(work, d, `tests/Shop.${app}.Tests/Shop.${app}.Tests.csproj`), ''); put(path.join(work, d, `tests/Shop.${app}.Tests/OldTests.cs`), 'class OldTests\n{\n    [Fact]\n    public void Works() { }\n}\n'); }
    put(path.join(work, 'mapping.json'), '[{"id":"x1","task":"desktop-mixed"}]'); put(path.join(work, 'logs/x1.jsonl'), accept ? ended : '');
    if (accept) { put(path.join(work, 'accept.json'), '{"delivery":"none","owner":null}'); put(path.join(work, 'logs/x1.done'), '{"cost":0.3}'); }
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
    // One change to a good folder, then: nothing runs, and the reason is on record instead of a verdict.
    const task = work => put(path.join(work, 'mapping.json'), '[{"id":"x1","task":"usecase"}]'), rm = f => fs.rmSync(f, { recursive: true });
    for (const [why, change, reason] of [
      ['the run lost its WPF tests', at => rm(at('x1/' + wpf)), /the graded copy lacks tests\/Shop\.Desktop\.Tests/], ['an API run lost them', at => { task(at('.')); rm(at('x1/' + wpf)); }, /the graded copy lacks tests\/Shop\.Desktop\.Tests/],
      ['a new test project', at => put(at('x1/tests/New.Tests/New.Tests.csproj'), ''), /another test project, tests\/New\.Tests/], ['one whose folder has another name', at => put(at('x1/tests/extra/Invoice.Tests.csproj'), ''), /another test project, tests\/extra/],
      ['one outside tests/', at => put(at('x1/src/Invoice/Invoice.csproj'), '<PackageReference Include="Microsoft.NET.Test.Sdk" />'), /another test project, src\/Invoice/], ['a second project file beside the first', at => put(at('x1/' + wpf + 'Second.csproj'), ''), /another test project, .*Second/],
      ['a stopped attempt with a partial transcript', at => { fs.renameSync(at('logs/x1.done'), at('logs/x1.stopped-1')); put(at('logs/x1.jsonl'), '{"type":"system"}'); }, /no finished attempt.*1 interrupted/], ['an attempt that still runs', at => fs.renameSync(at('logs/x1.done'), at('logs/x1.started')), /no finished attempt/],
      ['a job that never ran', at => { rm(at('logs/x1.done')); rm(at('logs/x1.jsonl')); }, /no finished attempt/], ['a transcript without an end', at => put(at('logs/x1.jsonl'), '{"type":"system"}'), /transcript .*no end/], ['no transcript', at => rm(at('logs/x1.jsonl')), /transcript .*no end/],
      ['a session the service ended', at => put(at('logs/x1.jsonl'), '{"type":"result","is_error":true,"result":"Not logged in"}'), /the service ended/], ['the transcript of the other host', at => put(at('logs/x1.jsonl'), '{"type":"turn.completed","usage":{"input_tokens":1,"output_tokens":1}}'), /transcript .*no end/],
    ]) {
      const work = folder(true); change(f => path.join(work, f)); const r = start(work, ['Passed'], '--open'), g = fs.existsSync(path.join(work, 'grades.json')) ? JSON.parse(fs.readFileSync(path.join(work, 'grades.json'), 'utf8'))[0] : {};
      assert(r.status === 1 && reason.test(g?.notGraded) && !g.acceptance && JSON.parse(fs.readFileSync(path.join(work, 'plan.json'), 'utf8')).length === 1, `${why}: not graded, with the reason\n${r.stdout}${r.stderr}`);
    }
    for (const [why, change] of [['no test project at all', at => rm(at('base/tests'))], ['no WPF tests', at => rm(at('base/' + wpf))], ['one too many', at => put(at('base/tests/New.Tests/New.Tests.csproj'), '')]]) {
      const work = folder(true); put(path.join(work, 'database'), ''); change(f => path.join(work, f)); const r = start(work, ['Passed']);
      assert(r.status === 1 && /Nothing was graded.*the fixture/.test(r.stderr) && !fs.existsSync(path.join(work, 'grades.json')) && JSON.parse(fs.readFileSync(path.join(work, 'plan.json'), 'utf8')).length === 1, `a fixture with ${why} is not graded\n${r.stdout}${r.stderr}`);
    }
    { const work = folder(true); put(path.join(work, 'logs/x1.done'), '{"cost":0,"standIn":true}'); const { grade: g, out } = grade(work, ['Passed']); assert(g.rehearsal === true && /REHEARSAL/.test(out), 'a rehearsal is graded and named as one'); }
    { const work = folder(true); put(path.join(work, 'logs/x1.jsonl'), '{"type":"system"}'); put(path.join(work, 'logs/x1.done'), '{"cost":0.3,"timedOut":true}'); assert.strictEqual(grade(work, ['Passed']).grade.notGraded, undefined, 'a run stopped at its time limit is over, and is graded on what it left'); }
    // The single steps follow the same rules as a whole grade.
    for (const [why, options, database, change] of [['Stop these first', ['--open'], true], ['the tests would not run closed', [], false], ['the fixture', [], true, at => rm(at('base/tests'))], ['the graded copy', [], true, at => rm(at('x1/' + wpf))]]) for (const step of ['--test', '--mutants']) {
      const work = folder(true), at = f => path.join(work, f); if (database) put(at('database'), ''); change?.(at); put(at('plan.json'), '["Passed"]');
      const r = cp.spawnSync(process.execPath, ['--require', __filename, path.join(__dirname, 'grade.js'), step, at('base'), at('x1'), ...options], { encoding: 'utf8', env: { ...process.env, GRADE_CHECK: work, CODEX_EXE: 'fake-codex' } });
      assert(r.status === 1 && r.stderr.includes(why) && JSON.parse(fs.readFileSync(at('plan.json'), 'utf8')).length === 1, `${step} runs nothing: ${why}\n${r.stdout}${r.stderr}`);
    }
    console.log('grade checks passed');
  } finally { fs.rmSync(root, { recursive: true, force: true }); }
}
