# Proves that the starter's build checks work: a new project builds clean, and the build refuses every mistake planted below.
# Then it runs dev.ps1 and deploy.ps1. Needs the .NET 10 SDK; both scripts also need Docker and dotnet-ef. Exit code 0 means every check that ran passed.
$ErrorActionPreference = 'Stop'
$root = Join-Path ([IO.Path]::GetTempPath()) ('klynt-starter-' + [guid]::NewGuid().ToString('N'))
$plain = "$root-plain"   # made without -Delivery

# Each comment names the error the build must report on that line. To add a mistake, add a line.
$mistakes = @'
namespace Todo.Api   // IDE0161 old namespace style
{
    using System.Text;   // IDE0065 using inside a namespace
    using Microsoft.EntityFrameworkCore;   // IDE0065 using inside a namespace

    public class Mistakes
    {
        public async Task NotAwaited() { Task.Run(() => 1); await Task.Yield(); }   // CS4014 call not awaited
        public async void Fire() => await Task.Yield();   // VSTHRD100 async void
        public void Block() => Task.Delay(1).Wait();   // VSTHRD002 .Wait() blocks the thread
        public int Read() => Task.FromResult(1).Result;   // VSTHRD002 .Result blocks the thread
        public Task Ignore(CancellationToken ct) => Task.Delay(1);   // CA2016 CancellationToken not passed on
        public DateTime Today() => DateTime.Now;   // RS0030 local time
        public bool Search(string name, string term) => EF.Functions.ILike(name, $"%{term}%");   // RS0030 LIKE pattern without an escape character
    }
}
'@ -replace "`r", ''

function Build { $ErrorActionPreference = 'Continue'; & dotnet build (Join-Path $root 'Todo.Api.slnx') --nologo }
function Test-Docker { $ErrorActionPreference = 'Continue'; docker info *> $null; $LASTEXITCODE -eq 0 }
$dev = Join-Path $root 'dev.ps1'
$failed = 0
function Check([string]$name, [bool]$ok, $output) {
    if ($ok) { Write-Output "PASS: $name" } else { Write-Output "FAIL: $name"; $output | Write-Output; $script:failed++ }
}
try {
    & (Join-Path $PSScriptRoot '..\starter\New-KlyntApi.ps1') -Name Todo.Api -Path $root -Delivery | Out-Null
    & (Join-Path $PSScriptRoot '..\starter\New-KlyntApi.ps1') -Name Todo.Api -Path $plain | Out-Null
    $extras = '.github', 'deploy.ps1', 'compose.yaml', 'tests\load'
    Check 'without -Delivery: no CI, Dependabot, deploy or load test' (-not ($extras | Where-Object { Test-Path -LiteralPath (Join-Path $plain $_) })) $extras
    $note = Get-Content -Raw (Join-Path $plain '.klynt\verification.md')
    Check 'without -Delivery: the verification note names none of them' ($note -notmatch 'deploy|CI runs' -and $note -match '## Waits for the owner') $note
    Check 'with -Delivery: all of them, and the note explains them' (-not ($extras | Where-Object { -not (Test-Path -LiteralPath (Join-Path $root $_)) }) -and (Get-Content -Raw (Join-Path $root '.klynt\verification.md')) -match '## Deploy and load') $extras
    $output = Build
    Check 'a new project builds clean' ($LASTEXITCODE -eq 0) ($output | Select-String ': error ')
    $gate = Get-Content -Raw (Join-Path $root '.claude\settings.json') | ConvertFrom-Json
    Check 'the owner gate names this project''s paths' ($gate.permissions.ask -contains 'Edit(/src/Todo.Api/Infrastructure/Persistence/Migrations/**)') $gate

    [IO.File]::WriteAllText((Join-Path $root 'src\Todo.Api\Mistakes.cs'), $mistakes)
    $errors = Build | Select-String 'Mistakes\.cs\((\d+),\d+\): error (\w+)' | ForEach-Object { $_.Matches[0].Groups[1].Value + ' ' + $_.Matches[0].Groups[2].Value }
    $number = 0
    foreach ($line in $mistakes -split "`n") {
        $number++
        if ($line -match '// (\w+\d+) (.+)$') { Check "refused: $($Matches[2])" ($errors -contains "$number $($Matches[1])") }
    }

    Remove-Item -LiteralPath (Join-Path $root 'src\Todo.Api\Mistakes.cs')
    if (Test-Docker) {
        $output = & $dev start
        Check 'dev.ps1 starts the API' ($LASTEXITCODE -eq 0) $output
        $output = & $dev send user POST api/orders '{"reference":"A-1","quantity":2}'
        Check 'dev.ps1 sends a signed-in request and shows its SQL' ("$output" -match '^HTTP/\S+ 201' -and "$output" -match 'INSERT INTO orders') $output
        $output = & $dev sql 'SELECT reference FROM orders'
        Check 'dev.ps1 reads the database' ("$output" -match 'A-1') $output
        $output = & (Join-Path $root 'deploy.ps1') deploy
        Check 'deploy.ps1 deploys and passes its smoke test' ($LASTEXITCODE -eq 0) $output
    } else { Write-Output 'NOT RUN: dev.ps1 (Docker is off)' }
} finally {
    if (Test-Path -LiteralPath $dev) { & $dev stop }
    if (Test-Path -LiteralPath (Join-Path $root '.deploy')) {   # its containers, volumes and image
        $ErrorActionPreference = 'Continue'   # docker reports progress on stderr
        $env:DB_PASSWORD = 'unused'; docker compose -f (Join-Path $root 'compose.yaml') down -v *> $null
        docker images todo.api -q | ForEach-Object { docker rmi -f $_ *> $null }
    }
    foreach ($folder in $root, $plain) { if (Test-Path -LiteralPath $folder) { Remove-Item -LiteralPath $folder -Recurse -Force } }
}
Write-Output $(if ($failed) { "SUMMARY: $failed failed" } else { 'SUMMARY: all passed' })
exit [int]($failed -gt 0)
