#!/usr/bin/env node
// The `klynt` command when Klynt is installed with npm: runs klynt.ps1.
// RemoteSigned applies to this run only; a fresh Windows blocks every .ps1 by default.
const { spawnSync } = require('child_process');
const script = require('path').join(__dirname, 'klynt.ps1');
const run = spawnSync('powershell.exe',
  ['-NoLogo', '-NoProfile', '-ExecutionPolicy', 'RemoteSigned', '-File', script, ...process.argv.slice(2)],
  { stdio: 'inherit' });
if (run.error) console.error(run.error.message);
process.exit(run.status ?? 1);
