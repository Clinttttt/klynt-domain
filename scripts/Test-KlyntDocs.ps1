# Checks Klynt's doc paths: every docs/...md path and relative Markdown link in the skill, docs, templates, starter, scripts, evals and README
# resolves (anchors too), and every doc under docs/ is named by a skill or the README; a doc whose first lines say "Status: placeholder"
# is skipped. The skill and each doc also stay within a size limit. The C# that agents copy (starter, templates, the docs' examples) has no
# comments, and in files no line over 120 characters. It then plants one of each mistake in a copy and fails unless all are reported. Exit code 0 means all passed.
$ErrorActionPreference = 'Stop'
$failed = 0
# In bytes, without carriage returns. Every session loads the skill, and an agent reads a doc whole. Over a limit: shorten, split, or raise it in a change the owner sees.
$skillLimit = 5600; $docLimit = 13500
function Check([string]$name, [bool]$ok, $output) {
    if ($ok) { Write-Output "PASS: $name" } else { Write-Output "FAIL: $name"; $output | Write-Output; $script:failed++ }
}
function Get-Anchors([string]$file) {   # GitHub's heading anchors: lower case, punctuation dropped, spaces as hyphens
    @([IO.File]::ReadAllLines($file) | Where-Object { $_ -match '^#+ ' } | ForEach-Object { '#' + ((($_ -replace '^#+ ', '').ToLowerInvariant() -replace '[^\w\s-]', '').Trim() -replace '\s', '-') })
}
function Get-DocProblems([string]$root) {
    # The starter's own lint pattern, so this check and every project's build agree on what a comment is.
    $pattern = [regex]::Match([IO.File]::ReadAllText((Join-Path $klynt 'starter\dotnet-api\Directory.Build.props')), 'textOrComment = @"((?:[^"]|"")+)"\s*\+ @"((?:[^"]|"")+)"')
    if (-not $pattern.Success) { throw 'Directory.Build.props no longer holds the pattern textOrComment in the form this script reads.' }
    $commentOrText = [regex]($pattern.Groups[1].Value + $pattern.Groups[2].Value).Replace('""', '"')
    $sources = @('skill', 'docs', 'templates', 'starter', 'scripts', 'evals' | ForEach-Object { Join-Path $root $_ } | Where-Object { Test-Path -LiteralPath $_ } |
        ForEach-Object { Get-ChildItem -LiteralPath $_ -Recurse -File -Include *.md, *.ps1, *.cs, *.ts, *.mjs, *.js, *.yml } |
        Where-Object { $_.FullName -notmatch '[\\/](bin|obj|node_modules)[\\/]' }) + @(Get-Item -LiteralPath (Join-Path $root 'README.md'))
    foreach ($source in $sources) {
        $text = [IO.File]::ReadAllText($source.FullName)
        $name = $source.FullName.Substring($root.Length + 1).Replace('\', '/')
        $project = $name -match '^(starter|templates)/.+\.cs$' -and $name -notmatch '/Migrations/'
        $code = if ($project) { $text } elseif ($name -match '\.md$') { [regex]::Matches($text, '(?ms)^```csharp\r?\n(.*?)^```') | ForEach-Object { $_.Groups[1].Value } }
        foreach ($block in $code) { $commentOrText.Matches($block) | Where-Object { $_.Groups['comment'].Success } | ForEach-Object { "${name}: comment in C#: $(($_.Value -split "`n")[0].Trim())" } }
        if ($project) { $text -split '\r?\n' | Where-Object { $_.Length -gt 120 } | ForEach-Object { "${name}: $($_.Length) characters in one line, over 120: $($_.Trim().Substring(0, 60))" } }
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
    foreach ($file in @(Get-ChildItem -LiteralPath (Join-Path $root 'skill'), (Join-Path $root 'docs') -Recurse -Filter *.md)) {
        $size = [Text.Encoding]::UTF8.GetByteCount([IO.File]::ReadAllText($file.FullName).Replace("`r", '')); $limit = if ($file.Name -eq 'SKILL.md') { $skillLimit } else { $docLimit }
        if ($size -gt $limit) { "$($file.FullName.Substring($root.Length + 1).Replace('\', '/')): $size bytes, over the limit of $limit" }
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
Check 'every cited doc path and link resolves, every doc is named by a skill or the README, and the C# that agents copy has no comments or long lines' ($problems.Count -eq 0) $problems

$copy = Join-Path ([IO.Path]::GetTempPath()) ('klynt-docs-' + [guid]::NewGuid().ToString('N'))
try {
    New-Item -ItemType Directory -Path $copy | Out-Null
    foreach ($item in 'skill', 'docs', 'templates', 'README.md') { Copy-Item -LiteralPath (Join-Path $klynt $item) -Destination $copy -Recurse }
    $skill = Join-Path $copy 'skill\engineering-judgment\SKILL.md'
    $missing = 'docs/stacks/planted-missing' + '.md'   # in two parts, so this script does not cite it
    [IO.File]::AppendAllText($skill, "`n| Planted | ``$missing`` |`n")
    [IO.File]::WriteAllText((Join-Path $copy 'docs\core\planted-unnamed.md'), "# Planted`n`n``````csharp`nvar url = `"https://example.com`";   // in a doc`n```````n")
    [IO.File]::AppendAllText((Join-Path $copy 'templates\dotnet\Result.example.cs'), "// in a template`n" + ('x' * 121) + "`n" + ('y' * 120) + "`n")
    $planted = @(Get-DocProblems $copy)
    Check 'a planted broken path and a planted unnamed doc are both reported' (@($planted -match 'planted-missing\.md does not exist').Count -eq 1 -and @($planted -match 'planted-unnamed\.md: named by no skill').Count -eq 1) $planted
    $code = @($planted -match 'comment in C#|over 120')
    Check 'a planted comment in a template, one in a doc''s example and a planted long line are reported, and nothing else' ($code.Count -eq 3 -and $code -match 'Result\.example\.cs: comment in C#: // in a template' -and
        $code -match 'planted-unnamed\.md: comment in C#: // in a doc' -and $code -match 'Result\.example\.cs: 121 characters') $code
    [IO.File]::AppendAllText($skill, 'x' * $skillLimit); [IO.File]::AppendAllText((Join-Path $copy 'docs\core\planted-unnamed.md'), 'x' * $docLimit)
    $planted = @(Get-DocProblems $copy)
    Check 'a planted long doc and a skill over its limit are both reported' (@($planted -match 'planted-unnamed\.md: \d+ bytes, over').Count -eq 1 -and @($planted -match 'SKILL\.md: \d+ bytes, over').Count -eq 1) $planted
} finally {
    if (Test-Path -LiteralPath $copy) { Remove-Item -LiteralPath $copy -Recurse -Force }
}
Write-Output $(if ($failed) { "SUMMARY: $failed failed" } else { 'SUMMARY: all passed' })
exit [int]($failed -gt 0)
