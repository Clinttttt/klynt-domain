# Creates every module that .klynt/modules.md lists and the project does not have yet. New-KlyntApi.ps1 runs it for a new project;
# after the owner approved a new line in the list, run it from the project folder:
#   & "<KLYNT_ROOT>\starter\Add-KlyntModule.ps1"
# A module starts as its folder, database context, schema, and two lines in Program.cs. Existing modules are left alone, except that one
# the list now gives an event or later work gets the event tables in its context. The event code itself (starter/events) arrives with the first such module.
[CmdletBinding()]
param([string]$Path = (Get-Location).Path, [switch]$CheckOnly, [string]$ProjectName)   # -CheckOnly reads the list and changes nothing; -ProjectName is the name a new project will get
$ErrorActionPreference = 'Stop'
$Path = [IO.Path]::GetFullPath($Path)
$utf8 = New-Object System.Text.UTF8Encoding($false)
$list = Join-Path $Path '.klynt\modules.md'
if (-not (Test-Path -LiteralPath $list)) {
    throw "No module list in $list. Copy $(Join-Path (Split-Path -Parent $PSScriptRoot) 'templates\docs\modules.md') there, add a row for each business area, and show it to the owner. Continue after a yes."
}

$columns = 'Module', 'Owns (tables)', 'Must never go wrong', 'Tells others', 'Listens to', 'Later work'
$text = @([IO.File]::ReadAllLines($list) | ForEach-Object { $_.Trim() })
$rows = @($text | Where-Object { $_.StartsWith('|') } | ForEach-Object { , @($_.Trim('|') -split '\|' | ForEach-Object { $_.Trim() }) })
if ($rows.Count -lt 3 -or ($rows[0] -join '|') -ne ($columns -join '|') -or ($rows[1] -join '') -notmatch '^[-: ]+$') { throw "$list needs one table with the columns $($columns -join ' | '), a row of | --- | under them, and a row for each module." }
function Get-Names([string]$cell) { @($cell -split ',' | ForEach-Object { $_.Trim(' ', '`') } | Where-Object { $_ -and $_ -ne '-' }) }
$wrong = New-Object 'System.Collections.Generic.List[string]'
for ($i = 1; $i -lt $text.Count; $i++) { if ($text[$i] -and -not $text[$i].StartsWith('|') -and $text[$i - 1].StartsWith('|')) { $wrong.Add("the line under the table, '$($text[$i])', is not a row: start it with |, or leave a line empty before it") } }
function Get-Schema([string]$name) { ($name -creplace '(?<=[a-z0-9])(?=[A-Z])', '_').ToLowerInvariant() }
function Find-EntityTable([string]$name, [string[]]$tables) { $one = Get-Schema $name; $tables | Where-Object { $_ -in "${one}s", "${one}es", "$($one -replace 'y$')ies" } | Select-Object -First 1 }
$modules = @($rows | Select-Object -Skip 2 | ForEach-Object {
    if ($_.Count -ne $columns.Count) { $wrong.Add("'$($_[0])' has $($_.Count) columns, not $($columns.Count)"); return }
    [pscustomobject]@{ Name = $_[0]; Owns = Get-Names $_[1]; Rule = $_[2]; Tells = Get-Names $_[3]; ListensTo = Get-Names $_[4]; Later = $_[5] }
})
foreach ($module in $modules) {
    if ($module.Name -cnotmatch '^[A-Z][A-Za-z0-9]*$') { $wrong.Add("'$($module.Name)' is not a module name: one word in PascalCase, such as Enrollments") }
    $one = Get-Schema $module.Name; $entity = Find-EntityTable $module.Name $module.Owns
    if ($entity) { $wrong.Add("$($module.Name) has the name of its entity (table $entity), which does not compile. Name the module in the plural or after its area") }
    if ($one -match '^(public|pg_.*|information_schema)$') { $wrong.Add("$($module.Name) would use PostgreSQL's own schema ${one}: choose another name") }
    if ($module.Later -match '^(none|no|nothing|n/?a|\W{1,3})$' -and $module.Later -ne '-') { $wrong.Add("$($module.Name) has '$($module.Later)' as later work: write - when there is none") }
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
foreach ($part in $ProjectName -split '\.') {
    $entity = Find-EntityTable $part ($modules | ForEach-Object { $_.Owns })
    if ($entity) { throw "The project name $ProjectName has the name of an entity in it (table $entity), and the code then reads $part as the namespace, not as the class. Name the project after the business or the product." }
}
if ($CheckOnly) { return }

$program = Get-ChildItem -Path (Join-Path $Path 'src\*\Program.cs') | Where-Object { Test-Path -LiteralPath (Join-Path $_.DirectoryName 'Modules\Users') } | Select-Object -First 1
if (-not $program) { throw "No src\*\Program.cs beside a Modules\Users in $Path. Run this in a project made by New-KlyntApi.ps1." }
$api = $program.Directory.Name; $common = ($api -replace '\.Api$', '') + '.Common'
$codex = Join-Path $Path '.codex\config.toml'; $gateLine = "`"src/$api/Modules/Users`" = `"read`""
$lines = New-Object 'System.Collections.Generic.List[string]' (, [string[]][IO.File]::ReadAllText($program.FullName).Replace("`r`n", "`n").TrimEnd("`n").Split("`n"))
$addLine = '^builder\.Services\.Add\w+Module\(.*\);$'; $mapLine = '^app\.Map\w+Endpoints\(.*\);$'
function Find-Line([string]$pattern, [switch]$Last) { if ($Last) { $lines.FindLastIndex([Predicate[string]] { param($line) $line -match $pattern }) } else { $lines.FindIndex([Predicate[string]] { param($line) $line -match $pattern }) } }
function Add-Using([string]$using, [string]$group) {   # in alphabetical order among the usings that start the same
    $after = $lines.FindIndex([Predicate[string]] { param($line) $line.StartsWith($group) -and [string]::CompareOrdinal($line, $using) -gt 0 })
    $lines.Insert($(if ($after -ge 0) { $after } else { $lines.FindLastIndex([Predicate[string]] { param($line) $line.StartsWith($group) }) + 1 }), $using)
}

# Event code comes with the first module that tells, listens or works later, and with no other project.
$withEvents = @($modules | Where-Object { $_.Tells -or $_.ListensTo -or (Get-Names $_.Later) } | ForEach-Object { $_.Name })
$source = Join-Path $PSScriptRoot 'events'
$oldEvents = Test-Path -LiteralPath (Join-Path $Path "src\$common\Events")   # the one folder for all event code, in projects made before it was split
$missing = @($modules | Where-Object { -not (Test-Path -LiteralPath (Join-Path $program.DirectoryName "Modules\$($_.Name)")) } | ForEach-Object { $_.Name })

# Everything that would stop the work halfway is checked before the first file changes.
if ($missing -or $withEvents) { foreach ($needed in $addLine, $mapLine) { if ((Find-Line $needed) -lt 0) { $wrong.Add("Program.cs has no line like $needed, so there is no place for the new lines") } } }
if ($missing -and (Test-Path -LiteralPath $codex) -and -not [IO.File]::ReadAllText($codex).Contains($gateLine)) { $wrong.Add("the owner gate in .codex/config.toml has no line $gateLine, so the new module's migrations cannot be added after it") }
foreach ($name in $modules | ForEach-Object { $_.Name } | Where-Object { $_ -notin $missing }) {
    if ((Find-Line "\.Add${name}Module\(") -lt 0 -or (Find-Line "\.Map${name}Endpoints\(") -lt 0) { $wrong.Add("the folder Modules/$name exists, and Program.cs does not connect it: add builder.Services.Add${name}Module(); and app.Map${name}Endpoints();, or remove the folder to have it created") }
    if ($withEvents -ccontains $name -and -not (Test-Path -LiteralPath (Join-Path $program.DirectoryName "Modules\$name\Database\${name}DbContext.cs"))) { $wrong.Add("Modules/$name has events in the list and no Database/${name}DbContext.cs to add their tables to") }
}
if ($wrong) { throw "Nothing was changed. Correct this by hand, then run it again:`n  $($wrong -join "`n  ")" }

if ($missing -and (Test-Path -LiteralPath $codex)) {   # Codex takes no wildcards, so its owner gate names each module's migrations. First, because Codex's own sandbox may not write here
    $gate = [IO.File]::ReadAllText($codex)
    $new = $missing | ForEach-Object { "`"src/$api/Modules/$_/Database/Migrations`" = `"read`"" } | Where-Object { -not $gate.Contains($_) }   # TOML refuses a line that is there twice
    if ($new) { [IO.File]::WriteAllText($codex, $gate.Replace($gateLine, (@($gateLine) + $new -join "`n")), $utf8) }
}
if ($withEvents -and -not $oldEvents -and -not (Test-Path -LiteralPath (Join-Path $Path "src\$common\EventBus"))) {
    Get-ChildItem -LiteralPath $source -Recurse -File | ForEach-Object {
        $target = Join-Path $Path ($_.FullName.Substring($source.Length + 1) -replace 'Project\.(?=(Common|IntegrationTests)\b)', ($common -replace 'Common$', ''))
        New-Item -ItemType Directory -Force -Path (Split-Path -Parent $target) | Out-Null
        [IO.File]::WriteAllText($target, ([IO.File]::ReadAllText($_.FullName) -replace '(?<![\w.])Project\.(?=(Common|IntegrationTests)\b)', ($common -replace 'Common$', '')), $utf8)
    }
    if ((Find-Line '\.AddEvents\(') -lt 0) {
        $lines.Insert((Find-Line $addLine), 'builder.Services.AddEvents(typeof(Program).Assembly);'); Add-Using "using $common.EventBus;" "using $common."
        [IO.File]::WriteAllText($program.FullName, ($lines -join "`n") + "`n", $utf8)
    }
    Write-Output "Added the event code: EventBus, Outbox, Inbox and Background in src/$common, and its line in Program.cs. Read Klynt's docs/architecture/backend/dotnet-events.md before the first event."
}
foreach ($module in $modules) {
    $name = $module.Name; $folder = Join-Path $program.DirectoryName "Modules\$name"
    $events = $withEvents -ccontains $name; $contextFolder = if ($events -and $oldEvents) { 'Events' } else { 'Database' }
    if (Test-Path -LiteralPath $folder) {
        if (-not $events) { continue }
        $context = Join-Path $folder "Database\${name}DbContext.cs"; $text = [IO.File]::ReadAllText($context)
        if ($text -match ': ModuleDbContext\(') {
            [IO.File]::WriteAllText($context, $text.Replace(': ModuleDbContext(', ': EventDbContext(').Replace("using $common.Database;", "using $common.$contextFolder;"), $utf8)
            Write-Output "$name now has the event tables in its context. Add their migration: dotnet ef migrations add Events --project src/$api --context ${name}DbContext --output-dir Modules/$name/Database/Migrations"
        }
        continue
    }
    $schema = Get-Schema $name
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
using $common.$contextFolder;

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

    Add-Using "using $api.Modules.$name;" "using $api.Modules."
    $lines.Insert((Find-Line $addLine -Last) + 1, "builder.Services.Add${name}Module();"); $lines.Insert((Find-Line $mapLine -Last) + 1, "app.Map${name}Endpoints();")
    [IO.File]::WriteAllText($program.FullName, ($lines -join "`n") + "`n", $utf8)
    Write-Output "Created the module $name (schema $schema). After its first entity: dotnet ef migrations add Initial --project src/$api --context ${name}DbContext --output-dir Modules/$name/Database/Migrations"
}
