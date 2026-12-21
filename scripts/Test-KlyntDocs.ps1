# Checks Klynt's doc paths: every docs/...md path and relative Markdown link in the skill, docs, templates, starter, scripts, evals and README
# resolves (anchors too), and every doc under docs/ is named by a skill or the README; a doc whose first lines say "Status: placeholder"
# is skipped. It then plants a broken path and an unnamed doc in a copy and fails unless both are reported. Exit code 0 means all passed.
$ErrorActionPreference = 'Stop'
$failed = 0
function Check([string]$name, [bool]$ok, $output) {
    if ($ok) { Write-Output "PASS: $name" } else { Write-Output "FAIL: $name"; $output | Write-Output; $script:failed++ }
}
function Get-Anchors([string]$file) {   # GitHub's heading anchors: lower case, punctuation dropped, spaces as hyphens
    @([IO.File]::ReadAllLines($file) | Where-Object { $_ -match '^#+ ' } | ForEach-Object { '#' + ((($_ -replace '^#+ ', '').ToLowerInvariant() -replace '[^\w\s-]', '').Trim() -replace '\s', '-') })
}
function Get-DocProblems([string]$root) {
    $sources = @('skill', 'docs', 'templates', 'starter', 'scripts', 'evals' | ForEach-Object { Join-Path $root $_ } | Where-Object { Test-Path -LiteralPath $_ } |
        ForEach-Object { Get-ChildItem -LiteralPath $_ -Recurse -File -Include *.md, *.ps1, *.cs, *.ts, *.mjs, *.js, *.yml } |
        Where-Object { $_.FullName -notmatch '[\\/](bin|obj|node_modules)[\\/]' }) + @(Get-Item -LiteralPath (Join-Path $root 'README.md'))
    foreach ($source in $sources) {
        $text = [IO.File]::ReadAllText($source.FullName)
        $name = $source.FullName.Substring($root.Length + 1).Replace('\', '/')
        foreach ($match in [regex]::Matches($text, '(?<![\w./-])docs/[\w/-]+\.md')) {
            if (-not (Test-Path -LiteralPath (Join-Path $root $match.Value))) { "${name}: $($match.Value) does not exist" }
        }
        foreach ($match in [regex]::Matches($text, '\]\(((?![a-z]+:)[^)\s#]*\.md)?(#[\w-]+)?\)')) {
            $link = $match.Groups[1].Value; $anchor = $match.Groups[2].Value
            if (-not $link -and -not $anchor) { continue }
            $target = if ($link) { [IO.Path]::GetFullPath((Join-Path $source.DirectoryName $link)) } else { $source.FullName }
            if (-not (Test-Path -LiteralPath $target)) { "${name}: link $($match.Value) leads nowhere"; continue }
            if ($anchor -and (Get-Anchors $target) -notcontains $anchor) { "${name}: link $($match.Value) names no heading there" }
        }
    }
    $named = (@(Get-ChildItem -LiteralPath (Join-Path $root 'skill') -Recurse -Filter SKILL.md) + @(Get-Item -LiteralPath (Join-Path $root 'README.md')) |
        ForEach-Object { [IO.File]::ReadAllText($_.FullName) }) -join "`n"
    foreach ($doc in Get-ChildItem -LiteralPath (Join-Path $root 'docs') -Recurse -Filter *.md) {
        $path = 'docs/' + $doc.FullName.Substring((Join-Path $root 'docs').Length + 1).Replace('\', '/')
        if (([IO.File]::ReadAllLines($doc.FullName) | Select-Object -First 5) -match '^Status: placeholder') { continue }
        if (-not $named.Contains($path)) { "${path}: named by no skill and not by the README, so no agent finds it" }
    }
}

$klynt = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$problems = @(Get-DocProblems $klynt)
Check 'every cited doc path and link resolves, and every doc is named by a skill or the README' ($problems.Count -eq 0) $problems

$copy = Join-Path ([IO.Path]::GetTempPath()) ('klynt-docs-' + [guid]::NewGuid().ToString('N'))
try {
    New-Item -ItemType Directory -Path $copy | Out-Null
    foreach ($item in 'skill', 'docs', 'templates', 'README.md') { Copy-Item -LiteralPath (Join-Path $klynt $item) -Destination $copy -Recurse }
    $skill = Join-Path $copy 'skill\engineering-judgment\SKILL.md'
    $missing = 'docs/stacks/planted-missing' + '.md'   # in two parts, so this script does not cite it
    [IO.File]::AppendAllText($skill, "`n| Planted | ``$missing`` |`n")
    [IO.File]::WriteAllText((Join-Path $copy 'docs\core\planted-unnamed.md'), "# Planted`n")
    $planted = @(Get-DocProblems $copy)
    Check 'a planted broken path and a planted unnamed doc are both reported' (@($planted -match 'planted-missing\.md does not exist').Count -eq 1 -and @($planted -match 'planted-unnamed\.md: named by no skill').Count -eq 1) $planted
} finally {
    if (Test-Path -LiteralPath $copy) { Remove-Item -LiteralPath $copy -Recurse -Force }
}
Write-Output $(if ($failed) { "SUMMARY: $failed failed" } else { 'SUMMARY: all passed' })
exit [int]($failed -gt 0)
