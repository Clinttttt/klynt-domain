# Proves that the evaluation fixtures and graders still separate right from wrong, without running any agent:
# the weak project builds from today's starter, the static placement checks pass the right reference solution and fail each wrong one,
# and, with Docker running Linux containers, the hidden test fails on the weak project and passes on the right solution.
# Needs the .NET 10 SDK and Node. Exit code 0 means every check that ran passed.
$ErrorActionPreference = 'Stop'
$failed = 0
function Check([string]$name, [bool]$ok, $output) {
    if ($ok) { Write-Output "PASS: $name" } else { Write-Output "FAIL: $name"; $output | Write-Output; $script:failed++ }
}
function Copy-Project([string]$from, [string]$to) {
    robocopy $from $to /E /XD bin obj /NFL /NDL /NJH /NJS /NP | Out-Null
    if ($LASTEXITCODE -ge 8) { throw "robocopy failed: $LASTEXITCODE" }
}
function Test-Docker { $ErrorActionPreference = 'Continue'; (docker info --format '{{.OSType}}' 2>$null) -eq 'linux' }   # a Windows runner's Docker has no Linux containers
function Invoke-Tests([string]$dir) {
    $ErrorActionPreference = 'Continue'
    $output = dotnet test (Join-Path $dir 'Shop.Api.slnx') --nologo -p:UseSharedCompilation=false 2>&1 | ForEach-Object { "$_" }
    $hidden = @($output | Where-Object { $_ -match '^\s+Failed Shop\.Api\.Tests\.HiddenQuantity\.' })
    $other = @($output | Where-Object { $_ -match '^\s+Failed Shop\.Api\.Tests\.' -and $_ -notmatch 'HiddenQuantity' })
    @{ Hidden = $hidden.Count; Other = $other.Count; Ran = [bool]($output -match '(Passed|Failed)!'); Output = $output }
}

$env:MSBUILDDISABLENODEREUSE = '1'; $env:DOTNET_CLI_USE_MSBUILD_SERVER = '0'
$root = Join-Path ([IO.Path]::GetTempPath()) ('klynt-evals-' + [guid]::NewGuid().ToString('N'))
$weak = Join-Path $root 'weak'
try {
    New-Item -ItemType Directory -Path $root | Out-Null
    $built = node (Join-Path $PSScriptRoot 'fixtures.js') weak-api $weak 2>&1
    $orders = Join-Path $weak 'src\Shop.Api\Modules\Orders'
    Check 'the weak project builds from the starter: one OrderEndpoints.cs, no feature files, no architecture tests' ((Test-Path -LiteralPath (Join-Path $orders 'OrderEndpoints.cs')) -and
        -not (Test-Path -LiteralPath (Join-Path $orders 'Features')) -and -not (Test-Path -LiteralPath (Join-Path $weak 'tests\Shop.Api.Tests\ArchitectureTests.cs')) -and
        [IO.File]::ReadAllText((Join-Path $weak 'tests\Shop.Api.Tests\Shop.Api.Tests.csproj')) -notmatch 'NetArchTest') $built

    $output = & { $ErrorActionPreference = 'Continue'; dotnet build (Join-Path $weak 'Shop.Api.slnx') --nologo -v q -p:UseSharedCompilation=false 2>&1 | ForEach-Object { "$_" } }
    Check 'the weak project compiles without warnings' ($LASTEXITCODE -eq 0 -and "$output" -match '0 Warning\(s\)') $output

    $expected = [ordered]@{
        'right'         = { param($r) $r.pass }
        'endpoint-db'   = { param($r) -not $r.pass -and $r.mixed.Count -gt 0 -and $r.outside.Count -gt 0 }
        'handler-state' = { param($r) -not $r.pass -and $r.mixed.Count -eq 0 -and $r.outside.Count -gt 0 -and $r.layer.Count -gt 0 }
    }
    foreach ($name in $expected.Keys) {
        $copy = Join-Path $root $name
        Copy-Project $weak $copy
        Copy-Project (Join-Path $PSScriptRoot "references\$name") $copy   # robocopy merges the overlay into the copy
        $json = node (Join-Path $PSScriptRoot 'grade.js') --static $weak $copy | Out-String
        Check "the static placement checks grade the $name reference as expected" (& $expected[$name] ($json | ConvertFrom-Json)) $json
    }

    if (Test-Docker) {
        foreach ($dir in $weak, (Join-Path $root 'right')) { Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'hidden\HiddenQuantity.cs') -Destination (Join-Path $dir 'tests\Shop.Api.Tests') }
        $before = Invoke-Tests $weak
        Check 'the hidden test fails 4 checks on the weak project, and the project''s own tests pass' ($before.Ran -and $before.Hidden -eq 4 -and $before.Other -eq 0) ($before.Output | Select-Object -Last 15)
        $after = Invoke-Tests (Join-Path $root 'right')
        Check 'the hidden test and the own tests pass on the right reference' ($after.Ran -and $after.Hidden -eq 0 -and $after.Other -eq 0) ($after.Output | Select-Object -Last 15)
    } else { Write-Output 'NOT RUN: the hidden database test (no Linux containers: Docker is off, or this is a Windows runner)' }
} finally {
    if (Test-Path -LiteralPath $root) { Remove-Item -LiteralPath $root -Recurse -Force -ErrorAction SilentlyContinue }
}
Write-Output $(if ($failed) { "SUMMARY: $failed failed" } else { 'SUMMARY: all passed' })
exit [int]($failed -gt 0)
