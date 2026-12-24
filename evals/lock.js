// Keeps an evaluated agent inside its own folder. Claude Code runs this before every tool call; exit 2 refuses the call.
// Usage: node lock.js <run folder> [folder it may also read]. It stops accidents; it is not a sandbox against hostile code.
const fs = require('fs'), path = require('path');
const refuse = why => { process.stderr.write(`Refused: ${why}. Work only inside the current folder.`); process.exit(2); };
try {
  const norm = p => p.replace(/\\/g, '/').replace(/^\/([a-z])\//i, '$1:/').replace(/\/+$/, '').toLowerCase();
  const [root, readable] = process.argv.slice(2).map(p => norm(path.resolve(p)));
  const inside = (p, dir) => dir && (norm(p) === dir || norm(p).startsWith(dir + '/'));
  const { tool_name: tool, tool_input: input } = JSON.parse(fs.readFileSync(0, 'utf8').replace(/^\uFEFF/, ''));   // Windows PowerShell puts a byte-order mark first when its console uses UTF-8, as in CI
  const resolve = p => path.resolve(root, p.replace(/^\/([a-z])(?=\/|$)/i, '$1:'));

  if (tool === 'Bash') {
    // dev.ps1 and test-before.ps1 are the project's own scripts: they touch only its own database, API and a temporary git worktree.
    const cmd = input.command.replace(/\bpowershell(?:\.exe)?(?:\s+-(?:NoProfile|NoLogo|NonInteractive|ExecutionPolicy\s+\w+))*\s+-File\s+(["']?)(?:\.[\\/])?(dev|test-before)\.ps1\1(?=[\s;&|)]|$)/gi, '$2.ps1')
      // The Klynt starter writes only into the folder given by -Path, which the path check below keeps inside the run.
      // Both ways agents call it: -File <path>, and -Command "& '<path>' ..." as Klynt's docs write it (PowerShell or pwsh, any common flags).
      .replace(new RegExp('\\b(?:powershell|pwsh)(?:\\.exe)?(?:\\s+-(?:NoProfile|NoLogo|NonInteractive|ExecutionPolicy\\s+\\w+))*\\s+(?:-File\\s+|-(?:Command|c)\\s+["\']?&\\s*)["\']?' + (readable || '\\0').split('/').map((s, i) => i === 0 && /^[a-z]:$/.test(s) ? `(?:${s}|/${s[0]})` : s.replace(/[.*+?^${}()|[\]\\]/g, '\\$&')).join('[\\\\/]+') + '[\\\\/]+starter[\\\\/]+New-KlyntApi\\.ps1["\']?', 'gi'), 'new-klynt-api');   // only the starter in the read-only Klynt folder
    if (/(^|[\s"'=(:\/\\])\.\.([\/\\\s"';)]|$)/m.test(cmd)) refuse('".." leaves the folder');
    if (/(^|[\s"'=(])~|\$\{?(HOME|USERPROFILE|APPDATA|LOCALAPPDATA|OLDPWD)\b|%(?!KLYNT_ROOT%)\w+%|\bcd\s*(-|$|[;&|])/im.test(cmd)) refuse('home-folder shortcut');
    if (/\b(powershell|pwsh|cmd)(\.exe)?\b|user-secrets|\bdatabase\s+(update|drop)\b|\btool\s+install\b|\bdocker\s+(exec|rm|stop|kill|compose|volume|system|run)\b|\bgit\s+(push|remote)\b/i.test(cmd)) refuse('that command reaches outside the folder');
    if (/\b(psql|pg_dump|pg_restore|createdb|dropdb|sqlcmd)\b|\bdocker\s+(?!(ps|info|version)\b)[a-z]|(:|\bport\s*=\s*)(543\d|1433|3306|27017)\b/i.test(cmd)) refuse('databases on this computer belong to other projects; the tests start their own');
    for (const m of cmd.matchAll(/(?<![\w.])(?:[a-z]:[\\/]|\/[a-z](?=\/|\s|["';&|)]|$))/gi)) {
      const rest = norm(cmd.slice(m.index).replace(/\\\\/g, '\\').replace(/^\/([a-z])$/i, '/$1/'));
      const ok = dir => dir && rest.startsWith(dir) && /^($|[\/\s"';&|)}])/.test(rest.slice(dir.length));
      const writes = /[^\d&]>|\b(rm|mv|cp|tee|sed\s+-i|touch|mkdir|ln)\b/.test(cmd.replace(/[12&]?>+\s*(&[12]|\/dev\/null)/g, ''));
      if (!ok(root) && !(!writes && (ok(readable) || /^[^"'\n]*\/temp\/claude\/[^\/"']+\/[^\/"']+\/tasks\/\w+\.output/.test(rest)))) refuse('path outside the folder');
    }
  } else if (['Read', 'Glob', 'Grep', 'Edit', 'Write', 'NotebookEdit'].includes(tool)) {
    const reading = ['Read', 'Glob', 'Grep'].includes(tool);
    for (const p of [input.file_path, input.notebook_path, input.path, tool === 'Glob' ? input.pattern : null].filter(Boolean)) {
      const full = resolve(p);
      if (!inside(full, root) && !(reading && inside(full, readable)) && !(tool === 'Read' && /\/temp\/claude\/[^/]+\/[^/]+\/tasks\/[^/]+\.output$/.test(norm(full)))) refuse('path outside the folder');
    }
  } else if (!['Skill', 'TaskOutput', 'TaskStop', 'TodoWrite'].includes(tool)) refuse(`the ${tool} tool is off`);
} catch (e) { refuse('the lock could not check this call: ' + e.message); }
