# Exit: 0 PASS, 1 FAIL, 2 BLOCKED. Windows PowerShell 5.1.
[CmdletBinding()]
param([Parameter(Mandatory=$true)][string]$Root,[Parameter(Mandatory=$true)][string]$Policy)
$ErrorActionPreference = 'Stop'
try {
    $rootPath = (Resolve-Path -LiteralPath $Root).ProviderPath
    if (-not (Test-Path -LiteralPath $rootPath -PathType Container)) { throw 'Root must be a directory.' }
    $prefix = $rootPath.TrimEnd('\','/') + [IO.Path]::DirectorySeparatorChar
    function Resolve-Project([string]$Relative) {
        if ([string]::IsNullOrWhiteSpace($Relative) -or [IO.Path]::IsPathRooted($Relative)) { throw "Expected a relative project path: $Relative" }
        $full = [IO.Path]::GetFullPath((Join-Path $rootPath $Relative))
        if (-not $full.StartsWith($prefix,[StringComparison]::OrdinalIgnoreCase) -or [IO.Path]::GetExtension($full) -ne '.csproj') { throw "Project outside root or not a .csproj: $Relative" }
        if (-not (Test-Path -LiteralPath $full -PathType Leaf)) { throw "Project missing: $Relative" }
        return $full
    }
    $spec = Get-Content -LiteralPath $Policy -Raw | ConvertFrom-Json
    if ($spec.schemaVersion -ne 1 -or $spec.configuration -notmatch '^[A-Za-z0-9._-]+$' -or $spec.platform -notmatch '^[A-Za-z0-9._-]+$' -or $spec.projects -isnot [array] -or $spec.projects.Count -lt 1) { throw 'Invalid policy: expected schemaVersion 1, configuration, platform and nonempty projects array.' }
    $allowed = @{}; $labels = @{}
    foreach ($project in $spec.projects) {
        if ($project.path -isnot [string] -or $project.allowedReferences -isnot [array]) { throw 'Each project requires a path and allowedReferences array.' }
        $full = Resolve-Project $project.path
        if ($allowed.ContainsKey($full)) { throw "Duplicate project: $($project.path)" }
        $allowed[$full] = @(); $labels[$full] = $project.path
    }
    foreach ($project in $spec.projects) {
        $full = Resolve-Project $project.path
        foreach ($reference in $project.allowedReferences) {
            if ($reference -isnot [string]) { throw "Invalid reference in $($project.path)" }
            $target = Resolve-Project $reference
            if (-not $allowed.ContainsKey($target)) { throw "Allowed target not declared: $reference" }
            if ($allowed[$full] -contains $target) { throw "Duplicate allowed edge: $($project.path) -> $reference" }
            $allowed[$full] += $target
        }
    }
    $null = Get-Command dotnet -ErrorAction Stop
    $actual = @{}
    $violations = New-Object 'System.Collections.Generic.List[string]'
    Push-Location -LiteralPath $rootPath
    try {
        foreach ($source in @($allowed.Keys | Sort-Object)) {
            $argsList = @('msbuild',$source,'-nologo','-getProperty:TargetFramework,TargetFrameworks','-getItem:ProjectReference',"-p:Configuration=$($spec.configuration)","-p:Platform=$($spec.platform)")
            $output = & dotnet @argsList 2>&1
            $code = $LASTEXITCODE
            if ($code -ne 0) { throw "MSBuild evaluation failed for $($labels[$source]) (exit $code): $($output -join ' ')" }
            try { $evaluated = ($output -join [Environment]::NewLine) | ConvertFrom-Json } catch { throw "MSBuild did not return valid JSON for $($labels[$source])." }
            if (-not $evaluated.Properties -or -not $evaluated.Items -or $null -eq $evaluated.Items.ProjectReference) { throw "MSBuild result incomplete for $($labels[$source])." }
            if ($evaluated.Properties.TargetFrameworks -or -not $evaluated.Properties.TargetFramework) { throw "Unsupported or unresolved target framework for $($labels[$source]); only single-target SDK-style projects are supported." }
            $actual[$source] = @()
            foreach ($ref in $evaluated.Items.ProjectReference) {
                if (-not $ref.FullPath) { throw "Unresolved project reference in $($labels[$source])." }
                $target = [IO.Path]::GetFullPath([string]$ref.FullPath)
                if (-not $allowed.ContainsKey($target)) { $violations.Add("Undeclared reference: $($labels[$source]) -> $target"); continue }
                $actual[$source] += $target
                if ($allowed[$source] -notcontains $target) { $violations.Add("Forbidden reference: $($labels[$source]) -> $($labels[$target])") }
            }
        }
    } finally { Pop-Location }
    $degree = @{}
    foreach ($node in $actual.Keys) { $degree[$node] = 0 }
    foreach ($node in $actual.Keys) { foreach ($target in $actual[$node]) { $degree[$target]++ } }
    $queue = New-Object 'System.Collections.Generic.Queue[string]'
    foreach ($node in $degree.Keys) { if ($degree[$node] -eq 0) { $queue.Enqueue($node) } }
    $visited = 0
    while ($queue.Count -gt 0) {
        $node = $queue.Dequeue(); $visited++
        foreach ($target in $actual[$node]) { $degree[$target]--; if ($degree[$target] -eq 0) { $queue.Enqueue($target) } }
    }
    if ($visited -ne $actual.Count) { $violations.Add('Cycle detected in evaluated project references.') }
    if ($violations.Count -gt 0) { foreach ($v in $violations) { Write-Output "FAIL: $v" }; exit 1 }
    Write-Output "PASS: $($actual.Count) declared projects; $($spec.configuration)/$($spec.platform); evaluated references comply with policy and contain no cycle."
    exit 0
} catch {
    Write-Output "BLOCKED: $($_.Exception.Message)"
    exit 2
}
