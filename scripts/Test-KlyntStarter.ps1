# Proves that the starter's build checks work: a new project builds clean, the build refuses every mistake planted below,
# test-before.ps1 sorts three planted tests correctly, and every C# template is built here or named as an exception.
# The owner gate for Codex is tried on Codex itself when it is installed: no model, no sign-in, and a settings folder of its own.
# Then it runs dev.ps1 and deploy.ps1. Needs the .NET 11 SDK and Git; that last part also needs Docker with Linux containers.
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
        public int Explicit() { var one = 1; return one; }   // IDE0008 var instead of the type
        public int Braces(bool yes) { if (yes) return 1; return 2; }   // IDE0011 an if without braces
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
$secondListener = @{
    'src\Todo.Api\Modules\Inventory\Features\Alerts\NoteOrder.cs' = @'
using Todo.Api.Modules.Orders.Contracts;
using Todo.Common.Domain;
using Todo.Common.EventBus;

namespace Todo.Api.Modules.Inventory.Features.Alerts;

internal sealed class NoteOrderCommandHandler
{
    public Result Handle() => Result.Success();
}

internal sealed class OrderPlacedIntegrationEventHandler(NoteOrderCommandHandler handler)
    : IIntegrationEventHandler<OrderPlacedIntegrationEvent>
{
    public Task<Result> Handle(OrderPlacedIntegrationEvent integrationEvent, CancellationToken cancellationToken) =>
        Task.FromResult(handler.Handle());
}
'@
    'tests\Todo.IntegrationTests\Inventory\TwoListenersTests.cs' = @'
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Todo.Api.Modules.Inventory.Database;
using Todo.Api.Modules.Orders.Contracts;
using Todo.IntegrationTests.Common;

namespace Todo.IntegrationTests.Inventory;

public sealed class TwoListenersTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Two_listeners_of_one_module_both_handle_the_event()
    {
        Guid id = Guid.CreateVersion7();
        await api.PublishAsync(new OrderPlacedIntegrationEvent(id, Guid.CreateVersion7(), []));

        await using AsyncServiceScope scope = api.Services.CreateAsyncScope();
        InventoryDbContext db = scope.ServiceProvider.GetRequiredService<InventoryDbContext>();
        Assert.Equal(2, await db.InboxMessages.CountAsync(message => message.EventId == id));
    }
}
'@
}
$placement = [ordered]@{
    "$ordersFeatures\Orders\AdvanceOrder.cs"        = @'
using Todo.Common.Web;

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
using Todo.Common.Web;

namespace Todo.Api.Modules.Orders.Features.Orders;

internal sealed class ListProductsEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("/api/products", () => 1);   // KLYNT004
}
'@
    "$ordersFeatures\OpenReturns\ListReturns.cs"    = @'
using Todo.Common.Web;

namespace Todo.Api.Modules.Orders.Features.OpenReturns;

internal sealed class ListReturnsEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) => app.MapGet("/api/customers/{id:guid}/open-returns", () => 1);
}
'@
    "$ordersFeatures\Orders\ShipOrder\Endpoint.cs"  = @'
using Todo.Common.Web;

namespace Todo.Api.Modules.Orders.Features.Orders.ShipOrder;

internal sealed class ShipOrderEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) => app.MapPost("/api/orders/{id:guid}/ship", () => 1);
}
'@
    "$ordersFeatures\Orders\BuyProducts.cs"         = @'
using Microsoft.EntityFrameworkCore;
using Todo.Api.Modules.Orders.Database;
using Todo.Common.Domain;

namespace Todo.Api.Modules.Orders.Features.Orders;

internal sealed record BuyProductsCommand(string Coupon, decimal Discount, IReadOnlyList<BuyLine> Lines)
{
    public static bool IsSmall(BuyProductsCommand command) => command.Discount * 2 < 10;
}

internal sealed record BuyLine(Guid ProductId, int Quantity, decimal Price, int Stock);

internal sealed class BuyProductsCommandHandler(OrdersDbContext db)
{
    private const string Text = "a += b; BeginTransaction; new Error(";

    public async Task<Result<decimal>> Handle(BuyProductsCommand command, CancellationToken cancellationToken)
    {
        await db.Database.BeginTransactionAsync(cancellationToken);   // KLYNT005
        decimal total = Text.Length;
        foreach (BuyLine line in command.Lines)
        {
            if (line.Stock < line.Quantity)
            {
                return new Error("Orders.NoStock", "Not enough stock.", ErrorType.Conflict);   // KLYNT007
            }

            if (line.Quantity <= 0)
            {
                Error wrong = new("Orders.NoQuantity", "Order at least one.", ErrorType.Conflict);   // KLYNT007
                return wrong;
            }

            total += line.Price * line.Quantity;   // KLYNT006
            if (line.Quantity >= 10)
            {
                total -= line.Price;   // KLYNT006
            }
        }

        decimal left = total - command.Discount;   // KLYNT006
        string label = Text + "-" + command.Coupon;

        if (command.Coupon == "TEN" || command.Coupon == "ten")
        {
            total *= 0.9m;   // KLYNT006
        }

        if (total != 0 && total <= 20)
        {
            total += 4.95m;   // KLYNT006
        }

        await db.Orders.ExecuteUpdateAsync(set => set.SetProperty(order => order.Total, total), cancellationToken);   // KLYNT005
        return total + left + label.Length;
    }
}
'@
    "$ordersFeatures\Orders\ListIds.cs"             = @'
using Microsoft.EntityFrameworkCore;
using Todo.Api.Modules.Orders.Database;

namespace Todo.Api.Modules.Orders.Features.Orders;

internal sealed class ListIdsQueryHandler(OrdersDbContext db)
{
    public async Task<Guid[]> Handle(CancellationToken cancellationToken)
    {
        List<Guid> first =
            await db.Orders.Select(order => order.Id).OrderBy(id => id).Take(10).ToListAsync(cancellationToken);
        return await db.Orders
            .Where(order => first.Contains(order.Id)).Select(order => order.Id)
            .ToArrayAsync(cancellationToken);   // KLYNT008
    }
}
'@
    'src\Todo.Common\Web\Elsewhere.cs'       = @'
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;

namespace Todo.Common.Web;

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
$example = Join-Path $PSScriptRoot '..\starter\example'
function Set-ModuleList([string]$project, [string]$rows) {   # the approved list: the example's, or the Users row and these
    New-Item -ItemType Directory -Force -Path (Join-Path $project '.klynt') | Out-Null
    $text = [IO.File]::ReadAllText((Join-Path $example '.klynt\modules.md'))
    if ($rows) { $text = [regex]::Match($text, '(?s)^.*?\| Users [^\n]+\n').Value + $rows }
    [IO.File]::WriteAllText((Join-Path $project '.klynt\modules.md'), $text)
}
function Add-Example([string]$project) {   # what an agent writes by hand: the modules' code and tests, in the generated folders
    Get-ChildItem -LiteralPath $example -Recurse -File | Where-Object { $_.FullName -notmatch '[\\/]\.klynt[\\/]' } | ForEach-Object {
        $target = Join-Path $project $_.FullName.Substring((Resolve-Path $example).Path.Length + 1).Replace('Project.', 'Todo.')
        New-Item -ItemType Directory -Force -Path (Split-Path $target) | Out-Null
        [IO.File]::WriteAllText($target, [IO.File]::ReadAllText($_.FullName).Replace('Project.', 'Todo.'))
    }
}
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
    # No list, and lists with a mistake: refused with the reason, and nothing is written. The example's list is good.
    $refusedLists = [ordered]@{
        'No module list'            = $null
        'Classes listens to Paid'   = "| Classes | classes | never over its seats | - | Paid | - |`n"
        "'class' is not a module"   = "| class | classes | never over its seats | - | - | - |`n"
        'the table users has two'   = "| Classes | users | never over its seats | - | - | - |`n"
        'Classes owns no table'     = "| Classes | - | never over its seats | - | - | - |`n"
        'does not say what must'    = "| Classes | classes | - | - | - | - |`n"
        'has 3 columns'             = "| Classes | classes | never over its seats |`n"
        'The project name Todo.Api has the name of an entity in it (table todos)' = "| Tasks | todos | x | - | - | - |`n"
        'has the name of its entity' = "| Class | classes | never over its seats | - | - | - |`n"
        'use PostgreSQL''s own schema' = "| PgCatalog | parts | x | - | - | - |`n"
        'write - when there is none' = "| Classes | classes | never over its seats | - | - | none |`n"
        'is not a row'              = "| Classes | classes | never over its seats | - | - | - |`nBilling | invoices | paid once | - | - | - |`n"
        'Classes is listed twice'   = "| Classes | classes | a | - | - | - |`n| Classes | seats | a | - | - | - |`n"
    }
    $accepted = foreach ($reason in $refusedLists.Keys) {
        if ($refusedLists[$reason]) { Set-ModuleList "$root-list" $refusedLists[$reason] } else { New-Item -ItemType Directory -Force -Path "$root-list" | Out-Null }
        $said = try { & $new -Name Todo.Api -Path "$root-list" } catch { "$_" }
        if ("$said" -notmatch [regex]::Escape($reason) -or @(Get-ChildItem -LiteralPath "$root-list" -Recurse -File -Force).Count -gt 1) { "${reason}: $said" }
    }
    Check 'the starter stops before it writes anything when the module list is missing or wrong, and says why' (-not $accepted) $accepted
    Set-ModuleList "$root-list"; New-Item -ItemType Directory -Force -Path "$root-list\.codex" | Out-Null; [IO.File]::WriteAllText("$root-list\.codex\config.toml", 'model = "planted"')
    $said = try { & $new -Name Todo.Api -Path "$root-list" } catch { "$_" }
    Check 'the starter stops before it writes anything when the folder has its own Codex settings' ("$said" -match 'its own \.codex/config\.toml' -and @(Get-ChildItem -LiteralPath "$root-list" -Recurse -File -Force).Count -eq 2) $said
    Remove-Item -LiteralPath "$root-list" -Recurse -Force
    foreach ($project in $root, $plain, $unreadable, "$fakeTools-10.0", "$fakeTools-11.0") { Set-ModuleList $project }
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
    # The list gets a module later: only that one is created, and Program.cs and Codex's gate know it.
    [IO.File]::AppendAllText((Join-Path $plain '.klynt\modules.md'), "| CustomerSupport | tickets | x | - | OrderCancelled | - |`n")
    & (Join-Path $PSScriptRoot '..\starter\Add-KlyntModule.ps1') -Path $plain | Out-Null
    $changed = @(& git -C $plain status --porcelain --untracked-files=all | ForEach-Object { $_.Substring(3) }) -join ' '
    $wired = [IO.File]::ReadAllText((Join-Path $plain 'src\Todo.Api\Program.cs')) -match '(?s)using Todo\.Api\.Modules\.CustomerSupport;\nusing Todo\.Api\.Modules\.Inventory;.*AddOrdersModule\(\);\nbuilder\.Services\.AddCustomerSupportModule\(\);.*MapOrdersEndpoints\(\);\napp\.MapCustomerSupportEndpoints\(\);' -and
        [IO.File]::ReadAllText((Join-Path $plain '.codex\config.toml')).Contains('"src/Todo.Api/Modules/CustomerSupport/Database/Migrations" = "read"')
    Check 'Add-KlyntModule.ps1 creates only the module that is new in the list, and connects it' ($wired -and $changed -eq '.codex/config.toml .klynt/modules.md src/Todo.Api/Program.cs mine.txt src/Todo.Api/Modules/CustomerSupport/CustomerSupportModule.cs src/Todo.Api/Modules/CustomerSupport/Database/CustomerSupportDbContext.cs src/Todo.Api/Modules/CustomerSupport/Database/Schemas.cs') $changed
    Invoke-TestGit $plain checkout -q -- .; Remove-Item -LiteralPath (Join-Path $plain 'src\Todo.Api\Modules\CustomerSupport') -Recurse -Force
    # Something by hand in the way: named before the first file changes, so a second run has nothing half-made to skip.
    $support = Join-Path $plain 'src\Todo.Api\Modules\CustomerSupport'; $program = Join-Path $plain 'src\Todo.Api\Program.cs'; $codexFile = Join-Path $plain '.codex\config.toml'
    $inTheWay = [ordered]@{
        'Program.cs has no line like'      = { [IO.File]::WriteAllText($program, ([IO.File]::ReadAllText($program) -replace 'app\.Map\w+Endpoints\(\);', '')) }
        'the owner gate in .codex/config'  = { [IO.File]::WriteAllText($codexFile, [IO.File]::ReadAllText($codexFile).Replace('"src/Todo.Api/Modules/Users" = "read"', '')) }
        'config.toml'                      = { (Get-Item -LiteralPath $codexFile).IsReadOnly = $true }   # as in Codex's own sandbox
        'Program.cs does not connect it'   = { New-Item -ItemType Directory -Path $support | Out-Null }
    }
    $halfMade = foreach ($reason in $inTheWay.Keys) {
        [IO.File]::AppendAllText((Join-Path $plain '.klynt\modules.md'), "| CustomerSupport | tickets | x | - | - | - |`n"); & $inTheWay[$reason]
        $said = try { & (Join-Path $PSScriptRoot '..\starter\Add-KlyntModule.ps1') -Path $plain } catch { "$_" }
        if ("$said" -notmatch [regex]::Escape($reason) -or (Test-Path -LiteralPath "$support\CustomerSupportModule.cs") -or [IO.File]::ReadAllText($program) -match 'CustomerSupport') { "${reason}: $said" }
        (Get-Item -LiteralPath $codexFile).IsReadOnly = $false; Invoke-TestGit $plain checkout -q -- .; if (Test-Path -LiteralPath $support) { Remove-Item -LiteralPath $support -Recurse -Force }
    }
    Check 'Add-KlyntModule.ps1 changes nothing when Program.cs, the Codex gate or a folder is in the way, and says what to correct' (-not $halfMade) $halfMade
    [IO.File]::AppendAllText((Join-Path $plain '.klynt\modules.md'), "| CustomerSupport | tickets | x | - | - | - |`n")
    $said = foreach ($run in 1, 2) { & (Join-Path $PSScriptRoot '..\starter\Add-KlyntModule.ps1') -Path $plain; Remove-Item -LiteralPath $support -Recurse -Force; Invoke-TestGit $plain checkout -q -- 'src/Todo.Api/Program.cs' }
    $times = [regex]::Matches([IO.File]::ReadAllText($codexFile), 'Modules/CustomerSupport/Database/Migrations').Count
    Check 'Add-KlyntModule.ps1 run again after a folder was removed writes the Codex gate''s line once' ($times -eq 1 -and @("$said" -split 'Created the module CustomerSupport').Count -eq 3) ($times, $said)
    Invoke-TestGit $plain checkout -q -- .
    Add-Example $root; Add-Example $plain
    $output = @(& git -C $plain diff --name-only)
    $grown = 'Catalog/CatalogModule.cs', 'Catalog/Database/CatalogDbContext.cs', 'Inventory/Database/InventoryDbContext.cs', 'Orders/Database/OrdersDbContext.cs', 'Orders/OrdersModule.cs' | ForEach-Object { "src/Todo.Api/Modules/$_" }
    Check 'the example''s modules start as Add-KlyntModule.ps1 creates them, and add only tables, a contract and a job' (-not (Compare-Object $grown $output)) $output
    Invoke-TestGit $plain add -- src tests; Invoke-TestGit $plain commit -qm Example
    $extras = '.github', 'deploy.ps1', 'agent.ps1', 'compose.yaml', 'tests\load', 'tests\two-servers', '.klynt\incidents.md'
    Check 'without -Delivery: no CI, Dependabot, deploy, load tests, second-server rehearsal or incident log' (-not ($extras | Where-Object { Test-Path -LiteralPath (Join-Path $plain $_) })) $extras
    $note = Get-Content -Raw (Join-Path $plain '.klynt\verification.md')
    Check 'without -Delivery: the verification note names none of them' ($note -notmatch 'deploy|CI runs' -and $note -match '## Waits for the owner') $note
    Check 'with -Delivery: all of them, and the note explains them' (-not ($extras | Where-Object { -not (Test-Path -LiteralPath (Join-Path $root $_)) }) -and (Get-Content -Raw (Join-Path $root '.klynt\verification.md')) -match '## Deploy and load') $extras
    $output = Build
    Check 'a new project builds clean' ($LASTEXITCODE -eq 0) ($output | Select-String ': error ')
    $gate = Get-Content -Raw (Join-Path $root '.claude\settings.json') | ConvertFrom-Json
    Check 'the owner gate names this project''s paths' ($gate.permissions.ask -contains 'Edit(/src/Todo.Api/Modules/*/Database/Migrations/**)') $gate

    # The same gate for Codex. It takes no wildcards (an architecture test covers migrations, Permissions.cs and *Policies.cs, below) and protects .codex by itself.
    $claudePaths = @($gate.permissions.ask | ForEach-Object { if ($_ -match '^Edit\(/(.+?)(/\*\*)?\)$') { $Matches[1] } } | Where-Object { $_ -notmatch '\*|^\.codex$' })
    $codexPaths = @([regex]::Matches((Get-Content -Raw (Join-Path $root '.codex\config.toml')), '(?m)^"(.+)" = "read"') | ForEach-Object { $_.Groups[1].Value })
    $difference = Compare-Object $claudePaths @($codexPaths -notmatch '/Migrations$')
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
            $file = Join-Path $plain '.codex\config.toml'; [IO.File]::WriteAllText($file, ((Get-Content -Raw $file) -replace '(?m)^"src/Todo\.Common/Auth".*\r?\n', ''))
            $output = Invoke-Codex $plain sandbox '--' powershell -NoProfile -ExecutionPolicy Bypass -File $probe 'src/Todo.Common/Auth' 'Directory.Packages.props' 'Renamed.props'
            Check 'a path missing from Codex''s gate shows up as writable, and a gated file that is gone as missing' (($output -join '|') -eq 'WRITE src/Todo.Common/Auth|REFUSED Directory.Packages.props|MISSING Renamed.props') $output
        } finally { $env:CODEX_HOME = $before }
    } else { Write-Output 'NOT RUN: the owner gate on Codex itself (codex is not installed)' }

    # agent.ps1 as an unattended run's approval hook: gated work inside the run's folder is approved and recorded; the rest is refused.
    $work = Join-Path $root '.agent-runs\check\work'
    New-Item -ItemType Directory -Force -Path $work | Out-Null
    $requests = [ordered]@{
        'allow a migration edit in the run'  = @{ tool_name = 'Edit'; tool_input = @{ file_path = "$work\src\Todo.Api\Modules\Orders\Database\Migrations\1_A.cs" } }
        'allow dotnet add'                   = @{ tool_name = 'Bash'; tool_input = @{ command = 'dotnet add src/Todo.Api package Humanizer' } }
        'allow dotnet package add'           = @{ tool_name = 'Bash'; tool_input = @{ command = 'dotnet package add Humanizer --project src/Todo.Api --version 3.0.1' } }
        'allow test-before.ps1'              = @{ tool_name = 'Bash'; tool_input = @{ command = 'powershell -NoProfile -ExecutionPolicy Bypass -File test-before.ps1' } }
        'deny the gate''s settings'          = @{ tool_name = 'Edit'; tool_input = @{ file_path = "$work\.claude\settings.json" } }
        'deny Codex''s gate'                  = @{ tool_name = 'Edit'; tool_input = @{ file_path = "$work\.codex\config.toml" } }
        'deny agent.ps1 itself'              = @{ tool_name = 'Edit'; tool_input = @{ file_path = "$work\agent.ps1" } }
        'deny test-before.ps1'               = @{ tool_name = 'Edit'; tool_input = @{ file_path = "$work\test-before.ps1" } }
        'deny BannedSymbols.txt'             = @{ tool_name = 'Write'; tool_input = @{ file_path = "$work\BannedSymbols.txt" } }
        'deny the module list'              = @{ tool_name = 'Write'; tool_input = @{ file_path = "$work\.klynt\modules.md" } }
        'deny Directory.Build.props'         = @{ tool_name = 'Edit'; tool_input = @{ file_path = "$work\Directory.Build.props" } }
        'deny .editorconfig'                 = @{ tool_name = 'Edit'; tool_input = @{ file_path = "$work\.editorconfig" } }
        'deny the CI workflow'               = @{ tool_name = 'Edit'; tool_input = @{ file_path = "$work\.github\workflows\test.yml" } }
        'deny the architecture tests'        = @{ tool_name = 'Edit'; tool_input = @{ file_path = "$work\tests\Todo.ArchitectureTests\RequestTests.cs" } }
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
    Check 'agent.ps1 hook: records only the gated steps it approved' (($record -join '|') -eq 'edit src/Todo.Api/Modules/Orders/Database/Migrations/1_A.cs|run dotnet add src/Todo.Api package Humanizer|run dotnet package add Humanizer --project src/Todo.Api --version 3.0.1') $record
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
    Check 'refused by the build: a second route, a class not named after its file, an address of another area, and a handler with its own transaction, arithmetic, error text or endless list, each on its line, and nothing else' (@($wantedPlacement).Count -eq 15 -and -not $difference) ($difference, ($output | Select-String 'KLYNT00[2-9]'))
    $branches = @($output | Select-String '([^\\/]+\.cs)\(\d+,\d+\): error CA1502' | ForEach-Object { $_.Matches[0].Groups[1].Value } | Select-Object -Unique) -join ' '
    Check 'refused by the build: a handler with more than 8 branches, and no method of the starter or the example' ($branches -eq 'BuyProducts.cs') $branches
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
        'PermissionAuthorization.example.cs' = 'src\Todo.Common\Auth\PermissionAuthorization.cs'
        'Permissions.example.cs'             = 'src\Todo.Api\Modules\Orders\Permissions.cs'
        'Messaging.example.cs'               = 'src\Todo.Common\Messaging\Messaging.cs'
        'ApiBaseController.example.cs'       = 'src\Todo.Common\Web\ApiBaseController.cs'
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
        [IO.File]::WriteAllText($target, [IO.File]::ReadAllText((Join-Path $templates $name)).Replace('Project.', 'Todo.'))
    }
    $permissionTests = Join-Path $root 'tests\Todo.UnitTests\PermissionTests.cs'
    [IO.File]::WriteAllText($permissionTests, @'
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Todo.Api.Modules.Orders;
using Todo.Common.Auth;

namespace Todo.UnitTests;

public sealed class PermissionTests
{
    [Theory]
    [InlineData(ClaimTypes.Role, "Admin", true)]
    [InlineData("roles", "Admin", true)]
    [InlineData("roles", "User", false)]
    [InlineData("roles", "Unknown", false)]
    public async Task Only_a_role_that_holds_the_permission_may_update(string roleType, string role, bool allowed)
    {
        ClaimsPrincipal user = new(new ClaimsIdentity([new Claim(roleType, role)], "Test", ClaimTypes.Name, roleType));
        AuthorizationHandlerContext context = new([new PermissionAuthorizeAttribute(Permissions.Update)], user, resource: null);
        await new PermissionAuthorizationHandler(Permissions.ByRole).HandleAsync(context);
        Assert.Equal(allowed, context.HasSucceeded);
    }
}
'@)
    $packages = Join-Path $root 'Directory.Packages.props'; $project = Join-Path $root 'src\Todo.Common\Todo.Common.csproj'; $rootGate = Join-Path $root '.codex\config.toml'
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
    $product = Join-Path $plain 'src\Todo.Api\Modules\Catalog\Domain\Products\Product.cs'
    # A module that is new since the commit: its tests need its code, so none can be red. With a change to an old module beside it, one must be.
    $noteFiles = [ordered]@{
        'src\Todo.Api\Modules\Notes\Domain\Notes\Note.cs' = "namespace Todo.Api.Modules.Notes.Domain.Notes;`n`ninternal sealed record Note(string Text)`n{`n    public bool IsEmpty => Text.Length == 0;`n}`n"
        'tests\Todo.UnitTests\Notes\NoteTests.cs'           = "using Todo.Api.Modules.Notes.Domain.Notes;`n`nnamespace Todo.UnitTests.Notes;`n`npublic sealed class NoteTests`n{`n    [Fact]`n    public void A_note_without_text_is_empty() => Assert.True(new Note(`"`").IsEmpty);`n}`n"
    }
    foreach ($file in $noteFiles.Keys) { New-Item -ItemType Directory -Force -Path (Split-Path (Join-Path $plain $file)) | Out-Null; [IO.File]::WriteAllText((Join-Path $plain $file), $noteFiles[$file]) }
    $output = & $testBefore
    Check 'test-before: the first tests of a new module pass with a warning, since no old code could fail them' ($LASTEXITCODE -eq 0 -and "$output" -match 'NEW MODULE\s+Notes had no use case' -and "$output" -notmatch 'NO RED TEST') $output
    $oldProduct = [IO.File]::ReadAllText($product); [IO.File]::WriteAllText($product, $oldProduct.Replace('Price = price }', 'Price = decimal.Round(price, 2) }'))
    $output = & $testBefore
    Check 'test-before: a change to an old module beside a new one still needs a red test' ($LASTEXITCODE -eq 1 -and "$output" -match 'NO RED TEST' -and "$output" -notmatch 'NEW MODULE') $output
    [IO.File]::WriteAllText($product, $oldProduct); Remove-Item -LiteralPath (Join-Path $plain 'src\Todo.Api\Modules\Notes'), (Join-Path $plain 'tests\Todo.UnitTests\Notes') -Recurse -Force
    [IO.File]::WriteAllText($product, [IO.File]::ReadAllText($product).Replace('Price = price }', 'Price = decimal.Round(price, 2) }').Replace(
        '    public static Product Create(', "    public bool IsCheap => Price < 1;`n`n    public static Product Create("))
    $productTests = Join-Path $plain 'tests\Todo.UnitTests\Catalog\ProductTests.cs'
    $original = [IO.File]::ReadAllText($productTests)
    $placed = "`n    [Fact]`n    public void A_product_keeps_its_name() => Assert.Equal(`"Pen`", Product.Create(`"Pen`", 1m).Name);`n"
    $others = "`n    [Fact]`n    public void A_price_has_two_decimals() => Assert.Equal(1.23m, Product.Create(`"Pen`", 1.234m).Price);`n" +
        "`n    [Fact]`n    public void A_small_price_is_cheap() => Assert.True(Product.Create(`"Pen`", 0.5m).IsCheap);`n"
    $withTests = { param($added) [IO.File]::WriteAllText($productTests, $original.TrimEnd().TrimEnd('}').TrimEnd() + "`n" + $added + "}`n") }
    & $withTests ($placed + $others)
    $output = & $testBefore; $exit = $LASTEXITCODE
    Check 'test-before: a test that fails on the old code is RED BEFORE' ("$output" -match 'RED BEFORE\s+ProductTests\.A_price_has_two_decimals') $output
    Check 'test-before: a test that passed already is PASSES BEFORE, a warning next to a red test' ("$output" -match 'PASSES BEFORE\s+ProductTests\.A_product_keeps_its_name' -and $exit -eq 0) $output
    Check 'test-before: a test that needs new code is NO BUILD BEFORE, next to the others in its file' ("$output" -match 'NO BUILD BEFORE\s+ProductTests\.A_small_price_is_cheap') $output
    & $withTests $placed
    $output = & $testBefore
    Check 'test-before: a code change whose only new test passed already fails' ($LASTEXITCODE -eq 1 -and "$output" -match 'NO RED TEST') $output
    [IO.File]::WriteAllText($productTests, $original)
    $output = & $testBefore
    Check 'test-before: a code change without a new test fails' ($LASTEXITCODE -eq 1 -and "$output" -match 'NO TEST') $output
    $output = & $testBefore -Refactor
    Check 'test-before: with -Refactor, the same change passes with a warning' ($LASTEXITCODE -eq 0 -and "$output" -match 'NO TEST.*refactor: a warning') $output
    Check 'test-before: the working folder is left as it was' (-not ((& git -C $plain worktree list) -match 'test-before-')) (& git -C $plain worktree list)
    [IO.File]::WriteAllText($productTests, ($original -replace '(?ms)^    \[Fact\].*?^    \}\r?\n', ''))
    $output = & $testBefore
    Check 'test-before: a deleted test method is a REMOVED TEST warning' ("$output" -match 'REMOVED TEST\s+ProductTests\.A_new_product_is_told') $output
    [IO.File]::WriteAllText($productTests, $original)

    # A migration that renames a column breaks the previous version after a rollback, and a plain index on an existing table blocks
    # its writes while it builds. The architecture tests must name both, and not the concurrent index or the first migration.
    $migrations = Join-Path $plain 'src\Todo.Api\Modules\Orders\Database\Migrations'
    $migrationCases = [ordered]@{
        '20990101000000_Rename'          = 'migrationBuilder.RenameColumn(name: "total", schema: "orders", table: "orders", newName: "amount")'
        '20990101000001_PlainIndex'      = 'migrationBuilder.CreateIndex(name: "ix_orders_total", schema: "orders", table: "orders", column: "total")'
        '20990101000002_ConcurrentIndex' = 'migrationBuilder.CreateIndex(name: "ix_orders_status", schema: "orders", table: "orders", column: "status").Annotation("Npgsql:CreatedConcurrently", true)'
    }
    foreach ($id in $migrationCases.Keys) {
        [IO.File]::WriteAllText((Join-Path $migrations "$id.cs"), @"
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Todo.Api.Modules.Orders.Database.Migrations;

[DbContext(typeof(OrdersDbContext))]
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
        'src/Todo.Api/Modules/Orders/Loose.cs' = "namespace Todo.Api.Modules.Orders;`n"
    }
    # One break of each structure rule, next to code that stays allowed: a provider, a use case in a folder of its own, the class behind a contract, SQL on the module's own tables.
    $orders = 'src/Todo.Api/Modules/Orders'; $here = 'namespace Todo.Api.Modules.Orders'
    $misplaced += [ordered]@{
        'src/Todo.Common/Helpers.cs'                        = "namespace Todo.Common;`n"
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
using Todo.Common.Web;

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
using Todo.Common.Web;

namespace Todo.Api.Modules.Orders.Features.Orders;

internal sealed record NoteOrderCommand(string Text);

internal sealed class NoteOrderEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("/api/orders/note", (NoteOrderCommand command) => command.Text.Length);
}
'@
        "$orders/Contracts/OrderLostIntegrationEvent.cs"    = "using Todo.Common.EventBus;`n`n$here.Contracts;`n`ninternal sealed record OrderLostIntegrationEvent(Guid Id) : IntegrationEvent(Id);`n"
        "$orders/Domain/Orders/OrderForgotten.cs"           = "using Todo.Common.Domain;`n`n$here.Domain.Orders;`n`n[EventName(`"orders.forgotten`")]`ninternal sealed record OrderForgotten : DomainEvent;`n"
        "$orders/Features/Orders/ForgetOrder.cs"            = @'
using Todo.Api.Modules.Catalog.Contracts;
using Todo.Api.Modules.Orders.Domain.Orders;
using Todo.Common.Domain;
using Todo.Common.EventBus;
using Todo.Common.Outbox;

namespace Todo.Api.Modules.Orders.Features.Orders;

internal sealed class ForgetOrderHandler(IEventBus eventBus) : IDomainEventHandler<OrderForgotten>
{
    public Task<Result> Handle(OrderForgotten domainEvent, CancellationToken cancellationToken) =>
        eventBus.PublishAsync(new ProductCreatedIntegrationEvent(domainEvent.Id, domainEvent.Id), cancellationToken);
}

internal sealed class ProductCreatedIntegrationEventHandler : IIntegrationEventHandler<ProductCreatedIntegrationEvent>
{
    public Task<Result> Handle(ProductCreatedIntegrationEvent integrationEvent, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Success());
}
'@
        'src/Todo.Api/Modules/Catalog/Features/Products/RefreshPrices.cs' = @'
using Todo.Common.Background;
using Todo.Common.Domain;

namespace Todo.Api.Modules.Catalog.Features.Products;

internal sealed class RefreshPricesCommandHandler;

internal sealed class RefreshPricesJob(IServiceScopeFactory scopes, ILogger<RefreshPricesJob> logger)
    : TimedJob(scopes, TimeSpan.FromMinutes(1), logger)
{
    protected override Task<Result> RunOnceAsync(IServiceProvider services, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Success());
}

internal sealed class RefreshPricesWatch : BackgroundService
{
    protected override Task ExecuteAsync(CancellationToken stoppingToken) => Task.CompletedTask;
}
'@
        'src/Todo.Api/Modules/Stray/Features/Strays/AddStray.cs' = "namespace Todo.Api.Modules.Stray.Features.Strays;`n`ninternal sealed class AddStrayCommandHandler;`n"
        'src/Todo.Api/Modules/Stray/StrayModule.cs'         = "namespace Todo.Api.Modules.Stray;`n`ninternal static class StrayModule;`n"
        "$orders/Database/ReadUsers.cs"                     = @'
using Microsoft.EntityFrameworkCore;

namespace Todo.Api.Modules.Orders.Database;

internal sealed class ReadUsers(OrdersDbContext db)
{
    public IQueryable<string> Names() => db.Database.SqlQuery<string>($"SELECT username FROM users.users");
    public IQueryable<int> Own() => db.Database.SqlQuery<int>($"SELECT count(*) FROM orders.orders");
}
'@
        "$orders/Domain/Orders/Notes.cs"                    = @'
using Todo.Common.Domain;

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
    public void Configure(EntityTypeBuilder<OpenNote> note) => note.ToTable("open_notes");
}

internal sealed class LostNoteConfiguration : IEntityTypeConfiguration<LostNote>
{
    public void Configure(EntityTypeBuilder<LostNote> note) => note.ToTable("lost_notes", "public");
}

internal sealed class StrayNoteConfiguration : IEntityTypeConfiguration<StrayNote>
{
    public void Configure(EntityTypeBuilder<StrayNote> note) => note.ToTable("stray_notes", "users");
}
'@
    }
    $moduleList = Join-Path $plain '.klynt\modules.md'; $approved = [IO.File]::ReadAllText($moduleList)
    [IO.File]::WriteAllText($moduleList, $approved + "| Lost | losts | x | - | - | - |`n")
    $newFolders = 'Modules\Stray', 'Modules\Stray\Features', 'Modules\Stray\Features\Strays', 'Modules\Orders\Helpers', 'Modules\Orders\Features\Orders\ShipOrder', 'Services' | ForEach-Object { Join-Path $plain "src\Todo.Api\$_" }
    New-Item -ItemType Directory -Path $newFolders | Out-Null
    foreach ($file in $misplaced.Keys) { [IO.File]::WriteAllText((Join-Path $plain $file), $misplaced[$file]) }
    # Every known way to switch a check off that hides a mistake from the build, one of each, next to lines that only look like one.
    $switched = [ordered]@{
        'src/Todo.Api/Switches.cs'              = "#nullable disable`n#pragma warning disable RS0030, CS4014`nusing System.Diagnostics.CodeAnalysis;`n`nnamespace Todo.Api;`n`npublic static class Switches`n{`n    [SuppressMessage(`"Usage`", `"CA2016:Planted`")]`n    [SuppressMessage(category: `"Usage`", checkId: `"CA1822`")]`n    [SuppressMessage(checkId: `"CA1305`", category: `"Usage`")]`n    public static string Text() => `"#pragma warning disable CS0618`";`n}`n"
        'tests/Todo.UnitTests/SkippedTests.cs'  = "#pragma warning disable`nnamespace Todo.UnitTests;`n`npublic class SkippedTests`n{`n    [Fact(Skip = `"planted`")]`n    public void Skipped() => Assert.Equal(2, new[] { 1, 2 }.Skip(1).Single());`n}`n"
        'src/Todo.Api/Todo.Api.csproj.user'     = '<Project><PropertyGroup><nowarn>RS0030</nowarn></PropertyGroup></Project>'
        'src/Todo.Api/Modules/.editorconfig'    = "[*.cs]`ndotnet_diagnostic.RS0030.severity = none`n"
        'src/Todo.Api/Modules/Extra.props'      = '<Project />'
        'Directory.Build.targets'               = '<Project />'
        'Directory.Build.rsp'                   = '# Planted'
        '.globalconfig'                         = 'is_global = true'
    }
    $off = [ordered]@{ NoWarn = 'RS0030'; WarningsNotAsErrors = 'RS0030'; RunAnalyzers = 'false'; RunAnalyzersDuringBuild = 'False'; EnableNETAnalyzers = 'false'; TreatWarningsAsErrors = 'false'
        CodeAnalysisTreatWarningsAsErrors = 'false'; EnforceCodeStyleInBuild = 'false'; Nullable = 'disable'; AnalysisLevel = 'none'; WarningLevel = '0'; CodeAnalysisRuleSet = 'Planted.ruleset'; RestoreEnableGlobalPackageReference = 'false' }
    $projects = @{}; 'src/Todo.Api/Todo.Api.csproj', 'tests/Todo.UnitTests/Todo.UnitTests.csproj' | ForEach-Object { $projects[$_] = [IO.File]::ReadAllText((Join-Path $plain $_)) }
    foreach ($file in $switched.Keys) { [IO.File]::WriteAllText((Join-Path $plain $file), $switched[$file]) }
    [IO.File]::WriteAllText((Join-Path $plain 'src/Todo.Api/Todo.Api.csproj'), $projects['src/Todo.Api/Todo.Api.csproj'].Replace('</Project>',
        '<PropertyGroup>' + (-join ($off.Keys | ForEach-Object { '<{0} Condition="true">{1}</{0}>' -f $_, $off[$_] })) + '</PropertyGroup><ItemGroup><AdditionalFiles Remove="Planted.txt" /><Analyzer Condition="true" Remove="Planted.dll" /><GlobalPackageReference Remove="Planted" /></ItemGroup><Import Project="Planted.txt" Condition="false" /></Project>'))
    [IO.File]::WriteAllText((Join-Path $plain 'tests/Todo.UnitTests/Todo.UnitTests.csproj'), $projects['tests/Todo.UnitTests/Todo.UnitTests.csproj'].Replace('</Project>',
        '<PropertyGroup><Nullable>enable</Nullable><TreatWarningsAsErrors>true</TreatWarningsAsErrors><AnalysisLevel>latest</AnalysisLevel><RestoreEnableGlobalPackageReference>true</RestoreEnableGlobalPackageReference></PropertyGroup><ItemGroup><PackageReference Remove="Planted" /></ItemGroup></Project>'))
    $wanted = @('nullable', 'RS0030', 'CS4014', 'CA2016', 'CA1822', 'CA1305' | ForEach-Object { "src/Todo.Api/Switches.cs: $_" }) + @('every rule', 'Skip' | ForEach-Object { "tests/Todo.UnitTests/SkippedTests.cs: $_" }) +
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
        'calls another use case'            = 'Todo.Api.Modules.Orders.Features.Orders.PlantedUsesHandler'
        'is outside the agreed layout'      = "$orders/Helpers/Planted.cs|$orders/Loose.cs|src/Todo.Api/Services/Thing.cs|src/Todo.Api/Switches.cs|src/Todo.Common/Helpers.cs"
        'holds no use case'                 = "$features/OrderAnswer.cs"
        'never runs'                        = 'BulkOrderValidator'
        'is public or can be inherited'     = 'Todo.Api.Modules.Orders.Features.Orders.OpenOrderHandler'
        'is an interface with fewer than two implementations' = 'Todo.Api.Modules.Orders.Features.Orders.IOpenOrders'
        'is an entity that other code can create or change'   = 'Todo.Api.Modules.Orders.Domain.Orders.OpenNote'
        'is not in its module''s schema'    = 'LostNote in public|StrayNote in users'
        'runs SQL on another module''s tables' = "$orders/Database/ReadUsers.cs on users"
        'is a difference between the modules' = 'Lost only in the list|Stray only in the code'
        'is a table that'                    = 'Orders: lost_notes|Orders: open_notes|Orders: stray_notes'
        'is not in this module''s row'       = 'Catalog works later in RefreshPricesJob|Catalog works later in RefreshPricesWatch|Orders listens to ProductCreated|Orders tells OrderLost'
        'is an event that does nothing'      = 'OrderForgotten without a sender|OrderLostIntegrationEvent without a listener|OrderLostIntegrationEvent without a sender'
        'is not where others look for it'    = 'ForgetOrderHandler|OrderForgotten'
        'publishes an event before its change is stored' = 'Todo.Api.Modules.Orders.Features.Orders.ForgetOrderHandler'
        'has use cases and no tests of its own' = 'Stray'
        'is not set up'                      = 'CatalogDbContext without a migration for its last change|OrdersDbContext without a migration for its last change|Stray without its lines in Program.cs|Stray without one database context|UsersDbContext without a migration for its last change'   # the planted Nullable=disable changes every text column
        'a missing value reaches the handler'  = 'BulkOrderCommand {"items":[null]}: items[0]|NoteOrderCommand {}: text'
    }
    foreach ($problem in $broken.Keys) {
        $named = @($output | ForEach-Object { if ($_ -match "^\s*(.+): $problem") { $Matches[1] -split ', ' } } | Select-Object -Unique | Sort-Object)
        Check "refused: what $($problem -replace '\\', ''), named alone" (($named -join '|') -eq $broken[$problem]) ($named, ($output | Select-String "error|$problem"))
    }
    foreach ($file in $misplaced.Keys) { Remove-Item -LiteralPath (Join-Path $plain $file) }; Remove-Item -LiteralPath ($newFolders | Sort-Object Length -Descending); [IO.File]::WriteAllText($moduleList, $approved)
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
        # A new project with modules that have no table yet, before anyone wrote code in it.
        Set-ModuleList "$root-new" "| Enrollments | enrollments, classes | a class is never over its seats | - | - | - |`n| CustomerBilling | invoices | a payment counts once | - | - | - |`n| Library | loans | a book is lent once | - | - | - |`n"
        & $new -Name School -Path "$root-new" | Out-Null
        $output = & { $ErrorActionPreference = 'Continue'; & dotnet test (Join-Path "$root-new" 'School.slnx') --nologo 2>&1 | ForEach-Object { "$_" } }
        $school = { [IO.File]::ReadAllText((Join-Path "$root-new" 'src\School\Program.cs')) -match 'AddEvents'; Test-Path -LiteralPath (Join-Path "$root-new" 'src\School.Common\EventBus'); [IO.File]::ReadAllText((Join-Path "$root-new" 'src\School\Modules\Enrollments\Database\EnrollmentsDbContext.cs')) -match ': EventDbContext\('; [IO.File]::ReadAllText((Join-Path "$root-new" 'src\School\Modules\Library\Database\LibraryDbContext.cs')) -match ': EventDbContext\(' }
        Check 'a new project passes all its tests before its first use case, without event code when no module has events' ($LASTEXITCODE -eq 0 -and @($output -match '^Passed!').Count -eq 3 -and "$(& $school)" -eq 'False False False False') ((& $school), ($output | Select-String ': error |Failed|Error Message' -Context 0, 3))
        Set-ModuleList "$root-new" "| Enrollments | enrollments, classes | a class is never over its seats | EnrollmentConfirmed | - | - |`n| CustomerBilling | invoices | a payment counts once | - | EnrollmentConfirmed | - |`n| Library | loans | a book is lent once | - | - | - |`n"
        $said = & (Join-Path $PSScriptRoot '..\starter\Add-KlyntModule.ps1') -Path "$root-new"
        $output = & { $ErrorActionPreference = 'Continue'; & dotnet test (Join-Path "$root-new" 'School.slnx') --nologo 2>&1 | ForEach-Object { "$_" } }
        Check 'a project gets the event code when its list gets the first event, only in the modules that have one, and still passes' ($LASTEXITCODE -eq 0 -and @($output -match '^Passed!').Count -eq 3 -and "$(& $school)" -eq 'True True True False' -and "$said" -match 'Enrollments now has the event tables') ($said, (& $school), ($output | Select-String ': error |Failed|Error Message' -Context 0, 3))
        foreach ($file in $secondListener.Keys) { New-Item -ItemType Directory -Force -Path (Split-Path (Join-Path $root $file)) | Out-Null; [IO.File]::WriteAllText((Join-Path $root $file), $secondListener[$file]) }
        $output = & { $ErrorActionPreference = 'Continue'; & dotnet test (Join-Path $root 'Todo.Api.slnx') --nologo 2>&1 | ForEach-Object { "$_" } }
        foreach ($file in $secondListener.Keys) { Remove-Item -LiteralPath (Join-Path $root $file) }
        Check 'the example passes all its tests, and two listeners of one module both get the event' ($LASTEXITCODE -eq 0 -and @($output -match '^Passed!').Count -eq 3) ($output | Select-String ': error |Failed|Error Message' -Context 0, 3)
        $output = & $dev start -Dashboard
        Check 'dev.ps1 starts the API' ($LASTEXITCODE -eq 0) $output
        $output = & $dev send admin POST api/products '{"name":"Pen","price":2.5}'; $id = [regex]::Match("$output", '"id":"([^"]+)"').Groups[1].Value
        Check 'dev.ps1 sends a signed-in request and shows its SQL' ("$output" -match '^HTTP/\S+ 201' -and "$output" -match 'INSERT INTO catalog' -and "$output" -notmatch 'AND attempts ') $output
        for ($i = 0; $i -lt 20 -and "$restocked" -notmatch '^HTTP/\S+ 204'; $i++) { Start-Sleep 1; $restocked = & $dev send admin POST api/inventory/restock "{`"productId`":`"$id`",`"quantity`":5}" }
        $ordered = & $dev send user POST api/orders "{`"requestId`":`"$([guid]::NewGuid())`",`"items`":[{`"productId`":`"$id`",`"quantity`":2}]}"
        for ($i = 0; $i -lt 20 -and "$output" -notmatch 'Confirmed'; $i++) { Start-Sleep 1; $output = & $dev sql 'SELECT status FROM orders.orders' }
        Check 'dev.ps1 reads the database, where the events between the modules have confirmed the order' ("$ordered" -match '^HTTP/\S+ 201' -and "$output" -match 'Confirmed') ($restocked, $ordered, $output)
        $page = [IO.File]::ReadAllText((Join-Path $root '.dev\dashboard')) | ForEach-Object { 'http://' + (docker port $_ '18888/tcp') }
        for ($i = 0; $i -lt 20 -and -not ("$spans" -match 'INSERT INTO orders' -and "$spans" -match 'orders\.order-placed'); $i++) { Start-Sleep 1; $spans = curl.exe -s -m 10 "$page/api/telemetry/traces" }   # the API sends them every few seconds
        Check 'dev.ps1 start -Dashboard: the page has the request with its SQL and the event it caused, no password, and not the worker''s look for events every second' ("$spans" -match 'orders\.order-placed' -and "$spans" -match 'POST /api/orders' -and "$spans" -match 'INSERT INTO orders' -and "$spans" -notmatch 'throwaway-database-only|AND attempts ') "$spans".Substring(0, [Math]::Min(2000, "$spans".Length))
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
        Check 'deploy.ps1 restore-test restores it, finds the same rows, and passes the smoke test on it with background work paused' ($LASTEXITCODE -eq 0 -and [IO.File]::ReadAllText((Join-Path $root 'deploy.ps1')) -match 'run -d .*-e BackgroundWork__Paused=true' -and "$output" -match 'the smoke test passes' -and -not (& $sql postgres "SELECT 1 FROM pg_database WHERE datname = 'restore_test'")) $output
        $smoke = & $sql postgres "SELECT username FROM users.users WHERE username LIKE 'smoke%'"
        Check 'the smoke test signs in as one fixed account, so deploys leave no extra accounts' ("$smoke" -eq 'smoke_check') $smoke
        $current = [IO.File]::ReadAllText((Join-Path $root '.deploy\current'))
        $volumes = @(docker volume ls -q --filter 'name=two-servers-')
        $output = & { $ErrorActionPreference = 'Continue'; & (Get-Process -Id $PID).Path -NoProfile -ExecutionPolicy Bypass -File (Join-Path $root 'tests\two-servers\rehearse.ps1') 2>&1 | ForEach-Object { "$_" } }
        $exit = $LASTEXITCODE; $left = & $sql postgres "SELECT count(*) FROM users.users WHERE username LIKE 'rehearsal%'"
        $kept = @(docker volume ls -q --filter 'name=two-servers-' | Where-Object { $_ -notin $volumes })
        Check 'the second-server rehearsal passes every check, on a clone that leaves this deploy alone and no volume behind' ($exit -eq 0 -and -not $kept -and "$output" -match 'SUMMARY: all passed' -and "$output" -notmatch 'NOT RUN' -and "$left" -eq '0' -and [IO.File]::ReadAllText((Join-Path $root '.deploy\current')) -eq $current) ($output, "rehearsal accounts in this deploy: $left", "volumes left: $kept")
    } else { Write-Output 'NOT RUN: dev.ps1 and deploy.ps1 (no Linux containers: Docker is off, or this is a Windows runner)' }
} finally {
    if (Test-Path -LiteralPath $dev) { & $dev stop }
    if (Test-Path -LiteralPath (Join-Path $root '.deploy')) {   # its containers, volumes and image
        $ErrorActionPreference = 'Continue'   # docker reports progress on stderr
        $env:DB_PASSWORD = $env:JWT_SECRET_KEY = 'unused'; docker compose -f (Join-Path $root 'compose.yaml') down -v *> $null
        docker images todo.api -q | ForEach-Object { docker rmi -f $_ *> $null }
    }
    if ($plantedNew -and (Test-Path -LiteralPath (Split-Path $planted))) { Remove-Item -LiteralPath (Split-Path $planted) -Recurse -Force }
    foreach ($folder in $root, "$root-new", $plain, $codexHome, $origin, $fakeBin, $fakeTools, "$fakeTools-10.0", "$fakeTools-11.0", $unreadable, "$plain-none", "$plain-step.ps1", "$plain-summary.md") { if (Test-Path -LiteralPath $folder) { Remove-Item -LiteralPath $folder -Recurse -Force } }
}
Write-Output $(if ($failed) { "SUMMARY: $failed failed" } else { 'SUMMARY: all passed' })
exit [int]($failed -gt 0)
