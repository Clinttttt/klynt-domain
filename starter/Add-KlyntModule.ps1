# Creates every module that .klynt/modules.md lists and the project does not have yet. New-KlyntApi.ps1 runs it for a new project;
# after the owner approved a new line in the list, run it from the project folder:
#   & "<KLYNT_ROOT>\starter\Add-KlyntModule.ps1"
# A module starts as its folder, database context, schema, and two lines in Program.cs. Existing modules are left alone, except that one
# the list now gives an event or later work gets the event tables in its context. The event code itself (starter/events) arrives with the first such module.
[CmdletBinding()]
param([string]$Path = (Get-Location).Path, [switch]$CheckOnly)   # -CheckOnly reads the list and changes nothing
$ErrorActionPreference = 'Stop'
$Path = [IO.Path]::GetFullPath($Path)
$utf8 = New-Object System.Text.UTF8Encoding($false)
$list = Join-Path $Path '.klynt\modules.md'
if (-not (Test-Path -LiteralPath $list)) {
    throw "No module list in $list. Copy $(Join-Path (Split-Path -Parent $PSScriptRoot) 'templates\docs\modules.md') there, add a row for each business area, and show it to the owner. Continue after a yes."
}

$columns = 'Module', 'Owns (tables)', 'Must never go wrong', 'Tells others', 'Listens to', 'Later work'
$rows = @([IO.File]::ReadAllLines($list) | Where-Object { $_ -match '^\s*\|' } | ForEach-Object { , @($_.Trim().Trim('|') -split '\|' | ForEach-Object { $_.Trim() }) })
if ($rows.Count -lt 3 -or ($rows[0] -join '|') -ne ($columns -join '|')) { throw "$list needs one table with the columns: $($columns -join ' | ')." }
function Get-Names([string]$cell) { @($cell -split ',' | ForEach-Object { $_.Trim(' ', '`') } | Where-Object { $_ -and $_ -ne '-' }) }
$wrong = New-Object 'System.Collections.Generic.List[string]'
$modules = @($rows | Select-Object -Skip 2 | ForEach-Object {
    if ($_.Count -ne $columns.Count) { $wrong.Add("'$($_[0])' has $($_.Count) columns, not $($columns.Count)"); return }
    [pscustomobject]@{ Name = $_[0]; Owns = Get-Names $_[1]; Rule = $_[2]; Tells = Get-Names $_[3]; ListensTo = Get-Names $_[4]; Later = $_[5] }
})
foreach ($module in $modules) {
    if ($module.Name -cnotmatch '^[A-Z][A-Za-z0-9]*$') { $wrong.Add("'$($module.Name)' is not a module name: one word in PascalCase, such as Enrollments") }
    if (-not $module.Owns) { $wrong.Add("$($module.Name) owns no table. An area without data of its own belongs to another module") }
    if (-not (Get-Names $module.Rule)) { $wrong.Add("$($module.Name) does not say what must never go wrong") }
    foreach ($table in $module.Owns) { if ($table -cnotmatch '^[a-z][a-z0-9_]*$') { $wrong.Add("$($module.Name) owns '$table': write table names in snake_case") } }
    foreach ($event in @($module.Tells) + $module.ListensTo) { if ($event -cnotmatch '^[A-Z][A-Za-z0-9]*$') { $wrong.Add("$($module.Name) names the event '$event': one word in PascalCase for what happened, such as StudentEnrolled") } }
    foreach ($event in $module.ListensTo) { if (-not ($modules | Where-Object { $_.Name -ne $module.Name -and $_.Tells -ccontains $event })) { $wrong.Add("$($module.Name) listens to $event, which no other module tells") } }
}
foreach ($same in $modules | Group-Object Name | Where-Object Count -gt 1) { $wrong.Add("$($same.Name) is listed twice") }
foreach ($same in $modules | ForEach-Object { $_.Owns } | Group-Object | Where-Object Count -gt 1) { $wrong.Add("the table $($same.Name) has two owners") }
foreach ($same in $modules | ForEach-Object { $_.Tells } | Group-Object | Where-Object Count -gt 1) { $wrong.Add("two modules tell $($same.Name)") }
if (-not ($modules | Where-Object Name -ceq 'Users')) { $wrong.Add('the Users row is missing: keep it, it is the sign-in') }
if ($wrong) { throw "$list needs a correction:`n  $($wrong -join "`n  ")" }
if ($CheckOnly) { return }

$program = Get-ChildItem -Path (Join-Path $Path 'src\*\Program.cs') | Select-Object -First 1
if (-not $program) { throw "No src\*\Program.cs in $Path. Run this in a project made by New-KlyntApi.ps1." }
$api = $program.Directory.Name; $common = ($api -replace '\.Api$', '') + '.Common'
$codex = Join-Path $Path '.codex\config.toml'

# Event code comes with the first module that tells, listens or works later, and with no other project.
$withEvents = @($modules | Where-Object { $_.Tells -or $_.ListensTo -or (Get-Names $_.Later) } | ForEach-Object { $_.Name })
$source = Join-Path $PSScriptRoot 'events'
if ($withEvents -and -not (Test-Path -LiteralPath (Join-Path $Path "src\$common\Events"))) {
    Get-ChildItem -LiteralPath $source -Recurse -File | ForEach-Object {
        $target = Join-Path $Path ($_.FullName.Substring($source.Length + 1) -replace 'Project\.(?=(Common|IntegrationTests)\b)', ($common -replace 'Common$', ''))
        New-Item -ItemType Directory -Force -Path (Split-Path -Parent $target) | Out-Null
        [IO.File]::WriteAllText($target, ([IO.File]::ReadAllText($_.FullName) -replace '(?<![\w.])Project\.(?=(Common|IntegrationTests)\b)', ($common -replace 'Common$', '')), $utf8)
    }
    $text = [IO.File]::ReadAllText($program.FullName)
    $text = ([regex]'(?m)^builder\.Services\.AddUsersModule\(\);$').Replace($text, "builder.Services.AddEvents(typeof(Program).Assembly);`nbuilder.Services.AddUsersModule();", 1)
    $text = $text.Replace("using $common.Database;`n", "using $common.Database;`nusing $common.Events;`n")
    if ($text -notmatch 'AddEvents' -or $text -notmatch "using $([regex]::Escape($common))\.Events;") { throw "Program.cs has changed too much to add the events to it. Add by hand: using $common.Events; and, before the modules, builder.Services.AddEvents(typeof(Program).Assembly);" }
    [IO.File]::WriteAllText($program.FullName, $text, $utf8)
    Write-Output "Added the event code: src/$common/Events, and its line in Program.cs. Read Klynt's docs/architecture/backend/dotnet-events.md before the first event."
}
foreach ($module in $modules) {
    $name = $module.Name; $folder = Join-Path $program.DirectoryName "Modules\$name"
    $events = $withEvents -ccontains $name
    if (Test-Path -LiteralPath $folder) {
        $context = Join-Path $folder "Database\${name}DbContext.cs"; $text = [IO.File]::ReadAllText($context)
        if ($events -and $text -match ': ModuleDbContext\(') {
            [IO.File]::WriteAllText($context, $text.Replace(': ModuleDbContext(', ': EventDbContext(').Replace("using $common.Database;", "using $common.Events;"), $utf8)
            Write-Output "$name now has the event tables in its context. Add their migration: dotnet ef migrations add Events --project src/$api --context ${name}DbContext --output-dir Modules/$name/Database/Migrations"
        }
        continue
    }
    $schema = ($name -creplace '(?<=[a-z0-9])(?=[A-Z])', '_').ToLowerInvariant()
    $files = [ordered]@{
        "${name}Module.cs" = @"
using $api.Modules.$name.Database;
using $common.Database;
using $common.Web;

namespace $api.Modules.$name;

internal static class ${name}Module
{
    public static IServiceCollection Add${name}Module(this IServiceCollection services) =>
        services
            .AddModuleDatabase<${name}DbContext>(Schemas.$name)
            .AddUseCases(typeof(${name}Module));

    public static IEndpointRouteBuilder Map${name}Endpoints(this IEndpointRouteBuilder app) =>
        app.MapEndpoints(typeof(${name}Module));
}
"@
        "Database\${name}DbContext.cs" = @"
using Microsoft.EntityFrameworkCore;
using $common.$(if ($events) { 'Events' } else { 'Database' });

namespace $api.Modules.$name.Database;

internal sealed class ${name}DbContext(DbContextOptions<${name}DbContext> options)
    : $(if ($events) { 'EventDbContext' } else { 'ModuleDbContext' })(options, Schemas.$name);
"@
        'Database\Schemas.cs' = @"
namespace $api.Modules.$name.Database;

internal static class Schemas
{
    public const string $name = "$schema";
}
"@
    }
    New-Item -ItemType Directory -Force -Path (Join-Path $folder 'Database') | Out-Null
    foreach ($file in $files.GetEnumerator()) { [IO.File]::WriteAllText((Join-Path $folder $file.Key), $file.Value.Replace("`r`n", "`n").TrimEnd() + "`n", $utf8) }

    # Program.cs: the using in alphabetical order, the other two lines after the last module's.
    $lines = New-Object 'System.Collections.Generic.List[string]' (, [string[]][IO.File]::ReadAllText($program.FullName).Replace("`r`n", "`n").TrimEnd("`n").Split("`n"))
    $using = "using $api.Modules.$name;"
    $first = $lines.FindIndex([Predicate[string]] { param($line) $line.StartsWith("using $api.Modules.") -and [string]::CompareOrdinal($line, $using) -gt 0 })
    $last = $lines.FindLastIndex([Predicate[string]] { param($line) $line.StartsWith("using $api.Modules.") })
    $lines.Insert($(if ($first -ge 0) { $first } else { $last + 1 }), $using)
    foreach ($wiring in @("builder.Services.Add${name}Module();", '^builder\.Services\.Add\w+Module\(\);$'), @("app.Map${name}Endpoints();", '^app\.Map\w+Endpoints\(\);$')) {
        $after = $lines.FindLastIndex([Predicate[string]] { param($line) $line -match $wiring[1] })
        if ($after -lt 0) { throw "Program.cs has no line like '$($wiring[0])' to put the new module after. Add it by hand." }
        $lines.Insert($after + 1, $wiring[0])
    }
    [IO.File]::WriteAllText($program.FullName, ($lines -join "`n") + "`n", $utf8)

    if (Test-Path -LiteralPath $codex) {   # Codex takes no wildcards, so its owner gate names each module's migrations
        $gate = [IO.File]::ReadAllText($codex); $users = "`"src/$api/Modules/Users`" = `"read`""
        if (-not $gate.Contains($users)) { throw ".codex/config.toml has no line for Modules/Users. Ask the owner to add src/$api/Modules/$name/Database/Migrations there." }
        [IO.File]::WriteAllText($codex, $gate.Replace($users, "$users`n`"src/$api/Modules/$name/Database/Migrations`" = `"read`""), $utf8)
    }
    Write-Output "Created the module $name (schema $schema). After its first entity: dotnet ef migrations add Initial --project src/$api --context ${name}DbContext --output-dir Modules/$name/Database/Migrations"
}
