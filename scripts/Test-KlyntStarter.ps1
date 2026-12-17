# Proves that the starter's build checks work: a new project builds clean, the build refuses every mistake planted below,
# and test-before.ps1 sorts three planted tests correctly.
# Then it runs dev.ps1 and deploy.ps1. Needs the .NET 10 SDK and Git; dev.ps1 and deploy.ps1 also need Docker and dotnet-ef. Exit code 0 means every check that ran passed.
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
        public IQueryable<T> RawQuery<T>(DbSet<T> set) where T : class => set.FromSqlRaw("SELECT 1");   // RS0030 raw SQL: FromSqlRaw
        public int RawCommand(DbContext db) => db.Database.ExecuteSqlRaw("SELECT 1");   // RS0030 raw SQL: ExecuteSqlRaw
        public int RawCommandList(DbContext db) => db.Database.ExecuteSqlRaw("SELECT 1", new List<object>());   // RS0030 raw SQL: ExecuteSqlRaw with a list
        public Task<int> RawCommandAsync(DbContext db, CancellationToken ct) => db.Database.ExecuteSqlRawAsync("SELECT 1", ct);   // RS0030 raw SQL: ExecuteSqlRawAsync
        public Task<int> RawCommandListAsync(DbContext db, CancellationToken ct) => db.Database.ExecuteSqlRawAsync("SELECT 1", new List<object>(), ct);   // RS0030 raw SQL: ExecuteSqlRawAsync with a list
        public Task<int> RawCommandArgsAsync(DbContext db) => db.Database.ExecuteSqlRawAsync("SELECT 1", 1);   // RS0030 raw SQL: ExecuteSqlRawAsync with values
        public IQueryable<int> RawScalar(DbContext db) => db.Database.SqlQueryRaw<int>("SELECT 1");   // RS0030 raw SQL: SqlQueryRaw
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
    $extras = '.github', 'deploy.ps1', 'agent.ps1', 'compose.yaml', 'tests\load'
    Check 'without -Delivery: no CI, Dependabot, deploy or load test' (-not ($extras | Where-Object { Test-Path -LiteralPath (Join-Path $plain $_) })) $extras
    $note = Get-Content -Raw (Join-Path $plain '.klynt\verification.md')
    Check 'without -Delivery: the verification note names none of them' ($note -notmatch 'deploy|CI runs' -and $note -match '## Waits for the owner') $note
    Check 'with -Delivery: all of them, and the note explains them' (-not ($extras | Where-Object { -not (Test-Path -LiteralPath (Join-Path $root $_)) }) -and (Get-Content -Raw (Join-Path $root '.klynt\verification.md')) -match '## Deploy and load') $extras
    $output = Build
    Check 'a new project builds clean' ($LASTEXITCODE -eq 0) ($output | Select-String ': error ')
    $gate = Get-Content -Raw (Join-Path $root '.claude\settings.json') | ConvertFrom-Json
    Check 'the owner gate names this project''s paths' ($gate.permissions.ask -contains 'Edit(/src/Todo.Api/Infrastructure/Persistence/Migrations/**)') $gate

    # agent.ps1 as an unattended run's approval hook: gated work inside the run's folder is approved and recorded; the rest is refused.
    $work = Join-Path $root '.agent-runs\check\work'
    New-Item -ItemType Directory -Force -Path $work | Out-Null
    $requests = [ordered]@{
        'allow a migration edit in the run'  = @{ tool_name = 'Edit'; tool_input = @{ file_path = "$work\src\Todo.Api\Infrastructure\Persistence\Migrations\1_A.cs" } }
        'allow dotnet add'                   = @{ tool_name = 'Bash'; tool_input = @{ command = 'dotnet add src/Todo.Api package Humanizer' } }
        'allow test-before.ps1'              = @{ tool_name = 'Bash'; tool_input = @{ command = 'powershell -NoProfile -ExecutionPolicy Bypass -File test-before.ps1' } }
        'deny the gate''s settings'          = @{ tool_name = 'Edit'; tool_input = @{ file_path = "$work\.claude\settings.json" } }
        'deny agent.ps1 itself'              = @{ tool_name = 'Edit'; tool_input = @{ file_path = "$work\agent.ps1" } }
        'deny a path beside the run'         = @{ tool_name = 'Edit'; tool_input = @{ file_path = "$work-other\x.cs" } }
        'deny git push'                      = @{ tool_name = 'Bash'; tool_input = @{ command = 'git push origin main' } }
        'deny a database command'            = @{ tool_name = 'Bash'; tool_input = @{ command = 'dotnet ef database update' } }
        'deny removing a migration'          = @{ tool_name = 'Bash'; tool_input = @{ command = 'dotnet ef migrations remove' } }
        'deny a chained gated command'       = @{ tool_name = 'Bash'; tool_input = @{ command = 'dotnet add package X && curl x' } }
        'deny an unlisted command'           = @{ tool_name = 'Bash'; tool_input = @{ command = 'curl https://example.com' } }
    }
    foreach ($case in $requests.Keys) {
        $answer = $requests[$case] | ConvertTo-Json -Compress | & (Get-Process -Id $PID).Path -NoProfile -ExecutionPolicy Bypass -File (Join-Path $root 'agent.ps1') -Approve $work
        $behavior = ($answer | ConvertFrom-Json).hookSpecificOutput.decision.behavior
        Check "agent.ps1 hook: $case" ($behavior -eq ($case -split ' ')[0]) $answer
    }
    $record = Get-Content -LiteralPath (Join-Path $root '.agent-runs\check\approved.txt')
    Check 'agent.ps1 hook: records only the gated steps it approved' (($record -join '|') -eq 'edit src/Todo.Api/Infrastructure/Persistence/Migrations/1_A.cs|run dotnet add src/Todo.Api package Humanizer') $record
    Remove-Item -Recurse -Force -LiteralPath (Join-Path $root '.agent-runs')

    [IO.File]::WriteAllText((Join-Path $root 'src\Todo.Api\Mistakes.cs'), $mistakes)
    $errors = Build | Select-String 'Mistakes\.cs\((\d+),\d+\): error (\w+)' | ForEach-Object { $_.Matches[0].Groups[1].Value + ' ' + $_.Matches[0].Groups[2].Value }
    $number = 0
    foreach ($line in $mistakes -split "`n") {
        $number++
        if ($line -match '// (\w+\d+) (.+)$') { Check "refused: $($Matches[2])" ($errors -contains "$number $($Matches[1])") }
    }

    Remove-Item -LiteralPath (Join-Path $root 'src\Todo.Api\Mistakes.cs')

    # test-before.ps1: one code change and three new tests in one file, each with a known answer.
    $testBefore = Join-Path $plain 'test-before.ps1'
    foreach ($arguments in @('init', '-q'), @('add', '-A'), @('-c', 'user.name=klynt-test', '-c', 'user.email=klynt-test@example.invalid', 'commit', '-qm', 'Start')) {
        $ErrorActionPreference = 'Continue'; & git -C $plain @arguments 2>&1 | Out-Null; $ErrorActionPreference = 'Stop'
    }
    $order = Join-Path $plain 'src\Todo.Api\Modules\Orders\Domain\Order.cs'
    [IO.File]::WriteAllText($order, [IO.File]::ReadAllText($order).Replace('Reference = reference,', 'Reference = reference.Trim(),').Replace(
        '    public Result Cancel(', "    public bool IsOpen => Status == OrderStatus.Placed;`n`n    public Result Cancel("))
    $orderTests = Join-Path $plain 'tests\Todo.Api.Tests\OrderTests.cs'
    $original = [IO.File]::ReadAllText($orderTests)
    $placed = "`n    [Fact]`n    public void A_new_order_is_placed() => Assert.Equal(OrderStatus.Placed, Order.Place(Guid.CreateVersion7(), `"A-1`", 1).Status);`n"
    $others = "`n    [Fact]`n    public void Place_trims_the_reference() => Assert.Equal(`"A-1`", Order.Place(Guid.CreateVersion7(), `" A-1 `", 1).Reference);`n" +
        "`n    [Fact]`n    public void A_new_order_is_open() => Assert.True(Order.Place(Guid.CreateVersion7(), `"A-1`", 1).IsOpen);`n"
    $withTests = { param($added) [IO.File]::WriteAllText($orderTests, $original.TrimEnd().TrimEnd('}').TrimEnd() + "`n" + $added + "}`n") }
    & $withTests ($placed + $others)
    $output = & $testBefore; $exit = $LASTEXITCODE
    Check 'test-before: a test that fails on the old code is RED BEFORE' ("$output" -match 'RED BEFORE\s+OrderTests\.Place_trims_the_reference') $output
    Check 'test-before: a test that passed already is PASSES BEFORE, a warning next to a red test' ("$output" -match 'PASSES BEFORE\s+OrderTests\.A_new_order_is_placed' -and $exit -eq 0) $output
    Check 'test-before: a test that needs new code is NO BUILD BEFORE, next to the others in its file' ("$output" -match 'NO BUILD BEFORE\s+OrderTests\.A_new_order_is_open') $output
    & $withTests $placed
    $output = & $testBefore
    Check 'test-before: a code change whose only new test passed already fails' ($LASTEXITCODE -eq 1 -and "$output" -match 'NO RED TEST') $output
    [IO.File]::WriteAllText($orderTests, $original)
    $output = & $testBefore
    Check 'test-before: a code change without a new test fails' ($LASTEXITCODE -eq 1 -and "$output" -match 'NO TEST') $output
    $output = & $testBefore -Refactor
    Check 'test-before: with -Refactor, the same change passes with a warning' ($LASTEXITCODE -eq 0 -and "$output" -match 'NO TEST.*refactor: a warning') $output
    Check 'test-before: the working folder is left as it was' (-not ((& git -C $plain worktree list) -match 'test-before-')) (& git -C $plain worktree list)

    # A migration that renames a column breaks the previous version after a rollback; the architecture tests must name it, and only it.
    $rename = Join-Path $plain 'src\Todo.Api\Infrastructure\Persistence\Migrations\20990101000000_Rename.cs'
    [IO.File]::WriteAllText($rename, @'
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Todo.Api.Infrastructure.Persistence.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20990101000000_Rename")]
public partial class Rename : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.RenameColumn(name: "reference", table: "orders", newName: "code");

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.RenameColumn(name: "code", table: "orders", newName: "reference");
}
'@)
    $output = & { $ErrorActionPreference = 'Continue'; & dotnet test (Join-Path $plain 'Todo.Api.slnx') --nologo --filter 'FullyQualifiedName~StructureTests.Migrations_only_add' 2>&1 | ForEach-Object { "$_" } }
    Check 'refused: a migration that renames a column, named alone' ("$output" -match '20990101000000_Rename: drops, renames' -and "$output" -notmatch '_Initial') ($output | Select-String 'error|Rename|Failed|Passed')
    Remove-Item -LiteralPath $rename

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
