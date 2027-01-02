# Creates a new .NET API from the Klynt starter in a project folder that holds only .klynt/modules.md, the module list the owner approved:
#   & "<KLYNT_ROOT>\starter\New-KlyntApi.ps1" -Name Todo.Api [-Delivery]
# -Delivery adds the CI workflow, Dependabot, deploy.ps1 with compose.yaml, the load tests, the second-server rehearsal, the incident log,
# and agent.ps1 for unattended runs.
# Files that already exist (README.md, .gitignore) are kept and listed. Shared code comes from Klynt's templates,
# so the starter and the templates never drift, and the modules from Add-KlyntModule.ps1. The files written here become the first commit, unless the folder is already in a Git repository.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidatePattern('^[A-Za-z_][A-Za-z0-9_]*(\.[A-Za-z_][A-Za-z0-9_]*)*$')][string]$Name,
    [string]$Path = (Get-Location).Path,
    [switch]$Delivery
)
$ErrorActionPreference = 'Stop'

$klyntRoot = Split-Path -Parent $PSScriptRoot
$starter = Join-Path $PSScriptRoot 'dotnet-api'
$Path = [IO.Path]::GetFullPath($Path)

$existingProject = Get-ChildItem -LiteralPath $Path -Recurse -File -ErrorAction SilentlyContinue |
    Where-Object { $_.Extension -in '.csproj', '.sln', '.slnx' -and $_.FullName -notmatch '[\\/](bin|obj|node_modules|\.git)[\\/]' } |
    Select-Object -First 1
if ($existingProject) { throw "A .NET project already exists ($($existingProject.FullName)). The starter is for new projects; follow the project's own layout instead." }

$addModules = Join-Path $PSScriptRoot 'Add-KlyntModule.ps1'
& $addModules -Path $Path -CheckOnly -ProjectName $Name   # no list, a wrong one, or a name that cannot work: stop before anything is written
if (Test-Path -LiteralPath (Join-Path $Path '.codex\config.toml')) { throw 'The folder has its own .codex/config.toml, so the starter cannot put its owner gate there. Move it away, run this again, and add your settings to the new file.' }

$plan = New-Object 'System.Collections.Generic.List[object]'
# What the starter's gitignore lists is never copied: build output, and the dev, deploy and run records a starter used in place can
# hold, such as the database password in .deploy/settings.
$ignored = @(Get-Content -LiteralPath (Join-Path $starter 'gitignore') | ForEach-Object { $_.Trim() } | Where-Object { $_ -and -not $_.StartsWith('#') })
Get-ChildItem -LiteralPath $starter -Recurse -File -Force |
    ForEach-Object {
        $target = $_.FullName.Substring($starter.Length + 1)
        $parts = $target -split '\\'; $folders = if ($parts.Count -gt 1) { $parts[0..($parts.Count - 2)] } else { @() }
        if ($ignored | Where-Object { if ($_.EndsWith('/')) { $folders -contains $_.TrimEnd('/') } else { $parts[-1] -like $_ } }) { return }
        if (-not $Delivery -and $target -match '^(\.github\\|deploy\.ps1$|agent\.ps1$|compose\.yaml$|tests\\load\\|tests\\two-servers\\|\.klynt\\incidents\.md$)') { return }
        if ($target -eq 'gitignore') { $target = '.gitignore' }   # npm leaves .gitignore files out of packages
        $plan.Add([pscustomobject]@{ Source = $_.FullName; Target = $target })
    }
$shared = [ordered]@{
    'templates\dotnet\Result.example.cs'              = 'src\Project.Common\Domain\Result.cs'
    'templates\dotnet\ApiResults.example.cs'          = 'src\Project.Common\Web\ApiResults.cs'
    'templates\dotnet\Endpoints.example.cs'           = 'src\Project.Common\Web\Endpoints.cs'
    'templates\dotnet\ValidatorExtensions.example.cs' = 'src\Project.Common\ValidatorExtensions.cs'
    'templates\dotnet\ArchitectureTests.example.cs'   = 'tests\Project.ArchitectureTests\ArchitectureTests.cs'
}
foreach ($entry in $shared.GetEnumerator()) {
    $plan.Add([pscustomobject]@{ Source = Join-Path $klyntRoot $entry.Key; Target = $entry.Value })
}

$secretsId = [guid]::NewGuid().ToString()
# Todo.Api gives Todo.Common and Todo.UnitTests; a name without .Api keeps the whole name.
$base = $Name -replace '\.Api$', ''
function Rename([string]$text) { [regex]::Replace($text.Replace('Project.Api', $Name), '(?<![\w.])Project\.(?=(Common|ArchitectureTests|UnitTests|IntegrationTests)\b)', "$base.") }
$utf8 = New-Object System.Text.UTF8Encoding($false)
$kept = New-Object 'System.Collections.Generic.List[string]'; $written = New-Object 'System.Collections.Generic.List[string]'
foreach ($item in $plan) {
    $file = Rename $item.Target; $target = Join-Path $Path $file
    if (Test-Path -LiteralPath $target) { $kept.Add($target); continue }
    $text = [IO.File]::ReadAllText($item.Source)
    $text = (Rename $text).Replace('KLYNT_USER_SECRETS_ID', $secretsId)
    if (-not $Delivery -and $item.Target -eq '.klynt\verification.md') {   # the note describes only the files this project has
        $text = $text -replace ' CI runs the same on every push, and `test-before\.ps1` on every pull request \(a `refactor` label allows a change without a test\)\.', '' -replace '(?ms)^## Deploy and load\r?\n.*?(?=^## )', ''
    }
    New-Item -ItemType Directory -Force -Path (Split-Path -Parent $target) | Out-Null
    [IO.File]::WriteAllText($target, $text, $utf8); $written.Add($file)
}
$modules = @(& $addModules -Path $Path)
$events = Join-Path $PSScriptRoot 'events'   # there only when a module has events
Get-ChildItem -LiteralPath $events -Recurse -File | ForEach-Object { Rename $_.FullName.Substring($events.Length + 1) } |
    Where-Object { Test-Path -LiteralPath (Join-Path $Path $_) } | ForEach-Object { $written.Add($_) }

# The first commit gives test-before.ps1 code to compare the first feature with. A failure leaves no half-made repository behind; a .git
# that was already here stays, even one that Git cannot read.
function Invoke-Git([string[]]$arguments) { $ErrorActionPreference = 'Continue'; & git -C $Path @arguments 2>&1 | ForEach-Object { "$_" } }
$gitFolder = Join-Path $Path '.git'
$notCommitted = if (-not (Get-Command git -CommandType Application -ErrorAction SilentlyContinue)) { 'Git is not installed' } else {
    Invoke-Git 'rev-parse', '--git-dir' | Out-Null
    if ($LASTEXITCODE -eq 0 -or (Test-Path -LiteralPath $gitFolder)) { 'the folder is already in a Git repository' } else {
        foreach ($step in @('init', '-q'), (@('add', '--', '.klynt/modules.md', "src/$Name/Modules") + $written), @('commit', '-q', '-m', 'Start from the Klynt starter')) {
            $said = Invoke-Git $step
            if ($LASTEXITCODE -ne 0) { "git $($step[0]) failed: $($said | Where-Object { $_ } | Select-Object -Last 1)"; break }
        }
        if ($LASTEXITCODE -ne 0) { Remove-Item -LiteralPath $gitFolder -Recurse -Force -ErrorAction SilentlyContinue }
    }
}
$global:LASTEXITCODE = 0   # the project is made, whatever Git said

Write-Output "Created $Name in $Path ($($written.Count) files)."
if ($kept.Count) { Write-Output ("Kept existing files (merge the starter's version by hand if needed): " + ($kept -join ', ')) }
Write-Output $(if ($notCommitted) { "No first commit: $notCommitted. Commit these files before the first feature, or test-before.ps1 has nothing to compare it with." } else { 'Committed them as the first commit; test-before.ps1 compares the first feature with it.' })
# A missing tool shows up halfway through the first feature, and an agent then works around it. Say it now.
function Test-Tool([scriptblock]$command, [string]$pattern) { $ErrorActionPreference = 'Continue'; try { "$(& $command 2>&1)" -match $pattern } catch { $false } }
$dotnet = [regex]::Match([IO.File]::ReadAllText((Join-Path $starter 'Directory.Build.props')), '<TargetFramework>net(\d+)').Groups[1].Value
$ef = [regex]::Match([IO.File]::ReadAllText((Join-Path $starter 'Directory.Packages.props')), 'EntityFrameworkCore\.Design" Version="([\d.]+)').Groups[1].Value
$missing = @(
    if (-not (Test-Tool { dotnet --list-sdks } "(^|\s)$dotnet\.")) { "the .NET $dotnet SDK" }
    if (-not (Test-Tool { dotnet ef --version } "\s$dotnet\.")) { "dotnet-ef $dotnet (dotnet tool update -g dotnet-ef --version $ef)" }
    if (-not (Test-Tool { docker info --format '{{.OSType}}' } '(^|\s)linux(\s|$)')) { 'Docker, running with Linux containers' }
)
$global:LASTEXITCODE = 0
if ($missing) { Write-Output "Not ready on this PC: $($missing -join '; '). Ask the owner to install or start it before the first feature; do not work around it." }
Write-Output 'Next: dotnet test (needs Docker). To try the running API: .\dev.ps1 start. Modules/Users is the sign-in: register, log in, refresh, log out. First admin, after registering, in the database:'
Write-Output "  UPDATE users.users SET role = 'Admin' WHERE username = '<username in lower case>';"
$modules | Write-Output
Write-Output "Before the first use case, read the example in $(Join-Path $PSScriptRoot 'example'), and keep its shape: Modules/Orders with OrdersModule.cs,"
Write-Output '  Features/Orders/PlaceOrder.cs, Features/Orders/GetOrderById.cs, Domain/Orders/Order.cs, Domain/Orders/OrderErrors.cs, Database/OrderConfiguration.cs,'
Write-Output '  Database/OrdersDbContext.cs, and its tests OrderTests.cs and OrdersTests.cs. In this project: ApiFactory.cs and TestAuthHandler.cs. Leave ArchitectureTests.cs'
Write-Output '  unread: a failure names the file and the fix.'
Write-Output "A business area the list does not have: add its row, ask the owner, then run & `"$addModules`"."
if ($Delivery) { Write-Output 'tests/load/load.js reads only the signed-in user: point it at the requests your users make most before you trust its numbers.' }
