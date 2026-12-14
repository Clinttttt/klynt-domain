# Isolated fixtures: no real project or machine configuration is modified.
[CmdletBinding()]
param([ValidatePattern('^net[0-9]+\.[0-9]+$')][string]$TargetFramework = 'net10.0')
$ErrorActionPreference = 'Stop'
$root = Join-Path ([IO.Path]::GetTempPath()) ('klynt-verification-' + [guid]::NewGuid().ToString('N'))
$check = Join-Path $PSScriptRoot 'Test-KlyntProjectDependencies.ps1'
$passed = 0; $failed = 0
function Put([string]$path,[string]$content) {
    [IO.File]::WriteAllText((Join-Path $root $path),$content,[Text.UTF8Encoding]::new($false))
}
function Project([string]$name,[string]$extra='') {
    $null = New-Item -ItemType Directory -Path (Join-Path $root $name) -Force
    Put "$name/$name.csproj" "<Project Sdk='Microsoft.NET.Sdk'><PropertyGroup><TargetFramework>$TargetFramework</TargetFramework><Nullable>enable</Nullable><WarningsAsErrors>CS8602</WarningsAsErrors></PropertyGroup>$extra</Project>"
}
function Policy([string]$config='Debug',[bool]$cycle=$false) {
    $b = @(); if ($cycle) { $b = @('A/A.csproj') }
    $p = @{schemaVersion=1;configuration=$config;platform='AnyCPU';projects=@(
        @{path='A/A.csproj';allowedReferences=@('B/B.csproj')},
        @{path='B/B.csproj';allowedReferences=$b}
    )}
    Put 'policy.json' ($p | ConvertTo-Json -Depth 6)
}
function Assert-Result([string]$name,[int]$expected,[string]$pattern) {
    $output = & powershell.exe -NoProfile -NonInteractive -File $check -Root $root -Policy (Join-Path $root 'policy.json') 2>&1
    $code = $LASTEXITCODE
    if ($code -eq $expected -and ($output -join ' ') -match $pattern) { Write-Output "PASS: $name"; $script:passed++ }
    else { Write-Output "FAIL: $name (exit $code, expected $expected): $($output -join ' ')"; $script:failed++ }
}
function Assert-Build([string]$name,[bool]$success,[string]$diagnostic='') {
    $old = $ErrorActionPreference; $ErrorActionPreference = 'Continue'
    try {
        $output = & dotnet build (Join-Path $root 'A/A.csproj') --nologo --no-restore 2>&1
        $code = $LASTEXITCODE
    } finally { $ErrorActionPreference = $old }
    if (($success -and $code -eq 0) -or (-not $success -and $code -ne 0 -and ($output -join ' ') -match $diagnostic)) { Write-Output "PASS: $name"; $script:passed++ }
    else { Write-Output "FAIL: $name (exit $code): $($output -join ' ')"; $script:failed++ }
}
try {
    $null = New-Item -ItemType Directory -Path $root
    Push-Location -LiteralPath $root
    try {
        Put 'NuGet.Config' '<configuration><packageSources><clear /></packageSources></configuration>'
        Put 'Directory.Build.props' '<Project />'
        Put 'Directory.Build.targets' '<Project />'
        Project 'B'; Project 'C'; Project 'A'
        Put 'A/A.csproj' ('<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>' + $TargetFramework + '</TargetFramework><Nullable>enable</Nullable><WarningsAsErrors>CS8602</WarningsAsErrors></PropertyGroup><ItemGroup><ProjectReference Include="../B/B.csproj" /><ProjectReference Include="../C/C.csproj" Condition="&apos;$(Configuration)&apos; == &apos;Release&apos;" /></ItemGroup></Project>')
        Policy 'Debug'
        Assert-Result 'Allowed evaluated edge' 0 'PASS:'
        Policy 'Release'
        Assert-Result 'Conditional undeclared edge' 1 'Undeclared reference'
        Policy
        Project 'B' '<ItemGroup><ProjectReference Include="../A/A.csproj" /></ItemGroup>'
        Assert-Result 'Forbidden edge' 1 'Forbidden reference'
        Policy 'Debug' $true
        Assert-Result 'Cycle even if edges allowed' 1 'Cycle detected'
        Project 'B'
        Put 'policy.json' '{"schemaVersion":1,"configuration":"Debug","platform":"AnyCPU","projects":[{"path":"Missing.csproj","allowedReferences":[]}]}'
        Assert-Result 'Missing project blocked' 2 'Project missing'
        Put 'policy.json' '{invalid'
        Assert-Result 'Invalid JSON blocked' 2 'BLOCKED:'
        Policy
        Project 'B' "<PropertyGroup><TargetFrameworks>$TargetFramework;$TargetFramework</TargetFrameworks></PropertyGroup>"
        Assert-Result 'Unsupported multi-target blocked' 2 'Unsupported or unresolved target framework'
        Project 'B'
        Put 'B/Contract.cs' 'namespace Boundary; public static class PublicContract { public static int Read() => 42; } internal static class PrivateImplementation { public static int Read() => 42; }'
        Put 'A/Consumer.cs' 'namespace Consumer; public static class Use { public static int Value() => Boundary.PublicContract.Read(); }'
        $restore = & dotnet restore (Join-Path $root 'A/A.csproj') --configfile (Join-Path $root 'NuGet.Config') -p:NuGetAudit=false 2>&1
        if ($LASTEXITCODE -ne 0) { throw "Fixture restore failed: $($restore -join ' ')" }
        Assert-Build 'Public contract compiles' $true
        Put 'A/Consumer.cs' 'namespace Consumer; public static class Use { public static int Value() => Boundary.PrivateImplementation.Read(); }'
        Assert-Build 'Compiler rejects internal access' $false 'CS0122'
        Put 'A/Consumer.cs' 'namespace Consumer; public static class Use { public static int Value(string? value) => value.Length; }'
        Assert-Build 'Nullable dereference rejected' $false 'CS8602'
        Put '.editorconfig' (@('root = true','[*.cs]','dotnet_diagnostic.CA1822.severity = error') -join [Environment]::NewLine)
        Put 'A/Consumer.cs' 'namespace Consumer; public sealed class Use { public int Value() => 42; }'
        Assert-Build 'Selected analyzer violation rejected' $false 'CA1822'
        Put 'A/Consumer.cs' 'namespace Consumer; public sealed class Use { public static int Value() => 42; }'
        Assert-Build 'Corrected source compiles' $true
    } finally { Pop-Location }
} catch {
    Write-Output "BLOCKED: $($_.Exception.Message)"; $failed++
} finally {
    if (Test-Path -LiteralPath $root -PathType Container) { Remove-Item -LiteralPath $root -Recurse -Force }
}
Write-Output "SUMMARY: $passed passed; $failed failed or blocked."
if ($failed -gt 0) { exit 1 }
exit 0
