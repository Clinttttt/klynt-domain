# Proves that the starter's build checks work: a new project builds clean, the build refuses every mistake planted below,
# test-before.ps1 sorts three planted tests correctly, and every C# template is built here or named as an exception.
# The owner gate for Codex is tried on Codex itself when it is installed: no model, no sign-in, and a settings folder of its own.
# Then it tests the counter code of docs/stacks/backend/dotnet.md and runs dev.ps1 and deploy.ps1. Needs the .NET 11 SDK and Git; that last part
# also needs Docker with Linux containers and dotnet-ef.
# Exit code 0 means every check that ran passed.
$ErrorActionPreference = 'Stop'
$root = Join-Path ([IO.Path]::GetTempPath()) ('klynt-starter-' + [guid]::NewGuid().ToString('N'))
$plain = "$root-plain"   # made without -Delivery
$codexHome = "$root-codex"; $unreadable = "$root-unreadable"
$origin = "$root-origin.git"; $fakeBin = "$root-bin"; $fakeTools = "$root-tools"   # a pushed copy for agent.ps1's start check, and a claude that only records a call
$planted = Join-Path $PSScriptRoot '..\starter\dotnet-api\.deploy\klynt-test-planted'   # a deploy record the starter copy must skip

# Each comment names the error the build must report on that line. To add a mistake, add a line. The comments are mistakes themselves:
# they show that one build reports a comment and the other errors together.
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

# One of each kind of comment, one after an attempt to switch the lint off, next to text that only looks like one.
$comments = @'
// line
namespace Todo.Api;

/// <summary>documentation</summary>
internal static class Commented
{
    public const string Url = "https://example.com"; // after code
    public const string Verbatim = @"c:\//x ""// y"" ";
    public const char Quote = '"', Slash = '/';
    public const string Raw = """
        // text "quoted" /* text */
        """;
    public static string Interpolated(string x) => $"https://{x}//y" + $@"{x}\//z";
    public static string InterpolatedRaw(string x) => $"""
        https://{x} // text
        """;
    /* block
       over two lines */
#pragma warning disable KLYNT001 // still a comment
    public static int Divide(int a, int b) => a / b / 2;
}
'@ -replace "`r", ''

# Misplaced use cases, one break of each rule next to a use that stays allowed. The text after each // is the error the build must report there.
$ordersFeatures = 'src\Todo.Api\Modules\Orders\Features'
$placement = [ordered]@{
    "$ordersFeatures\Orders\AdvanceOrder.cs"        = @'
using Todo.Api.Common.Web;

namespace Todo.Api.Modules.Orders.Features.Orders;

internal sealed record RowOfAnyName(Guid Id);

internal sealed class AdvanceOrderCommandHandler
{
    private sealed class Nested;
}

internal sealed class AdvanceOrderEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapPost("/api/orders/{id:guid}/pack", () => 1);
        app.MapPost("/api/orders/{id:guid}/deliver", () => 1);   // KLYNT002
        app.MapDelete("/api/orders/{id:guid}", () => 1);   // KLYNT002
    }
}

internal sealed class Riders;   // KLYNT003

public static partial class OrderQueries;   // KLYNT003
'@
    "$ordersFeatures\Orders\ListProducts.cs"        = @'
using Todo.Api.Common.Web;

namespace Todo.Api.Modules.Orders.Features.Orders;

internal sealed class ListProductsEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("/api/products", () => 1);   // KLYNT004
}
'@
    "$ordersFeatures\OpenReturns\ListReturns.cs"    = @'
using Todo.Api.Common.Web;

namespace Todo.Api.Modules.Orders.Features.OpenReturns;

internal sealed class ListReturnsEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) => app.MapGet("/api/customers/{id:guid}/open-returns", () => 1);
}
'@
    "$ordersFeatures\Orders\ShipOrder\Endpoint.cs"  = @'
using Todo.Api.Common.Web;

namespace Todo.Api.Modules.Orders.Features.Orders.ShipOrder;

internal sealed class ShipOrderEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) => app.MapPost("/api/orders/{id:guid}/ship", () => 1);
}
'@
    'src\Todo.Api\Common\Web\Elsewhere.cs'    = @'
namespace Todo.Api.Common.Web;

internal static class AnyName
{
    public static void Map(IEndpointRouteBuilder app) { app.MapGet("/a", () => 1); app.MapGet("/b", () => 1); }
}
'@
}

function Build { $ErrorActionPreference = 'Continue'; & dotnet build (Join-Path $root 'Todo.Api.slnx') --nologo }
function Test-Docker { $ErrorActionPreference = 'Continue'; (docker info --format '{{.OSType}}' 2>$null) -eq 'linux' }   # a Windows runner's Docker has no Linux containers
$dev = Join-Path $root 'dev.ps1'
$failed = 0
function Check([string]$name, [bool]$ok, $output) {
    if ($ok) { Write-Output "PASS: $name" } else { Write-Output "FAIL: $name"; $output | Write-Output; $script:failed++ }
}
function Invoke-TestGit([string]$where) { $ErrorActionPreference = 'Continue'; & git -C $where -c user.name=klynt-test -c user.email=klynt-test@example.invalid @args 2>&1 | Out-Null }
try {
    $plantedNew = -not (Test-Path -LiteralPath (Split-Path $planted))   # never touch a .deploy that is already there
    if ($plantedNew) { New-Item -ItemType Directory -Force -Path (Split-Path $planted) | Out-Null; [IO.File]::WriteAllText($planted, 'DB_PASSWORD=planted') }
    # The first commit: none where Git knows no name, one with only the starter's files where it does, and a .git that was there stays.
    $new = Join-Path $PSScriptRoot '..\starter\New-KlyntApi.ps1'
    $setEnvironment = { param($values) foreach ($key in $values.Keys) { [Environment]::SetEnvironmentVariable($key, $values[$key]) } }
    $noName = @{ GIT_CONFIG_NOSYSTEM = '1'; GIT_CONFIG_GLOBAL = "$plain-none"; GIT_CONFIG_COUNT = '1'; GIT_CONFIG_KEY_0 = 'user.useConfigOnly'; GIT_CONFIG_VALUE_0 = 'true' }
    $aName = @{ GIT_AUTHOR_NAME = 'klynt-test'; GIT_AUTHOR_EMAIL = 'klynt-test@example.invalid'; GIT_COMMITTER_NAME = 'klynt-test'; GIT_COMMITTER_EMAIL = 'klynt-test@example.invalid' }
    $unset = { param($values) foreach ($key in $values.Keys) { [Environment]::SetEnvironmentVariable($key, $null) } }
    New-Item -ItemType Directory -Force -Path $plain, "$unreadable\.git" | Out-Null
    [IO.File]::WriteAllText("$plain-none", ''); [IO.File]::WriteAllText((Join-Path $plain 'mine.txt'), 'mine'); [IO.File]::WriteAllText("$unreadable\.git\HEAD", 'planted')
    & $setEnvironment $noName; try { $output = & $new -Name Todo.Api -Path $root -Delivery; $exit = $LASTEXITCODE } finally { & $unset $noName }
    Check 'the starter where Git knows no name: the project, no half-made repository, and a line that says so' ($exit -eq 0 -and -not (Test-Path -LiteralPath (Join-Path $root '.git')) -and "$output" -match 'No first commit: git commit failed') $output
    & $setEnvironment $aName; try { & $new -Name Todo.Api -Path $plain | Out-Null; $output = & $new -Name Todo.Api -Path $unreadable } finally { & $unset $aName }
    $status = @(& git -C $plain status --porcelain); $commits = & git -C $plain rev-list --count HEAD
    Check 'the starter commits its own files once, and leaves a file that was already there alone' ($commits -eq '1' -and ($status -join '|') -eq '?? mine.txt') ($commits, $status)
    Check 'the starter keeps a .git that Git cannot read' ([IO.File]::ReadAllText("$unreadable\.git\HEAD") -eq 'planted' -and "$output" -match 'No first commit: the folder is already in a Git repository') $output
    # Stand-ins for dotnet and docker: a PC with older or stopped tools hears about each one, and a ready PC about none.
    New-Item -ItemType Directory -Force -Path $fakeTools | Out-Null
    [IO.File]::WriteAllText((Join-Path $fakeTools 'dotnet.cmd'), "@if `"%1`"==`"--list-sdks`" (echo %FAKE_VERSION%.100 [C:\sdk]) else (echo Entity Framework Core&echo %FAKE_VERSION%.1)`r`n")
    [IO.File]::WriteAllText((Join-Path $fakeTools 'docker.cmd'), "@echo %FAKE_DOCKER%`r`n")
    $path = $env:PATH; $env:PATH = "$fakeTools;$path"; $said = @{}
    try { foreach ($case in @('10.0', 'failed to connect'), @('11.0', 'linux')) { $env:FAKE_VERSION, $env:FAKE_DOCKER = $case; $said[$case[0]] = "$(& $new -Name Todo.Api -Path "$fakeTools-$($case[0])" | Select-String 'Not ready')" } }
    finally { $env:PATH = $path; $env:FAKE_VERSION = $null; $env:FAKE_DOCKER = $null }
    Check 'the starter names an older SDK, an older dotnet-ef and a stopped Docker, and nothing on a PC that is ready' ($said['10.0'] -match 'the \.NET 11 SDK; dotnet-ef 11 \(.*--version 11\.[\d.]+\); Docker' -and -not $said['11.0']) $said.Values
    if ($plantedNew) { Remove-Item -LiteralPath (Split-Path $planted) -Recurse -Force }
    Check 'the starter copy skips what its gitignore lists, such as .deploy/' (-not (Test-Path -LiteralPath (Join-Path $root '.deploy')) -and -not (Test-Path -LiteralPath (Join-Path $plain '.deploy'))) (Get-ChildItem -Force $root)
    $extras = '.github', 'deploy.ps1', 'agent.ps1', 'compose.yaml', 'tests\load', 'tests\two-servers', '.klynt\incidents.md'
    Check 'without -Delivery: no CI, Dependabot, deploy, load tests, second-server rehearsal or incident log' (-not ($extras | Where-Object { Test-Path -LiteralPath (Join-Path $plain $_) })) $extras
    $note = Get-Content -Raw (Join-Path $plain '.klynt\verification.md')
    Check 'without -Delivery: the verification note names none of them' ($note -notmatch 'deploy|CI runs' -and $note -match '## Waits for the owner') $note
    Check 'with -Delivery: all of them, and the note explains them' (-not ($extras | Where-Object { -not (Test-Path -LiteralPath (Join-Path $root $_)) }) -and (Get-Content -Raw (Join-Path $root '.klynt\verification.md')) -match '## Deploy and load') $extras
    $output = Build
    Check 'a new project builds clean' ($LASTEXITCODE -eq 0) ($output | Select-String ': error ')
    $gate = Get-Content -Raw (Join-Path $root '.claude\settings.json') | ConvertFrom-Json
    Check 'the owner gate names this project''s paths' ($gate.permissions.ask -contains 'Edit(/src/Todo.Api/Common/Database/Migrations/**)') $gate

    # The same gate for Codex. It takes no wildcards (an architecture test covers Permissions.cs and *Policies.cs, below) and protects .codex by itself.
    $claudePaths = @($gate.permissions.ask | ForEach-Object { if ($_ -match '^Edit\(/(.+?)(/\*\*)?\)$') { $Matches[1] } } | Where-Object { $_ -notmatch '\*|^\.codex$' })
    $codexPaths = @([regex]::Matches((Get-Content -Raw (Join-Path $root '.codex\config.toml')), '(?m)^"(.+)" = "read"') | ForEach-Object { $_.Groups[1].Value })
    $difference = Compare-Object $claudePaths $codexPaths
    Check 'the owner gates of Claude Code and Codex protect the same paths, apart from the wildcards' (-not $difference -and $codexPaths.Count -gt 10) $difference
    Check 'both gates protect the whole .claude folder, since another settings file there could change Claude Code''s gate' ($claudePaths -contains '.claude' -and $codexPaths -contains '.claude') $codexPaths
    $codex = Get-Command codex -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($codex) {
        New-Item -ItemType Directory -Force -Path $codexHome | Out-Null
        $probe = Join-Path $codexHome 'probe.ps1'
        [IO.File]::WriteAllText($probe, @'
foreach ($path in $args) {
    if (-not (Test-Path -LiteralPath $path)) { "MISSING $path"; continue }
    try {
        if (Test-Path -LiteralPath $path -PathType Container) { $file = Join-Path $path 'klynt-probe.txt'; [IO.File]::WriteAllText((Join-Path (Get-Location) $file), 'x'); Remove-Item -LiteralPath $file }
        else { [IO.File]::Open((Join-Path (Get-Location) $path), 'Open', 'ReadWrite').Dispose() }
        "WRITE $path"
    } catch { "REFUSED $path" }
}
'@)
        # Personal settings that would switch the gate off. The project's own must win.
        $trust = ($root, $plain | ForEach-Object { "[projects.'$_']`ntrust_level = `"trusted`"" }) -join "`n"
        [IO.File]::WriteAllText((Join-Path $codexHome 'config.toml'), "sandbox_mode = `"danger-full-access`"`napproval_policy = `"never`"`napprovals_reviewer = `"auto_review`"`n[windows]`nsandbox = `"mxc`"`n$trust`n")
        function Invoke-Codex([string]$where) { $ErrorActionPreference = 'Continue'; Push-Location $where; try { $null | & $codex.Source @args 2>&1 | ForEach-Object { "$_" } } finally { Pop-Location } }
        $before = $env:CODEX_HOME; $env:CODEX_HOME = $codexHome
        try {
            $version = Invoke-Codex $root --version
            $free = 'src/Todo.Api/Program.cs', 'src/Todo.Api/Modules/Orders'
            $wanted = @(@($codexPaths) + '.codex/config.toml' | ForEach-Object { "REFUSED $_" }) + @($free | ForEach-Object { "WRITE $_" })
            $output = Invoke-Codex $root sandbox '--' powershell -NoProfile -ExecutionPolicy Bypass -File $probe @codexPaths '.codex/config.toml' @free
            Check "Codex cannot write the gated paths unasked, and writes the rest, whatever the personal settings say ($version)" (($output -join '|') -eq ($wanted -join '|')) $output
            $output = "$(Invoke-Codex $root debug prompt-input hi)"
            Check 'Codex asks the owner, not its AI reviewer' ($output -match 'How to request escalation' -and $output -notmatch 'approvals_reviewer') ($output -replace '(?s)^.*(<permissions instructions>.{600}).*$', '$1')
            $rules = Join-Path $root '.codex\rules\owner-gate.rules'
            $commands = [ordered]@{}; $gate.permissions.ask | ForEach-Object { if ($_ -match '^Bash\((.+) \*\)$') { $commands["$($Matches[1]) x"] = 'prompt' } }
            'git status', 'dotnet build', 'dotnet package list' | ForEach-Object { $commands[$_] = '' }
            $wrong = @(foreach ($command in $commands.Keys) {
                $decision = ("$(Invoke-Codex $root execpolicy check --rules $rules '--' @($command -split ' '))" | ConvertFrom-Json).decision
                if ("$decision" -ne $commands[$command]) { "$command -> '$decision', not '$($commands[$command])'" }
            })
            Check 'Codex asks before every command that Claude Code''s gate names, and not before others' (-not $wrong -and $commands.Count -gt 6) $wrong
            $file = Join-Path $plain '.codex\config.toml'; [IO.File]::WriteAllText($file, ((Get-Content -Raw $file) -replace '(?m)^"src/Todo\.Api/Common/Auth".*\r?\n', ''))
            $output = Invoke-Codex $plain sandbox '--' powershell -NoProfile -ExecutionPolicy Bypass -File $probe 'src/Todo.Api/Common/Auth' 'Directory.Packages.props' 'Renamed.props'
            Check 'a path missing from Codex''s gate shows up as writable, and a gated file that is gone as missing' (($output -join '|') -eq 'WRITE src/Todo.Api/Common/Auth|REFUSED Directory.Packages.props|MISSING Renamed.props') $output
        } finally { $env:CODEX_HOME = $before }
    } else { Write-Output 'NOT RUN: the owner gate on Codex itself (codex is not installed)' }

    # agent.ps1 as an unattended run's approval hook: gated work inside the run's folder is approved and recorded; the rest is refused.
    $work = Join-Path $root '.agent-runs\check\work'
    New-Item -ItemType Directory -Force -Path $work | Out-Null
    $requests = [ordered]@{
        'allow a migration edit in the run'  = @{ tool_name = 'Edit'; tool_input = @{ file_path = "$work\src\Todo.Api\Common\Database\Migrations\1_A.cs" } }
        'allow dotnet add'                   = @{ tool_name = 'Bash'; tool_input = @{ command = 'dotnet add src/Todo.Api package Humanizer' } }
        'allow dotnet package add'           = @{ tool_name = 'Bash'; tool_input = @{ command = 'dotnet package add Humanizer --project src/Todo.Api --version 3.0.1' } }
        'allow test-before.ps1'              = @{ tool_name = 'Bash'; tool_input = @{ command = 'powershell -NoProfile -ExecutionPolicy Bypass -File test-before.ps1' } }
        'deny the gate''s settings'          = @{ tool_name = 'Edit'; tool_input = @{ file_path = "$work\.claude\settings.json" } }
        'deny Codex''s gate'                  = @{ tool_name = 'Edit'; tool_input = @{ file_path = "$work\.codex\config.toml" } }
        'deny agent.ps1 itself'              = @{ tool_name = 'Edit'; tool_input = @{ file_path = "$work\agent.ps1" } }
        'deny test-before.ps1'               = @{ tool_name = 'Edit'; tool_input = @{ file_path = "$work\test-before.ps1" } }
        'deny BannedSymbols.txt'             = @{ tool_name = 'Write'; tool_input = @{ file_path = "$work\BannedSymbols.txt" } }
        'deny Directory.Build.props'         = @{ tool_name = 'Edit'; tool_input = @{ file_path = "$work\Directory.Build.props" } }
        'deny .editorconfig'                 = @{ tool_name = 'Edit'; tool_input = @{ file_path = "$work\.editorconfig" } }
        'deny the CI workflow'               = @{ tool_name = 'Edit'; tool_input = @{ file_path = "$work\.github\workflows\test.yml" } }
        'deny the architecture tests'        = @{ tool_name = 'Edit'; tool_input = @{ file_path = "$work\tests\Todo.Api.Tests\ArchitectureTests.cs" } }
        'deny a path beside the run'         = @{ tool_name = 'Edit'; tool_input = @{ file_path = "$work-other\x.cs" } }
        'deny git push'                      = @{ tool_name = 'Bash'; tool_input = @{ command = 'git push origin main' } }
        'deny a database command'            = @{ tool_name = 'Bash'; tool_input = @{ command = 'dotnet ef database update' } }
        'deny removing a migration'          = @{ tool_name = 'Bash'; tool_input = @{ command = 'dotnet ef migrations remove' } }
        'deny a chained gated command'       = @{ tool_name = 'Bash'; tool_input = @{ command = 'dotnet add package X && curl x' } }
        'deny a package from another feed'   = @{ tool_name = 'Bash'; tool_input = @{ command = 'dotnet add package X --source http://x' } }
        'deny package add from another feed' = @{ tool_name = 'Bash'; tool_input = @{ command = 'dotnet package add X --source http://x' } }
        'deny a package outside the run (1)'  = @{ tool_name = 'Bash'; tool_input = @{ command = 'dotnet add ../../other package X' } }
        'deny a package outside the run (2)'  = @{ tool_name = 'Bash'; tool_input = @{ command = 'dotnet package add X --project ../../other' } }
        'deny a package outside the run (3)'  = @{ tool_name = 'Bash'; tool_input = @{ command = 'dotnet add /c/other package X' } }
        'deny a package outside the run (4)'  = @{ tool_name = 'Bash'; tool_input = @{ command = 'dotnet package add X --project \\server\other' } }
        'deny an unlisted command'           = @{ tool_name = 'Bash'; tool_input = @{ command = 'curl https://example.com' } }
    }
    foreach ($case in $requests.Keys) {
        $answer = $requests[$case] | ConvertTo-Json -Compress | & (Get-Process -Id $PID).Path -NoProfile -ExecutionPolicy Bypass -File (Join-Path $root 'agent.ps1') -Approve $work
        $behavior = ($answer | ConvertFrom-Json).hookSpecificOutput.decision.behavior
        Check "agent.ps1 hook: $case" ($behavior -eq ($case -split ' ')[0]) $answer
    }
    $record = Get-Content -LiteralPath (Join-Path $root '.agent-runs\check\approved.txt')
    Check 'agent.ps1 hook: records only the gated steps it approved' (($record -join '|') -eq 'edit src/Todo.Api/Common/Database/Migrations/1_A.cs|run dotnet add src/Todo.Api package Humanizer|run dotnet package add Humanizer --project src/Todo.Api --version 3.0.1') $record
    Remove-Item -Recurse -Force -LiteralPath (Join-Path $root '.agent-runs')

    # agent.ps1 starts only from a branch that matches its upstream; the refusal comes before any agent runs.
    New-Item -ItemType Directory -Force -Path $fakeBin | Out-Null
    [IO.File]::WriteAllText((Join-Path $fakeBin 'claude.cmd'), "@echo called> `"$fakeBin\called.txt`"`r`n@exit /b 1`r`n")
    Invoke-TestGit $root init -q; Invoke-TestGit $root add -A; Invoke-TestGit $root commit -qm Start; Invoke-TestGit $root init -q --bare $origin
    Invoke-TestGit $root remote add origin $origin; Invoke-TestGit $root push -q -u origin HEAD; Invoke-TestGit $root commit -q --allow-empty -m Unpushed
    $path = $env:PATH; $env:PATH = "$fakeBin;$path"
    try { $output = & { $ErrorActionPreference = 'Continue'; & (Get-Process -Id $PID).Path -NoProfile -ExecutionPolicy Bypass -File (Join-Path $root 'agent.ps1') 'Check the start' -Name check-start 2>&1 | ForEach-Object { "$_" } }; $exit = $LASTEXITCODE }
    finally { $env:PATH = $path }
    Check 'agent.ps1 refuses to start with an unpushed commit, before any agent runs' ($exit -ne 0 -and "$output" -match 'not pushed' -and -not (Test-Path -LiteralPath (Join-Path $fakeBin 'called.txt')) -and -not (Test-Path -LiteralPath (Join-Path $root '.agent-runs'))) $output

    # agent.ps1 end to end with stand-ins for claude and gh, which record what they were given.
    Invoke-TestGit $root push -q
    [IO.File]::WriteAllText((Join-Path $fakeBin 'fake-claude.ps1'), @'
$review = $args -contains 'dontAsk'; $null = [Console]::In.ReadToEnd()
Add-Content -LiteralPath (Join-Path $PSScriptRoot 'claude.txt') -Value "$(if ($review) { 'review' } else { 'author' }) $env:GIT_CONFIG_PARAMETERS $env:GH_CONFIG_DIR"
if (-not $review) { [IO.File]::WriteAllText((Join-Path (Get-Location) $env:FAKE_FILE), 'changed') }
@{ type = 'result'; subtype = 'success'; result = $(if ($review) { "No findings.`n`n$env:FAKE_VERDICT" } else { 'Done.' }); total_cost_usd = 0.01 } | ConvertTo-Json -Compress
'@)
    [IO.File]::WriteAllText((Join-Path $fakeBin 'fake-gh.ps1'), @'
Add-Content -LiteralPath (Join-Path $PSScriptRoot 'gh.txt') -Value "$args | gh=$env:GH_CONFIG_DIR"
if ($env:FAKE_NO_DRAFT -and $args -contains '--draft') { [Console]::Error.WriteLine('Draft pull requests are not supported in this repository.'); exit 1 }
'https://example.invalid/pull/1'
'@)
    foreach ($tool in 'claude', 'gh') { [IO.File]::WriteAllText((Join-Path $fakeBin "$tool.cmd"), "@powershell -NoProfile -ExecutionPolicy Bypass -File `"%~dp0fake-$tool.ps1`" %*`r`n") }
    $runAgent = { param([string]$name, [hashtable]$fakes)
        $fakes += @{ GIT_AUTHOR_NAME = 'klynt-test'; GIT_AUTHOR_EMAIL = 'klynt-test@example.invalid'; GIT_COMMITTER_NAME = 'klynt-test'; GIT_COMMITTER_EMAIL = 'klynt-test@example.invalid' }
        foreach ($key in $fakes.Keys) { [Environment]::SetEnvironmentVariable($key, $fakes[$key]) }
        $env:PATH = "$fakeBin;$path"
        try { $ErrorActionPreference = 'Continue'; $out = & (Get-Process -Id $PID).Path -NoProfile -ExecutionPolicy Bypass -File (Join-Path $root 'agent.ps1') "Fake task $name" -Name $name 2>&1 | ForEach-Object { "$_" }; @{ Exit = $LASTEXITCODE; Output = "$out" } }
        finally { $env:PATH = $path; foreach ($key in $fakes.Keys) { [Environment]::SetEnvironmentVariable($key, $null) } }
    }
    $onGitHub = { param([string]$branch) $ErrorActionPreference = 'Continue'; & git -C $origin rev-parse --verify --quiet "refs/heads/$branch" 2>&1 | Out-Null; $LASTEXITCODE -eq 0 }
    $run = & $runAgent 'check-merge' @{ FAKE_FILE = 'src/Fake.txt'; FAKE_VERDICT = 'Verdict: merge' }
    $agents = @(Get-Content -LiteralPath (Join-Path $fakeBin 'claude.txt')); $gh = @(Get-Content -LiteralPath (Join-Path $fakeBin 'gh.txt'))
    Check 'agent.ps1: "Verdict: merge" opens a ready pull request' ($run.Exit -eq 0 -and $run.Output -match 'Pull request, ready' -and $gh[-1] -notmatch '--draft' -and (& $onGitHub 'agent/check-merge')) ($run.Output, $gh)
    Check 'agent.ps1: both agents run signed out of GitHub; the pull request is opened signed in' ($agents.Count -eq 2 -and -not ($agents | Where-Object { $_ -notmatch "'credential\.helper=' .*no-github-login$" }) -and $gh[-1] -match 'gh=$') $agents
    $denies = @('settings.json', 'review-settings.json' | ForEach-Object { (Get-Content -Raw -LiteralPath (Join-Path $root ".agent-runs\check-merge\$_") | ConvertFrom-Json).permissions.deny -contains 'Bash(dotnet *..*)' })
    Check 'agent.ps1: neither agent may run a dotnet command with .. in it, which could change files outside the run''s folder' ($denies.Count -eq 2 -and $denies -notcontains $false) $denies
    $run = & $runAgent 'check-draft' @{ FAKE_FILE = 'src/Fake2.txt' }
    Check 'agent.ps1: a review without a verdict opens a draft' ($run.Exit -eq 0 -and $run.Output -match 'Pull request, draft' -and (Get-Content -LiteralPath (Join-Path $fakeBin 'gh.txt'))[-1] -match '--draft') $run.Output
    $run = & $runAgent 'check-marked' @{ FAKE_FILE = 'src/Fake3.txt'; FAKE_VERDICT = 'Verdict: changes needed'; FAKE_NO_DRAFT = '1' }
    Check 'agent.ps1: where drafts are refused, the title says what the review found' ($run.Exit -eq 0 -and (Get-Content -LiteralPath (Join-Path $fakeBin 'gh.txt'))[-1] -match '\[review: changes needed\]' -and $run.Output -match 'marked in the title') $run.Output
    $run = & $runAgent 'check-gate' @{ FAKE_FILE = 'test-before.ps1'; FAKE_VERDICT = 'Verdict: merge' }
    $left = & { $ErrorActionPreference = 'Continue'; & git -C $root branch --list 'agent/check-gate' 2>&1 }
    Check 'agent.ps1: a commit that changes a check is not pushed, and the run cleans up' ($run.Exit -ne 0 -and $run.Output -match 'Not pushed' -and -not (& $onGitHub 'agent/check-gate') -and -not $left -and -not (Test-Path -LiteralPath (Join-Path $root '.agent-runs\check-gate\work')) -and (Test-Path -LiteralPath (Join-Path $root '.agent-runs\check-gate\changes.diff'))) $run.Output
    Remove-Item -Recurse -Force -LiteralPath (Join-Path $root '.agent-runs')

    [IO.File]::WriteAllText((Join-Path $root 'src\Todo.Api\Mistakes.cs'), $mistakes)
    [IO.File]::WriteAllText((Join-Path $root 'src\Todo.Api\Commented.cs'), $comments)
    $wantedPlacement = foreach ($file in $placement.Keys) {
        New-Item -ItemType Directory -Force -Path (Split-Path (Join-Path $root $file)) | Out-Null
        [IO.File]::WriteAllText((Join-Path $root $file), ($placement[$file] -replace ' *// KLYNT\d+', ''))
        $number = 0; foreach ($line in $placement[$file] -split '\r?\n') { $number++; if ($line -match '// (KLYNT\d+)') { "$(Split-Path $file -Leaf) $number $($Matches[1])" } }
    }
    $output = Build
    $named = @($output | Select-String '([^\\/]+\.cs)\((\d+)\): error (KLYNT00[2-9])' | ForEach-Object { ($_.Matches[0].Groups[1..3].Value) -join ' ' } | Select-Object -Unique)
    $difference = @(Compare-Object @($wantedPlacement) $named | ForEach-Object { "$($_.SideIndicator) $($_.InputObject)" })
    Check 'refused by the build: a second route, a class not named after its file and an address of another area, each on its line, and nothing else' (@($wantedPlacement).Count -eq 5 -and -not $difference) ($difference, ($output | Select-String 'KLYNT00[2-9]'))
    $lines = @($output | Select-String 'Commented\.cs\((\d+)\): error KLYNT001' | ForEach-Object { $_.Matches[0].Groups[1].Value } | Select-Object -Unique) -join ' '
    Check 'refused by the build: every kind of comment on its own line, and no text that only looks like one' ($lines -eq '1 4 7 17 19') ($lines, ($output | Select-String 'Commented'))
    $errors = $output | Select-String 'Mistakes\.cs\((\d+),\d+\): error (\w+)' | ForEach-Object { $_.Matches[0].Groups[1].Value + ' ' + $_.Matches[0].Groups[2].Value }
    $number = 0
    foreach ($line in $mistakes -split "`n") {
        $number++
        if ($line -match '// (\w+\d+) (.+)$') { Check "refused: $($Matches[2])" ($errors -contains "$number $($Matches[1])") }
    }

    Remove-Item -LiteralPath (Join-Path $root 'src\Todo.Api\Mistakes.cs'), (Join-Path $root 'src\Todo.Api\Commented.cs')
    foreach ($file in $placement.Keys) { Remove-Item -LiteralPath (Join-Path $root $file) }
    Remove-Item -LiteralPath (Join-Path $root "$ordersFeatures\OpenReturns"), (Join-Path $root "$ordersFeatures\Orders\ShipOrder")

    # The C# templates the generator does not copy: built in this project with a test of who holds a permission, then taken out again.
    $templates = Join-Path $PSScriptRoot '..\templates\dotnet'
    $added = [ordered]@{
        'PermissionAuthorization.example.cs' = 'src\Todo.Api\Common\Auth\PermissionAuthorization.cs'
        'Permissions.example.cs'             = 'src\Todo.Api\Modules\Orders\Permissions.cs'
        'Messaging.example.cs'               = 'src\Todo.Api\Common\Messaging\Messaging.cs'
        'ApiBaseController.example.cs'       = 'src\Todo.Api\Common\Web\ApiBaseController.cs'
    }
    $unbuilt = 'DesktopArchitectureTests.example.cs', 'DesktopSmokeTest.example.cs'   # they need a WPF app
    $names = @(Get-ChildItem -LiteralPath $templates -Filter *.cs | ForEach-Object { $_.Name })
    $generator = [IO.File]::ReadAllText((Join-Path $PSScriptRoot '..\starter\New-KlyntApi.ps1'))
    $built = @($added.Keys) + @($names | Where-Object { $generator.Contains("'templates\dotnet\$_'") })
    $unnoticed = { param($names, $unbuilt)
        $names | Where-Object { $_ -notin $built -and $_ -notin $unbuilt } | ForEach-Object { "$($_): no self-test builds it" }
        $unbuilt | Where-Object { $_ -in $built -or $_ -notin $names } | ForEach-Object { "$($_): an exception for a template that is built or gone" } }
    $problems = @(& $unnoticed $names $unbuilt)
    Check 'every C# template is built here or named as an exception, and no exception is out of date' ($problems.Count -eq 0) $problems
    $problems = @(& $unnoticed ($names + 'Planted.example.cs') ($unbuilt + 'Gone.example.cs' + 'Permissions.example.cs'))
    Check 'a planted template and two planted exceptions, one gone and one built, are reported' ($problems.Count -eq 3) $problems

    foreach ($name in $added.Keys) {
        $target = Join-Path $root $added[$name]; New-Item -ItemType Directory -Force -Path (Split-Path $target) | Out-Null
        [IO.File]::WriteAllText($target, [IO.File]::ReadAllText((Join-Path $templates $name)).Replace('Project.Api', 'Todo.Api'))
    }
    $permissionTests = Join-Path $root 'tests\Todo.Api.Tests\PermissionTests.cs'
    [IO.File]::WriteAllText($permissionTests, @'
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Todo.Api.Common.Auth;
using Todo.Api.Modules.Orders;

namespace Todo.Api.Tests;

public sealed class PermissionTests
{
    [Theory]
    [InlineData(ClaimTypes.Role, "Admin", true)]
    [InlineData("roles", "Admin", true)]
    [InlineData("roles", "User", false)]
    [InlineData("roles", "Unknown", false)]
    public async Task Only_a_role_that_holds_the_permission_may_update(string roleType, string role, bool allowed)
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim(roleType, role)], "Test", ClaimTypes.Name, roleType));
        var context = new AuthorizationHandlerContext([new PermissionAuthorizeAttribute(Permissions.Update)], user, resource: null);
        await new PermissionAuthorizationHandler(Permissions.ByRole).HandleAsync(context);
        Assert.Equal(allowed, context.HasSucceeded);
    }
}
'@)
    $packages = Join-Path $root 'Directory.Packages.props'; $project = Join-Path $root 'src\Todo.Api\Todo.Api.csproj'; $rootGate = Join-Path $root '.codex\config.toml'
    $before = @{ $packages = [IO.File]::ReadAllText($packages); $project = [IO.File]::ReadAllText($project); $rootGate = [IO.File]::ReadAllText($rootGate) }
    [IO.File]::WriteAllText($rootGate, "$($before[$rootGate].TrimEnd())`n`"src/Todo.Api/Modules/Orders/Permissions.cs`" = `"read`"`n")
    [IO.File]::WriteAllText($packages, $before[$packages].Replace('</Project>', '<ItemGroup><PackageVersion Include="MediatR" Version="12.5.0" /></ItemGroup></Project>'))   # the last version without a license key
    [IO.File]::WriteAllText($project, $before[$project].Replace('</Project>', '<ItemGroup><PackageReference Include="MediatR" /></ItemGroup></Project>'))
    $output = & { $ErrorActionPreference = 'Continue'; & dotnet test (Join-Path $root 'Todo.Api.slnx') --nologo --logger 'console;verbosity=normal' --filter 'FullyQualifiedName~PermissionTests|FullyQualifiedName~ArchitectureTests' 2>&1 | ForEach-Object { "$_" } }
    Check 'the other C# templates build and fit the architecture tests, and only a role that holds a permission passes, whatever its claim type' ($LASTEXITCODE -eq 0 -and
        @($output -match '^\s*Passed .*PermissionTests\.').Count -eq 4 -and @($output -match '^\s*Passed .*ArchitectureTests\.').Count -gt 0) ($output -match 'error|Failed')
    foreach ($file in $before.Keys) { [IO.File]::WriteAllText($file, $before[$file]) }
    foreach ($target in @($added.Values | ForEach-Object { Join-Path $root $_ }) + $permissionTests) { Remove-Item -LiteralPath $target }

    # test-before.ps1 against the starter's own first commit: one code change and three new tests in one file, each with a known answer.
    $testBefore = Join-Path $plain 'test-before.ps1'
    $order = Join-Path $plain 'src\Todo.Api\Modules\Orders\Domain\Orders\Order.cs'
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
    [IO.File]::WriteAllText($orderTests, ($original -replace '(?ms)^    \[Fact\].*?^    \}\r?\n', ''))
    $output = & $testBefore
    Check 'test-before: a deleted test method is a REMOVED TEST warning' ("$output" -match 'REMOVED TEST\s+OrderTests\.A_cancelled_order_cannot_be_cancelled_again') $output
    [IO.File]::WriteAllText($orderTests, $original)

    # A migration that renames a column breaks the previous version after a rollback, and a plain index on an existing table blocks
    # its writes while it builds. The architecture tests must name both, and not the concurrent index or the first migration.
    $migrations = Join-Path $plain 'src\Todo.Api\Common\Database\Migrations'
    $migrationCases = [ordered]@{
        '20990101000000_Rename'          = 'migrationBuilder.RenameColumn(name: "reference", schema: "orders", table: "orders", newName: "code")'
        '20990101000001_PlainIndex'      = 'migrationBuilder.CreateIndex(name: "ix_orders_quantity", schema: "orders", table: "orders", column: "quantity")'
        '20990101000002_ConcurrentIndex' = 'migrationBuilder.CreateIndex(name: "ix_orders_status", schema: "orders", table: "orders", column: "status").Annotation("Npgsql:CreatedConcurrently", true)'
    }
    foreach ($id in $migrationCases.Keys) {
        [IO.File]::WriteAllText((Join-Path $migrations "$id.cs"), @"
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Todo.Api.Common.Database.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("$id")]
public partial class M$($id.Substring(0, 14)) : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => $($migrationCases[$id]);
}
"@)
    }
    # Four new files that decide who may do what: two unlisted, one listed by name, one inside a listed folder.
    $modules = Join-Path $plain 'src\Todo.Api\Modules'; $policies = 'Orders\Permissions.cs', 'Orders\Features\Orders\OrderPolicies.cs', 'Orders\Features\Orders\ListedPolicies.cs', 'Users\Features\Authentication\UserPolicies.cs' | ForEach-Object { Join-Path $modules $_ }
    $codexGate = Join-Path $plain '.codex\config.toml'; $listed = [IO.File]::ReadAllText($codexGate)
    foreach ($file in $policies) { [IO.File]::WriteAllText($file, "namespace Todo.Api;`n") }
    [IO.File]::WriteAllText($codexGate, "$($listed.TrimEnd())`n`"src/Todo.Api/Modules/Orders/Features/Orders/ListedPolicies.cs`" = `"read`"`n")
    # A folder no module has, and one break of each boundary between modules next to an allowed use.
    $misplaced = [ordered]@{
        'src/Todo.Api/Modules/Orders/Helpers/Planted.cs' = @'
namespace Todo.Api.Modules.Orders.Helpers;

internal static class Planted;
'@
        'src/Todo.Api/Modules/Orders/Features/Orders/PlantedUses.cs' = @'
namespace Todo.Api.Modules.Orders.Features.Orders;

internal sealed class PlantedUsesAnotherModule
{
    public Type Entity => typeof(Users.Domain.Users.User);
}

internal sealed class PlantedUsesAnotherModulesRoot
{
    public Type Module => typeof(Users.UsersModule);
}

internal sealed class PlantedUsesContracts
{
    public Type Roles => typeof(Users.Contracts.Roles);
}

internal sealed class PlantedUsesHandler(CancelOrderCommandHandler other)
{
    public object Handle() => other;
}
'@
        'src/Todo.Api/Modules/Orders/Contracts/PlantedContract.cs' = "namespace Todo.Api.Modules.Orders.Contracts;`n`ninternal sealed record PlantedContract(Domain.Orders.Order Order);`n"
        'src/Todo.Api/Common/Web/PlantedCommon.cs' = "namespace Todo.Api.Common.Web;`n`ninternal sealed class PlantedCommon`n{`n    public Type Role => typeof(Modules.Users.Contracts.Roles);`n}`n"
        'src/Todo.Api/Modules/Orders/Loose.cs' = "namespace Todo.Api.Modules.Orders;`n"
    }
    # One break of each structure rule, next to code that stays allowed: a provider, a use case in a folder of its own, the class behind a contract, SQL on the module's own tables.
    $orders = 'src/Todo.Api/Modules/Orders'; $here = 'namespace Todo.Api.Modules.Orders'
    $misplaced += [ordered]@{
        'src/Todo.Api/Common/Helpers.cs'                    = "namespace Todo.Api.Common;`n"
        'src/Todo.Api/Services/Thing.cs'                    = "namespace Todo.Api.Services;`n"
        "$orders/Features/Orders/OrderAnswer.cs"            = "$here.Features.Orders;`n`ninternal sealed record OrderAnswer(Guid Id);`n"
        "$orders/Features/Orders/PriceProvider.cs"          = "$here.Features.Orders;`n`ninternal sealed class PriceProvider;`n"
        "$orders/Features/Orders/ShipOrder/ShipOrderHandler.cs" = "$here.Features.Orders.ShipOrder;`n`ninternal sealed class ShipOrderHandler;`n"
        "$orders/Features/Orders/ShipOrder/ShipOrderLabel.cs"   = "$here.Features.Orders.ShipOrder;`n`ninternal sealed record ShipOrderLabel(string Text);`n"
        "$orders/Contracts/IOrderLookup.cs"                 = "$here.Contracts;`n`ninternal interface IOrderLookup;`n"
        "$orders/Features/Orders/OrderLookup.cs"            = "$here.Features.Orders;`n`ninternal sealed class OrderLookup : Contracts.IOrderLookup;`n"
        "$orders/Features/Orders/OpenOrder.cs"              = "$here.Features.Orders;`n`npublic class OpenOrderHandler;`n`ninternal interface IOpenOrders;`n`ninternal sealed class OpenOrders : IOpenOrders;`n"
        "$orders/Features/Orders/BulkOrder.cs"              = @'
#nullable enable
using FluentValidation;
using Todo.Api.Common.Web;

namespace Todo.Api.Modules.Orders.Features.Orders;

internal sealed record BulkOrderItem(string Sku);

internal sealed record BulkOrderCommand(IReadOnlyList<BulkOrderItem> Items);

internal sealed class BulkOrderValidator : AbstractValidator<BulkOrderCommand>
{
    public BulkOrderValidator()
    {
        RuleFor(command => command.Items).NotEmpty().Must(items => items.Count < 5);
        RuleForEach(command => command.Items).ChildRules(item => item.RuleFor(i => i.Sku).NotEmpty());
    }
}

internal sealed class BulkOrderEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("/api/orders/bulk", (BulkOrderCommand command) => command.Items.Count);
}
'@
        "$orders/Features/Orders/NoteOrder.cs"              = @'
#nullable enable
using Todo.Api.Common.Web;

namespace Todo.Api.Modules.Orders.Features.Orders;

internal sealed record NoteOrderCommand(string Text);

internal sealed class NoteOrderEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("/api/orders/note", (NoteOrderCommand command) => command.Text.Length);
}
'@
        "$orders/Features/Orders/ReadUsers.cs"              = @'
using Microsoft.EntityFrameworkCore;
using Todo.Api.Common.Database;

namespace Todo.Api.Modules.Orders.Features.Orders;

internal sealed class ReadUsersHandler(AppDbContext db)
{
    public IQueryable<string> Names() => db.Database.SqlQuery<string>($"SELECT username FROM users.users");
    public IQueryable<int> Own() => db.Database.SqlQuery<int>($"SELECT quantity FROM orders.orders");
}
'@
        "$orders/Domain/Orders/Notes.cs"                    = @'
using Todo.Api.Common.Domain;

namespace Todo.Api.Modules.Orders.Domain.Orders;

internal sealed class OpenNote : Entity { public string Text { get; set; } = ""; }

internal sealed class LostNote : Entity { private LostNote() { } }

internal sealed class StrayNote : Entity { private StrayNote() { } }
'@
        "$orders/Database/NoteConfigurations.cs"            = @'
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Todo.Api.Modules.Orders.Domain.Orders;

namespace Todo.Api.Modules.Orders.Database;

internal sealed class OpenNoteConfiguration : IEntityTypeConfiguration<OpenNote>
{
    public void Configure(EntityTypeBuilder<OpenNote> note) => note.ToTable("open_notes", "orders");
}

internal sealed class LostNoteConfiguration : IEntityTypeConfiguration<LostNote>
{
    public void Configure(EntityTypeBuilder<LostNote> note) => note.ToTable("lost_notes");
}

internal sealed class StrayNoteConfiguration : IEntityTypeConfiguration<StrayNote>
{
    public void Configure(EntityTypeBuilder<StrayNote> note) => note.ToTable("stray_notes", "users");
}
'@
    }
    $newFolders = 'Modules\Orders\Helpers', 'Modules\Orders\Contracts', 'Modules\Orders\Features\Orders\ShipOrder', 'Services' | ForEach-Object { Join-Path $plain "src\Todo.Api\$_" }
    New-Item -ItemType Directory -Path $newFolders | Out-Null
    foreach ($file in $misplaced.Keys) { [IO.File]::WriteAllText((Join-Path $plain $file), $misplaced[$file]) }
    # Every known way to switch a check off that hides a mistake from the build, one of each, next to lines that only look like one.
    $switched = [ordered]@{
        'src/Todo.Api/Switches.cs'              = "#nullable disable`n#pragma warning disable RS0030, CS4014`nusing System.Diagnostics.CodeAnalysis;`n`nnamespace Todo.Api;`n`npublic static class Switches`n{`n    [SuppressMessage(`"Usage`", `"CA2016:Planted`")]`n    [SuppressMessage(category: `"Usage`", checkId: `"CA1822`")]`n    [SuppressMessage(checkId: `"CA1305`", category: `"Usage`")]`n    public static string Text() => `"#pragma warning disable CS0618`";`n}`n"
        'tests/Todo.Api.Tests/SkippedTests.cs'  = "#pragma warning disable`nnamespace Todo.Api.Tests;`n`npublic class SkippedTests`n{`n    [Fact(Skip = `"planted`")]`n    public void Skipped() => Assert.Equal(2, new[] { 1, 2 }.Skip(1).Single());`n}`n"
        'src/Todo.Api/Todo.Api.csproj.user'     = '<Project><PropertyGroup><nowarn>RS0030</nowarn></PropertyGroup></Project>'
        'src/Todo.Api/Modules/.editorconfig'    = "[*.cs]`ndotnet_diagnostic.RS0030.severity = none`n"
        'src/Todo.Api/Modules/Extra.props'      = '<Project />'
        'Directory.Build.targets'               = '<Project />'
        'Directory.Build.rsp'                   = '# Planted'
        '.globalconfig'                         = 'is_global = true'
    }
    $off = [ordered]@{ NoWarn = 'RS0030'; WarningsNotAsErrors = 'RS0030'; RunAnalyzers = 'false'; RunAnalyzersDuringBuild = 'False'; EnableNETAnalyzers = 'false'; TreatWarningsAsErrors = 'false'
        CodeAnalysisTreatWarningsAsErrors = 'false'; EnforceCodeStyleInBuild = 'false'; Nullable = 'disable'; AnalysisLevel = 'none'; WarningLevel = '0'; CodeAnalysisRuleSet = 'Planted.ruleset'; RestoreEnableGlobalPackageReference = 'false' }
    $projects = @{}; 'src/Todo.Api/Todo.Api.csproj', 'tests/Todo.Api.Tests/Todo.Api.Tests.csproj' | ForEach-Object { $projects[$_] = [IO.File]::ReadAllText((Join-Path $plain $_)) }
    foreach ($file in $switched.Keys) { [IO.File]::WriteAllText((Join-Path $plain $file), $switched[$file]) }
    [IO.File]::WriteAllText((Join-Path $plain 'src/Todo.Api/Todo.Api.csproj'), $projects['src/Todo.Api/Todo.Api.csproj'].Replace('</Project>',
        '<PropertyGroup>' + (-join ($off.Keys | ForEach-Object { '<{0} Condition="true">{1}</{0}>' -f $_, $off[$_] })) + '</PropertyGroup><ItemGroup><AdditionalFiles Remove="Planted.txt" /><Analyzer Condition="true" Remove="Planted.dll" /><GlobalPackageReference Remove="Planted" /></ItemGroup><Import Project="Planted.txt" Condition="false" /></Project>'))
    [IO.File]::WriteAllText((Join-Path $plain 'tests/Todo.Api.Tests/Todo.Api.Tests.csproj'), $projects['tests/Todo.Api.Tests/Todo.Api.Tests.csproj'].Replace('</Project>',
        '<PropertyGroup><Nullable>enable</Nullable><TreatWarningsAsErrors>true</TreatWarningsAsErrors><AnalysisLevel>latest</AnalysisLevel><RestoreEnableGlobalPackageReference>true</RestoreEnableGlobalPackageReference></PropertyGroup><ItemGroup><PackageReference Remove="Planted" /></ItemGroup></Project>'))
    $wanted = @('nullable', 'RS0030', 'CS4014', 'CA2016', 'CA1822', 'CA1305' | ForEach-Object { "src/Todo.Api/Switches.cs: $_" }) + @('every rule', 'Skip' | ForEach-Object { "tests/Todo.Api.Tests/SkippedTests.cs: $_" }) +
        'src/Todo.Api/Todo.Api.csproj.user: nowarn' + @(@($off.Keys) + 'AdditionalFiles' + 'Analyzer' + 'GlobalPackageReference' + 'Import' | ForEach-Object { "src/Todo.Api/Todo.Api.csproj: $_" }) +
        @(@($switched.Keys)[3..7] | ForEach-Object { "${_}: a second settings file" })
    $output = & { $ErrorActionPreference = 'Continue'; & dotnet test (Join-Path $plain 'Todo.Api.slnx') --nologo --filter 'FullyQualifiedName~ArchitectureTests|FullyQualifiedName~RequestTests' 2>&1 | ForEach-Object { "$_" } }
    Check 'refused: a migration that renames a column, and one that builds a plain index on an existing table, named alone' ("$output" -match '20990101000000_Rename, 20990101000001_PlainIndex: drops, renames' -and "$output" -notmatch '_Initial|_ConcurrentIndex') ($output | Select-String 'error|Rename|Index|Failed|Passed')
    $named = @($output | ForEach-Object { if ($_ -match '^\s*(src/.+): is not in Codex') { $Matches[1] -split ', ' } } | Select-Object -Unique | Sort-Object)
    Check 'refused: a permissions and a policies file that Codex''s gate does not list, named alone' (($named -join '|') -eq 'src/Todo.Api/Modules/Orders/Features/Orders/OrderPolicies.cs|src/Todo.Api/Modules/Orders/Permissions.cs') ($named, ($output | Select-String 'error|Policies|Failed|Passed'))
    $named = @($output | ForEach-Object { if ($_ -match '^\s*(src/.+): switches a build check or a test off') { $Matches[1] -split ', ' } } | Select-Object -Unique)
    $difference = @(Compare-Object $wanted $named | ForEach-Object { "$($_.SideIndicator) $($_.InputObject)" })
    Check 'refused: every known way to switch a build check or a test off, each named with its file, and nothing else' ($difference.Count -eq 0) ($difference, ($output | Select-String 'error|switches a build check'))
    $features = "$orders/Features/Orders"; $broken = [ordered]@{   # the message, and everything it must name
        'uses the inside of another module' = 'Todo.Api.Modules.Orders.Features.Orders.PlantedUsesAnotherModule|Todo.Api.Modules.Orders.Features.Orders.PlantedUsesAnotherModulesRoot'
        'is a contract that uses an entity' = 'Todo.Api.Modules.Orders.Contracts.PlantedContract'
        'uses a module\. Common'            = 'Todo.Api.Common.Web.PlantedCommon'
        'calls another use case'            = 'Todo.Api.Modules.Orders.Features.Orders.PlantedUsesHandler'
        'is outside the agreed layout'      = "src/Todo.Api/Common/Helpers.cs|$orders/Helpers/Planted.cs|$orders/Loose.cs|src/Todo.Api/Services/Thing.cs|src/Todo.Api/Switches.cs"
        'holds no use case'                 = "$features/OrderAnswer.cs"
        'never runs'                        = 'BulkOrderValidator'
        'is public or can be inherited'     = 'Todo.Api.Modules.Orders.Features.Orders.OpenOrderHandler'
        'is an interface with fewer than two implementations' = 'Todo.Api.Modules.Orders.Features.Orders.IOpenOrders'
        'is an entity that other code can create or change'   = 'Todo.Api.Modules.Orders.Domain.Orders.OpenNote'
        'is not in its module''s schema'    = 'LostNote in public|StrayNote in users'
        'runs SQL on another module''s tables' = "$features/ReadUsers.cs on users"
        'a missing value reaches the handler'  = 'BulkOrderCommand {"items":[null]}: items[0]|NoteOrderCommand {}: text'
    }
    foreach ($problem in $broken.Keys) {
        $named = @($output | ForEach-Object { if ($_ -match "^\s*(.+): $problem") { $Matches[1] -split ', ' } } | Select-Object -Unique | Sort-Object)
        Check "refused: what $($problem -replace '\\', ''), named alone" (($named -join '|') -eq $broken[$problem]) ($named, ($output | Select-String "error|$problem"))
    }
    foreach ($file in $misplaced.Keys) { Remove-Item -LiteralPath (Join-Path $plain $file) }; Remove-Item -LiteralPath $newFolders
    foreach ($file in $switched.Keys) { Remove-Item -LiteralPath (Join-Path $plain $file) }; foreach ($file in $projects.Keys) { [IO.File]::WriteAllText((Join-Path $plain $file), $projects[$file]) }
    foreach ($id in $migrationCases.Keys) { Remove-Item -LiteralPath (Join-Path $migrations "$id.cs") }
    foreach ($file in $policies) { Remove-Item -LiteralPath $file }; [IO.File]::WriteAllText($codexGate, $listed)

    # CI: a pull request that weakens its own test-before.ps1 is still judged by the base branch's copy.
    $step = "`$ErrorActionPreference = 'stop'`n" + ((((Get-Content -Raw (Join-Path $root '.github\workflows\test.yml')) -split 'run: \|\r?\n')[1] -split '\r?\n' | ForEach-Object { $_ -replace '^ {10}', '' }) -join "`n")   # as GitHub runs a pwsh step
    [IO.File]::WriteAllText("$plain-step.ps1", $step)
    Invoke-TestGit $plain update-ref refs/remotes/origin/main HEAD
    [IO.File]::WriteAllText($testBefore, "Write-Output 'RESULT: PASS (the weakened copy)'; exit 0`n")
    Invoke-TestGit $plain add -A; Invoke-TestGit $plain commit -qm Change
    $env:BASE = 'main'; $env:REFACTOR = 'false'; $env:GITHUB_STEP_SUMMARY = "$plain-summary.md"
    Push-Location $plain
    try { $output = & { $ErrorActionPreference = 'Continue'; & (Get-Process -Id $PID).Path -NoProfile -ExecutionPolicy Bypass -File "$plain-step.ps1" 2>&1 | ForEach-Object { "$_" } }; $exit = $LASTEXITCODE }
    finally { Pop-Location; $env:BASE = $null; $env:REFACTOR = $null; $env:GITHUB_STEP_SUMMARY = $null }
    Check 'CI: the base branch''s test-before.ps1 judges a pull request that weakens its own' ($exit -eq 1 -and "$output" -match 'NO TEST' -and "$output" -notmatch 'weakened') $output

    if (Test-Docker) {
        # The counter rule's own code, taken from its doc: twenty buyers at once, an order that cannot be filled, a lost connection, and orders that cross.
        $counter = [regex]::Matches(([regex]::Match([IO.File]::ReadAllText((Join-Path $PSScriptRoot '..\docs\stacks\backend\dotnet.md')), '(?ms)^### Counters\r?$.*?(?=^##? )').Value), '(?ms)^```csharp\r?\n(.*?)^```') | ForEach-Object { $_.Groups[1].Value }
        $catalog = 'src/Todo.Api/Modules/Catalog'; $shop = [ordered]@{
            "$catalog/CatalogModule.cs" = @'
using Todo.Api.Modules.Catalog.Contracts;
using Todo.Api.Modules.Catalog.Features.Products;

namespace Todo.Api.Modules.Catalog;

internal static class CatalogModule
{
    public static IServiceCollection AddCatalogModule(this IServiceCollection services) =>
        services.AddScoped<IProductStock, ProductStockProvider>();
}
'@
            "$catalog/Contracts/IProductStock.cs" = @'
namespace Todo.Api.Modules.Catalog.Contracts;

internal interface IProductStock
{
    Task<bool> TakeAsync(Guid productId, int quantity, CancellationToken ct);
}
'@
            "$catalog/Domain/Products/Product.cs" = @'
using Todo.Api.Common.Domain;

namespace Todo.Api.Modules.Catalog.Domain.Products;

internal sealed class Product : Entity
{
    private Product() { }

    public int Stock { get; private set; }

    public static Product Create(int stock) => new() { Stock = stock };
}
'@
            "$catalog/Database/ProductConfiguration.cs" = @'
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Todo.Api.Modules.Catalog.Domain.Products;

namespace Todo.Api.Modules.Catalog.Database;

internal sealed class ProductConfiguration : IEntityTypeConfiguration<Product>
{
    public void Configure(EntityTypeBuilder<Product> product)
    {
        product.ToTable("products", "catalog", table => table.HasCheckConstraint("ck_products_stock", "stock >= 0"));
        product.Property(p => p.Id).ValueGeneratedNever();
        product.Property<uint>("Version").IsRowVersion();
    }
}
'@
            "$catalog/Features/Products/ProductStockProvider.cs" = @"
using Microsoft.EntityFrameworkCore;
using Todo.Api.Common.Database;
using Todo.Api.Modules.Catalog.Contracts;

namespace Todo.Api.Modules.Catalog.Features.Products;

$($counter[0])
"@
            'src/Todo.Api/Modules/Orders/Domain/Orders/OrderItem.cs' = "namespace Todo.Api.Modules.Orders.Domain.Orders;`n`ninternal sealed record OrderItem(Guid ProductId, int Quantity);`n"
            'src/Todo.Api/Modules/Orders/Features/Orders/PlaceOrder.cs' = @"
using Microsoft.EntityFrameworkCore;
using Todo.Api.Common.Auth;
using Todo.Api.Common.Database;
using Todo.Api.Common.Domain;
using Todo.Api.Common.Web;
using Todo.Api.Modules.Catalog.Contracts;
using Todo.Api.Modules.Orders.Domain.Orders;

namespace Todo.Api.Modules.Orders.Features.Orders;

internal sealed record PlaceOrderCommand(IReadOnlyList<OrderItem> Items);

internal sealed record PlaceOrderResponse(Guid Id);

$($counter[1])
internal sealed class PlaceOrderEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("/api/orders", async (PlaceOrderCommand command, PlaceOrderCommandHandler handler, CancellationToken ct) =>
            (await handler.Handle(command, ct)).ToCreated(placed => `$"/api/orders/{placed.Id}"));
}
"@
            'tests/Todo.Api.Tests/CounterTests.cs' = @'
using System.Data.Common;
using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Todo.Api.Common.Database;
using Todo.Api.Modules.Catalog.Domain.Products;

namespace Todo.Api.Tests;

public sealed class CounterTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Twenty_buyers_at_once_all_get_a_piece_while_stock_is_left()
    {
        var product = await AddAsync(stock: 100);
        var (answers, orders) = await BuyAsync(api, 20, _ => [product]);
        Assert.All(answers, answer => Assert.Equal(HttpStatusCode.Created, answer));
        Assert.Equal((80, 20), (await StockAsync(product), orders));
    }

    [Fact]
    public async Task The_last_ten_pieces_go_to_ten_of_twenty_buyers()
    {
        var product = await AddAsync(stock: 10);
        var (answers, orders) = await BuyAsync(api, 20, _ => [product]);
        Assert.Equal(10, answers.Count(answer => answer == HttpStatusCode.Created));
        Assert.Equal(10, answers.Count(answer => answer == HttpStatusCode.Conflict));
        Assert.Equal((0, 10), (await StockAsync(product), orders));
    }

    [Fact]
    public async Task An_order_with_one_item_out_of_stock_takes_nothing()
    {
        Guid[] products = [await AddAsync(stock: 5), await AddAsync(stock: 0)];
        var (answers, orders) = await BuyAsync(api, 1, _ => products);
        Assert.Equal([HttpStatusCode.Conflict], answers);
        Assert.Equal((5, 0), (await StockAsync(products[0]), orders));
    }

    [Fact]
    public async Task Orders_for_the_same_products_in_opposite_order_do_not_deadlock()
    {
        Guid[] products = [await AddAsync(stock: 100), await AddAsync(stock: 100)];
        var deadlocks = new Deadlocks();
        await using var app = With(deadlocks);
        var (answers, _) = await BuyAsync(app, 20, buyer => buyer % 2 == 0 ? products : [products[1], products[0]]);
        Assert.All(answers, answer => Assert.Equal(HttpStatusCode.Created, answer));
        Assert.Equal((80, 80, 0), (await StockAsync(products[0]), await StockAsync(products[1]), deadlocks.Count));
    }

    [Fact]
    public async Task A_connection_lost_before_the_commit_takes_the_stock_once()
    {
        var product = await AddAsync(stock: 5);
        await using var app = With(new LosesFirstCommit());
        var (answers, orders) = await BuyAsync(app, 1, _ => [product]);
        Assert.Equal([HttpStatusCode.Created], answers);
        Assert.Equal((4, 1), (await StockAsync(product), orders));
    }

    private WebApplicationFactory<Program> With(IInterceptor interceptor) =>
        api.WithWebHostBuilder(web => web.ConfigureTestServices(services =>
            services.ConfigureDbContext<AppDbContext>(db => db.AddInterceptors(interceptor))));

    private static async Task<(HttpStatusCode[] Answers, int Orders)> BuyAsync(
        WebApplicationFactory<Program> app, int buyers, Func<int, Guid[]> products)
    {
        var user = Guid.CreateVersion7();
        var client = app.CreateClient();
        client.DefaultRequestHeaders.Add(TestAuthHandler.UserHeader, user.ToString());
        var answers = await Task.WhenAll(Enumerable.Range(0, buyers).Select(buyer => client.PostAsJsonAsync("/api/orders",
            new { items = products(buyer).Select(id => new { productId = id, quantity = 1 }) })));
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return ([.. answers.Select(answer => answer.StatusCode)], await db.Orders.CountAsync(order => order.CustomerId == user));
    }

    private async Task<Guid> AddAsync(int stock)
    {
        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var product = Product.Create(stock);
        db.Products.Add(product);
        await db.SaveChangesAsync();
        return product.Id;
    }

    private async Task<int> StockAsync(Guid id)
    {
        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.Products.Where(product => product.Id == id).Select(product => product.Stock).SingleAsync();
    }

    private sealed class LosesFirstCommit : DbTransactionInterceptor
    {
        private int commits;

        public override ValueTask<InterceptionResult> TransactionCommittingAsync(DbTransaction transaction,
            TransactionEventData eventData, InterceptionResult result, CancellationToken cancellationToken = default) =>
            Interlocked.Increment(ref commits) == 1 ? throw new NpgsqlException("Lost.", new IOException()) : new(result);
    }

    private sealed class Deadlocks : DbCommandInterceptor
    {
        private int count;

        public int Count => count;

        public override Task CommandFailedAsync(
            DbCommand command, CommandErrorEventData eventData, CancellationToken cancellationToken = default)
        {
            if (eventData.Exception is PostgresException { SqlState: PostgresErrorCodes.DeadlockDetected })
                Interlocked.Increment(ref count);
            return Task.CompletedTask;
        }
    }
}
'@
        }
        foreach ($file in $shop.Keys) { $target = Join-Path $plain $file; New-Item -ItemType Directory -Force -Path (Split-Path $target) | Out-Null; [IO.File]::WriteAllText($target, $shop[$file]) }
        $edits = @(
            @('src/Todo.Api/Program.cs', '    .AddOrdersModule();', "    .AddOrdersModule();`nTodo.Api.Modules.Catalog.CatalogModule.AddCatalogModule(builder.Services);"),
            @('src/Todo.Api/Common/Database/AppDbContext.cs', '    public DbSet<Order> Orders', "    public DbSet<Modules.Catalog.Domain.Products.Product> Products => Set<Modules.Catalog.Domain.Products.Product>();`n    public DbSet<Order> Orders"),
            @('src/Todo.Api/Modules/Orders/Domain/Orders/Order.cs', '    public static Order Place(', "    public static Order Place(Guid customerId, IReadOnlyList<OrderItem> items) =>`n        Place(customerId, `"A-1`", items.Sum(item => item.Quantity));`n`n    public static Order Place("),
            @('src/Todo.Api/Modules/Orders/Domain/Orders/OrderErrors.cs', '    public static readonly Error AlreadyCancelled', "    public static Error OutOfStock(Guid productId) =>`n        new(`"Orders.OutOfStock`", `$`"Product {productId} is out of stock.`", ErrorType.Conflict);`n`n    public static readonly Error AlreadyCancelled"))
        foreach ($edit in $edits) { $target = Join-Path $plain $edit[0]; [IO.File]::WriteAllText($target, [IO.File]::ReadAllText($target).Replace($edit[1], $edit[2])) }
        Push-Location $plain
        try {
            $output = & { $ErrorActionPreference = 'Continue'; & dotnet ef migrations add Catalog --project src/Todo.Api --output-dir Common/Database/Migrations 2>&1 | ForEach-Object { "$_" } }
            $output += & { $ErrorActionPreference = 'Continue'; & dotnet test Todo.Api.slnx --nologo --logger 'console;verbosity=normal' --filter 'FullyQualifiedName~CounterTests|FullyQualifiedName~ArchitectureTests' 2>&1 | ForEach-Object { "$_" } }
        } finally { Pop-Location }
        Check 'the counter code in dotnet.md: buyers at once each get a piece while stock is left, never more than there is, and it fits the architecture tests' ($LASTEXITCODE -eq 0 -and
            @($output -match '^\s*Passed .*CounterTests\.').Count -eq 5) ($output -match 'error|Failed|Expected|Actual')

        $output = & $dev start -Dashboard
        Check 'dev.ps1 starts the API' ($LASTEXITCODE -eq 0) $output
        $output = & $dev send user POST api/orders '{"reference":"A-1","quantity":2}'
        Check 'dev.ps1 sends a signed-in request and shows its SQL' ("$output" -match '^HTTP/\S+ 201' -and "$output" -match 'INSERT INTO orders') $output
        $output = & $dev sql 'SELECT reference FROM orders.orders'
        Check 'dev.ps1 reads the database' ("$output" -match 'A-1') $output
        $page = [IO.File]::ReadAllText((Join-Path $root '.dev\dashboard')) | ForEach-Object { 'http://' + (docker port $_ '18888/tcp') }
        for ($i = 0; $i -lt 20 -and "$spans" -notmatch 'INSERT INTO orders'; $i++) { Start-Sleep 1; $spans = curl.exe -s -m 10 "$page/api/telemetry/traces" }   # the API sends them every few seconds
        Check 'dev.ps1 start -Dashboard: the page has the request with its SQL, and no password' ("$spans" -match 'POST /api/orders' -and "$spans" -match 'INSERT INTO orders' -and "$spans" -notmatch 'throwaway-database-only') "$spans".Substring(0, [Math]::Min(2000, "$spans".Length))
        $started = 'container', 'dashboard' | ForEach-Object { [IO.File]::ReadAllText((Join-Path $root ".dev\$_")) }
        $volume = docker inspect $started[0] --format '{{range .Mounts}}{{.Name}}{{end}}'
        & $dev stop
        Check 'dev.ps1 stop removes its database with its volume, and its dashboard' ($volume -and -not (docker volume ls -q --filter "name=$volume") -and -not ($started | Where-Object { docker ps -aq --no-trunc --filter "id=$_" })) ($volume, (docker ps))
        $output = & (Join-Path $root 'deploy.ps1') deploy
        Check 'deploy.ps1 deploys and passes its smoke test' ($LASTEXITCODE -eq 0) $output
        foreach ($line in [IO.File]::ReadAllLines((Join-Path $root '.deploy\settings'))) { $name, $value = $line -split '=', 2; Set-Item "env:$name" $value }
        $sql = { param([string]$user, [string]$command) $ErrorActionPreference = 'Continue'
            $password = if ($user -eq 'api') { $env:API_DB_PASSWORD } else { $env:DB_PASSWORD }
            & docker compose -f (Join-Path $root 'compose.yaml') exec -T -e "PGPASSWORD=$password" db psql -h localhost -U $user -d postgres -At -c $command 2>&1 | ForEach-Object { "$_" } }
        $create = & $sql api 'CREATE TABLE planted (id int)'; $program = & $sql api "COPY orders.orders FROM PROGRAM 'id'"
        Check 'the API''s database role cannot change the schema or run a program on the server' ("$create" -match 'permission denied for schema public' -and "$program" -match 'pg_execute_server_program') ($create, $program)
        # A proxy on the host calls the published port. The limit is 30 a minute, and the first attempt starts an address's minute.
        $attempt = { param([string]$forwardedFor) '{"username":"nobody_here","password":"wrong-password-123"}' | curl.exe -s -o NUL -w '%{http_code}' -H 'Content-Type: application/json' -H "X-Forwarded-For: $forwardedFor" --data-binary '@-' "http://localhost:$env:API_PORT/api/users/login" }
        $limited = @(1..31 | ForEach-Object { & $attempt '203.0.113.9' }); $other = & $attempt '203.0.113.10'; $forged = & $attempt '1.2.3.4, 203.0.113.9'
        Check 'behind a proxy on the host, the sign-in limit counts each client, and a client cannot change its address' ($limited[29] -eq '401' -and $limited[30] -eq '429' -and $other -eq '401' -and $forged -eq '429') "one client: $limited; another: $other; the first with a false address: $forged"
        $output = & (Join-Path $root 'deploy.ps1') backup
        Check 'deploy.ps1 backup writes a dump' ($LASTEXITCODE -eq 0 -and (Get-ChildItem -LiteralPath (Join-Path $root '.deploy\backups') -Filter '*.dump')) $output
        $output = & (Join-Path $root 'deploy.ps1') restore-test
        Check 'deploy.ps1 restore-test restores it, finds the same rows, and passes the smoke test on it' ($LASTEXITCODE -eq 0 -and "$output" -match 'the smoke test passes' -and -not (& $sql postgres "SELECT 1 FROM pg_database WHERE datname = 'restore_test'")) $output
        $smoke = & $sql postgres "SELECT username FROM users.users WHERE username LIKE 'smoke%'"
        Check 'the smoke test signs in as one fixed account, so deploys leave no extra accounts' ("$smoke" -eq 'smoke_check') $smoke
        $current = [IO.File]::ReadAllText((Join-Path $root '.deploy\current'))
        $volumes = @(docker volume ls -q --filter 'name=two-servers-')
        $output = & { $ErrorActionPreference = 'Continue'; & (Get-Process -Id $PID).Path -NoProfile -ExecutionPolicy Bypass -File (Join-Path $root 'tests\two-servers\rehearse.ps1') 2>&1 | ForEach-Object { "$_" } }
        $exit = $LASTEXITCODE; $left = & $sql postgres "SELECT count(*) FROM users.users WHERE username LIKE 'rehearsal%'"
        $kept = @(docker volume ls -q --filter 'name=two-servers-' | Where-Object { $_ -notin $volumes })
        Check 'the second-server rehearsal passes every check, on a clone that leaves this deploy alone and no volume behind' ($exit -eq 0 -and -not $kept -and "$output" -match 'SUMMARY: all passed' -and "$output" -notmatch 'NOT RUN' -and "$left" -eq '0' -and [IO.File]::ReadAllText((Join-Path $root '.deploy\current')) -eq $current) ($output, "rehearsal accounts in this deploy: $left", "volumes left: $kept")
    } else { Write-Output 'NOT RUN: the counter code, dev.ps1 and deploy.ps1 (no Linux containers: Docker is off, or this is a Windows runner)' }
} finally {
    if (Test-Path -LiteralPath $dev) { & $dev stop }
    if (Test-Path -LiteralPath (Join-Path $root '.deploy')) {   # its containers, volumes and image
        $ErrorActionPreference = 'Continue'   # docker reports progress on stderr
        $env:DB_PASSWORD = $env:JWT_SECRET_KEY = 'unused'; docker compose -f (Join-Path $root 'compose.yaml') down -v *> $null
        docker images todo.api -q | ForEach-Object { docker rmi -f $_ *> $null }
    }
    if ($plantedNew -and (Test-Path -LiteralPath (Split-Path $planted))) { Remove-Item -LiteralPath (Split-Path $planted) -Recurse -Force }
    foreach ($folder in $root, $plain, $codexHome, $origin, $fakeBin, $fakeTools, "$fakeTools-10.0", "$fakeTools-11.0", $unreadable, "$plain-none", "$plain-step.ps1", "$plain-summary.md") { if (Test-Path -LiteralPath $folder) { Remove-Item -LiteralPath $folder -Recurse -Force } }
}
Write-Output $(if ($failed) { "SUMMARY: $failed failed" } else { 'SUMMARY: all passed' })
exit [int]($failed -gt 0)
