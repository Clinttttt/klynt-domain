# Creates a new .NET API from the Klynt starter in an empty project folder:
#   & "<KLYNT_ROOT>\starter\New-KlyntApi.ps1" -Name Todo.Api [-Delivery]
# -Delivery adds the CI workflow, Dependabot, deploy.ps1 with compose.yaml, the load tests, the second-server rehearsal, OpenTelemetry, the incident log,
# and agent.ps1 for unattended runs.
# Files that already exist (README.md, .gitignore) are kept and listed. Shared code comes from Klynt's templates,
# so the starter and the templates never drift.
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

$plan = New-Object 'System.Collections.Generic.List[object]'
# What the starter's gitignore lists is never copied: build output, and the dev, deploy and run records a starter used in place can
# hold, such as the database password in .deploy/settings.
$ignored = @(Get-Content -LiteralPath (Join-Path $starter 'gitignore') | ForEach-Object { $_.Trim() } | Where-Object { $_ -and -not $_.StartsWith('#') })
Get-ChildItem -LiteralPath $starter -Recurse -File -Force |
    ForEach-Object {
        $target = $_.FullName.Substring($starter.Length + 1)
        $parts = $target -split '\\'; $folders = if ($parts.Count -gt 1) { $parts[0..($parts.Count - 2)] } else { @() }
        if ($ignored | Where-Object { if ($_.EndsWith('/')) { $folders -contains $_.TrimEnd('/') } else { $parts[-1] -like $_ } }) { return }
        if (-not $Delivery -and $target -match '^(\.github\\|deploy\.ps1$|agent\.ps1$|compose\.yaml$|tests\\load\\|tests\\two-servers\\|\.klynt\\incidents\.md$|src\\Project\.Api\\Common\\TelemetryServices\.cs$)') { return }
        if ($target -eq 'gitignore') { $target = '.gitignore' }   # npm leaves .gitignore files out of packages
        $plan.Add([pscustomobject]@{ Source = $_.FullName; Target = $target })
    }
$shared = [ordered]@{
    'templates\dotnet\Result.example.cs'            = 'src\Project.Api\Common\Domain\Result.cs'
    'templates\dotnet\ResultHttp.example.cs'        = 'src\Project.Api\Common\Web\ResultHttp.cs'
    'templates\dotnet\Endpoints.example.cs'         = 'src\Project.Api\Common\Web\Endpoints.cs'
    'templates\dotnet\ValidationFilter.example.cs'  = 'src\Project.Api\Common\Web\ValidationFilter.cs'
    'templates\dotnet\ArchitectureTests.example.cs' = 'tests\Project.Api.Tests\ArchitectureTests.cs'
}
foreach ($entry in $shared.GetEnumerator()) {
    $plan.Add([pscustomobject]@{ Source = Join-Path $klyntRoot $entry.Key; Target = $entry.Value })
}

$secretsId = [guid]::NewGuid().ToString()
$utf8 = New-Object System.Text.UTF8Encoding($false)
$kept = New-Object 'System.Collections.Generic.List[string]'
foreach ($item in $plan) {
    $target = Join-Path $Path $item.Target.Replace('Project.Api', $Name)
    if (Test-Path -LiteralPath $target) { $kept.Add($target); continue }
    $text = [IO.File]::ReadAllText($item.Source)
    $text = $text.Replace('Project.Api', $Name).Replace('KLYNT_USER_SECRETS_ID', $secretsId)
    if (-not $Delivery -and $item.Target -eq '.klynt\verification.md') {   # the note describes only the files this project has
        $text = $text -replace ' CI runs the same on every push, and `test-before\.ps1` on every pull request \(a `refactor` label allows a change without a test\)\.', '' -replace '(?ms)^## Deploy and load\r?\n.*?(?=^## )', ''
    }
    if (-not $Delivery -and $item.Target -match '\.(cs|csproj|props)$') { $text = $text -replace '(?m)^.*(OpenTelemetry|AddTelemetry).*\r?\n', '' }   # its packages and the call
    New-Item -ItemType Directory -Force -Path (Split-Path -Parent $target) | Out-Null
    [IO.File]::WriteAllText($target, $text, $utf8)
}

Write-Output "Created $Name in $Path ($($plan.Count - $kept.Count) files)."
if ($kept.Count) { Write-Output ("Kept existing files (merge the starter's version by hand if needed): " + ($kept -join ', ')) }
Write-Output 'Next: dotnet test (needs Docker). To try the running API: .\dev.ps1 start. Modules/Users is the sign-in: register, log in, refresh, log out. First admin, after registering, in the database:'
Write-Output "  UPDATE users.users SET role = 'Admin' WHERE username = '<username in lower case>';"
Write-Output 'Then replace the Orders example with the real feature, keeping its shape. Start by reading, in Modules/Orders: OrdersModule.cs,'
Write-Output '  Features/Orders/PlaceOrder.cs, Features/Orders/GetOrderById.cs, Domain/Orders/Order.cs, Domain/Orders/OrderErrors.cs, Database/OrderConfiguration.cs;'
Write-Output '  Common/Database/AppDbContext.cs; in the tests: OrdersTests.cs, ApiFactory.cs, TestAuthHandler.cs. When the feature is written, delete'
Write-Output '  Modules/Orders, its two lines and using in Program.cs, its using and DbSet in AppDbContext, Common/Database/Migrations, and OrderTests.cs and'
Write-Output '  OrdersTests.cs in the tests, then run'
Write-Output "  dotnet ef migrations add Initial --project src/$Name --output-dir Common/Database/Migrations"
Write-Output 'Elsewhere Orders is only an example, in dev.ps1: its usage notes and its Git Bash message.'
if ($Delivery) { Write-Output 'tests/load/load.js and the "read orders" step of deploy.ps1 call /api/orders: point them at the real feature.' }
