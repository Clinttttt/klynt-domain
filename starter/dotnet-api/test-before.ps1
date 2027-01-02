# Shows that each new or changed test fails on the code before the change, so it really tests the change.
#   .\test-before.ps1                     uncommitted work against the last commit
#   .\test-before.ps1 -Base origin/main   a branch or pull request against the commit it started from
#   .\test-before.ps1 -Refactor           a change that keeps behavior: NO TEST and NO RED TEST become warnings
# The old src/ is built with today's tests/ in a temporary git worktree and only the changed tests run there,
# then on the current code. The working folder is never touched. One line per test:
#   RED BEFORE        fails on the old code, passes now: it tests the change
#   NO BUILD BEFORE   needs code that did not exist yet; a warning, since it proves nothing about behavior
#   PASSES BEFORE     passes on the old code too, so it may not test the change; a warning: keep it only if it pins a required behavior
#   FAILS NOW         fails on the current code
#   NO TEST           code under src/ changed, but no test was added or changed
#   NO RED TEST       code under src/ changed, but none of the new or changed tests is RED BEFORE
#   NEW MODULE        instead of NO RED TEST, a warning: only modules without a use case before changed, and their tests are NO BUILD BEFORE
#   REMOVED TEST      a test method the base had exists nowhere now; a warning: say why in the report
# Exit code 0 pass, 1 fail, 2 blocked (no commit to compare with, the old code does not build, Docker off).
# A test changed only through a shared helper is not detected; such files are listed. Needs Git and the .NET SDK.
# From Git Bash: powershell -NoProfile -ExecutionPolicy Bypass -File test-before.ps1
param([string]$Base = 'HEAD', [switch]$Refactor)
$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = $OutputEncoding = New-Object System.Text.UTF8Encoding($false)
$root = $PSScriptRoot

function Invoke-Tool([string]$where, [string]$file, [string[]]$arguments) {   # output and exit code; a failing program does not stop the script
    $ErrorActionPreference = 'Continue'
    Push-Location -LiteralPath $where
    try { $output = @(& $file @arguments 2>&1 | ForEach-Object { "$_" }) } finally { Pop-Location }
    [pscustomobject]@{ Code = $LASTEXITCODE; Output = $output }
}
function Invoke-Git([string[]]$arguments) {
    $result = Invoke-Tool $root git $arguments
    if ($result.Code -ne 0) { throw "BLOCKED: git $($arguments -join ' ') failed: $($result.Output -join ' ')" }
    $result.Output
}
function Test-Docker { try { (Invoke-Tool $root docker @('info')).Code -eq 0 } catch { $false } }
function Get-Indent([string]$line) { $line = $line.Replace("`t", '    '); $line.Length - $line.TrimStart().Length }

function Get-TestMethods([string[]]$lines) {   # [Fact] and [Theory] methods with their 1-based line span, found by indentation
    $namespace = ''; $classes = New-Object System.Collections.ArrayList; $found = @()
    for ($i = 0; $i -lt $lines.Count; $i++) {
        $line = $lines[$i]; $indent = Get-Indent $line
        if ($line -match '^\s*namespace\s+([\w.]+)') { $namespace = $Matches[1]; continue }
        if ($line -match '^\s*(?:(?:public|internal|private|protected|sealed|static|abstract|partial|file)\s+)*(?:class|record)\s+(\w+)') {
            while ($classes.Count -and $classes[$classes.Count - 1].Indent -ge $indent) { $classes.RemoveAt($classes.Count - 1) }
            [void]$classes.Add([pscustomobject]@{ Name = $Matches[1]; Indent = $indent }); continue
        }
        if ($line -notmatch '\b(?:Task|ValueTask|void)(?:<[^>]*>)?\s+(\w+)\s*\(') { continue }
        $method = $Matches[1]; $start = $i
        while ($start -gt 0 -and $lines[$start - 1].Trim().StartsWith('[')) { $start-- }
        if (($lines[$start..$i] -join ' ') -notmatch '\[(Fact|Theory)\b') { continue }
        $end = $i
        for ($j = $i + 1; $j -lt $lines.Count; $j++) {
            $text = $lines[$j].Trim()
            if ($text -eq '') { continue }
            $at = Get-Indent $lines[$j]
            if ($at -gt $indent -or ($at -eq $indent -and $text.StartsWith('{'))) { $end = $j; continue }
            if ($at -eq $indent -and $text.StartsWith('}')) { $end = $j }
            break
        }
        $class = ($classes | Where-Object { $_.Indent -lt $indent } | Select-Object -Last 1).Name
        $found += [pscustomobject]@{ FullName = (@($namespace, $class, $method) | Where-Object { $_ }) -join '.'; Short = "$class.$method"; Start = $start + 1; End = $end + 1 }
    }
    $found
}

function Read-Trx([string]$folder) {   # outcome per test method; Failed beats NotExecuted beats Passed
    $outcome = @{}
    if (-not (Test-Path -LiteralPath $folder)) { return $outcome }
    foreach ($file in Get-ChildItem -LiteralPath $folder -Filter '*.trx' -Recurse) {
        $run = ([xml][IO.File]::ReadAllText($file.FullName)).TestRun
        $names = @{}
        foreach ($test in @($run.TestDefinitions.UnitTest | Where-Object { $_ })) { $names[$test.id] = "$($test.TestMethod.className).$($test.TestMethod.name)" }
        foreach ($result in @($run.Results.UnitTestResult | Where-Object { $_ })) {
            $name = $names[$result.testId]
            $value = switch ($result.outcome) { 'Passed' { 'Passed' } 'NotExecuted' { 'NotExecuted' } default { 'Failed' } }
            if ($outcome[$name] -ne 'Failed' -and -not ($outcome[$name] -eq 'NotExecuted' -and $value -eq 'Passed')) { $outcome[$name] = $value }
        }
    }
    $outcome
}

$code = 2; $temp = $null; $work = $null
try {
    $head = Invoke-Tool $root git @('rev-parse', '--verify', '--quiet', 'HEAD')
    if ($head.Code -ne 0) { throw 'BLOCKED: no commit to compare with. Commit once before the change.' }
    if ($Base -eq 'HEAD') { $baseCommit = $head.Output[0] }
    else {
        $start = Invoke-Tool $root git @('merge-base', $Base, 'HEAD')
        if ($start.Code -ne 0) { throw "BLOCKED: no commit in common with $Base" }
        $baseCommit = $start.Output[0]
    }
    $short = $baseCommit.Substring(0, 7)
    $solution = Get-ChildItem -LiteralPath $root -File | Where-Object { $_.Extension -in '.slnx', '.sln' } | Select-Object -First 1
    if (-not $solution) { throw 'BLOCKED: no .slnx or .sln next to this script' }

    # 1. The test methods added or changed since the base, and test files changed outside test methods.
    $changed = @(Invoke-Git @('diff', '--name-only', '--diff-filter=AMR', $baseCommit, '--', 'src', 'tests')) +
        @(Invoke-Git @('ls-files', '--others', '--exclude-standard', '--', 'src', 'tests')) | Where-Object { $_ } | Sort-Object -Unique
    $srcChanged = [bool]($changed | Where-Object { $_ -like 'src/*' })
    # A module without a use case at the base has no behavior a test could fail on. Old code is every file of a module that had one, and any
    # other file that existed, except Program.cs, where a new module adds its lines.
    $hadUseCases = @(Invoke-Git @('ls-tree', '-r', '--name-only', $baseCommit, '--', 'src') | ForEach-Object { if ($_ -match '^src/[^/]+/Modules/([^/]+)/Features/') { $Matches[1] } })
    $changedOld = @(Invoke-Git @('diff', '--name-only', '--no-renames', '--diff-filter=DM', $baseCommit, '--', 'src'))
    $newModules = @(); $oldCode = $false
    foreach ($path in (@($changed) + $changedOld) -like 'src/*') {
        if ($path -match '^src/[^/]+/Modules/([^/]+)/') { if ($hadUseCases -contains $Matches[1]) { $oldCode = $true } else { $newModules += $Matches[1] } }
        elseif ($path -notmatch '^src/[^/]+/Program\.cs$' -and $changedOld -contains $path) { $oldCode = $true }
    }
    $newModules = @($newModules | Sort-Object -Unique)
    $tests = [ordered]@{}; $helpers = @()
    foreach ($path in ($changed | Where-Object { $_ -like 'tests/*.cs' })) {
        $lines = [IO.File]::ReadAllLines((Join-Path $root $path))
        $inBase = (Invoke-Tool $root git @('cat-file', '-e', "${baseCommit}:$path")).Code -eq 0
        $touched = if (-not $inBase) { 1..$lines.Count } else {
            foreach ($hunk in @(Invoke-Git @('diff', '-U0', '--no-color', $baseCommit, '--', $path)) -match '^@@ ') {
                if ($hunk -match '\+(\d+)(?:,(\d+))? @@') {
                    $from = [int]$Matches[1]; $count = if ($null -ne $Matches[2]) { [int]$Matches[2] } else { 1 }
                    if ($count -eq 0) { $from } else { $from..($from + $count - 1) }
                }
            }
        }
        $methods = @(Get-TestMethods $lines)
        foreach ($method in $methods) { if ($touched | Where-Object { $_ -ge $method.Start -and $_ -le $method.End }) { $tests[$method.FullName] = $method } }
        $outside = $touched | Where-Object {
            $n = $_; $n -ge 1 -and $n -le $lines.Count -and -not ($methods | Where-Object { $n -ge $_.Start -and $n -le $_.End }) -and
            $lines[$n - 1].Trim() -notmatch '^(|using .*|namespace .*|//.*|[{}]+;?)$'
        }
        if ($inBase -and $outside) { $helpers += $path }
    }

    # Test methods the base had that exist nowhere now: a deleted test can no longer fail, so each one needs a reason.
    $present = @{}
    Get-ChildItem -LiteralPath (Join-Path $root 'tests') -Recurse -File -Filter '*.cs' -ErrorAction SilentlyContinue | Where-Object { $_.FullName -notmatch '[\\/](bin|obj)[\\/]' } |
        ForEach-Object { foreach ($method in @(Get-TestMethods ([IO.File]::ReadAllLines($_.FullName)))) { $present[$method.FullName] = $true } }
    foreach ($path in @(Invoke-Git @('diff', '--name-only', '--no-renames', '--diff-filter=DM', $baseCommit, '--', 'tests')) -like 'tests/*.cs') {
        foreach ($method in @(Get-TestMethods @(Invoke-Git @('show', "${baseCommit}:$path")))) {
            if (-not $present.Contains($method.FullName)) { Write-Output ('{0,-16} {1}   (a warning: say why in the report)' -f 'REMOVED TEST', $method.Short) }
        }
    }
    if (-not $tests.Count) {
        if ($srcChanged) { Write-Output "NO TEST          code under src/ changed since $short, but no test was added or changed$(if ($Refactor) { ' (refactor: a warning)' })"; $code = [int]!$Refactor }
        else { Write-Output "Nothing to check: no code or test changed since $short."; $code = 0 }
    } else {
        Write-Output "Running $($tests.Count) new or changed tests on the code at $short, then on the current code."

        # 2. The old src/ with today's tests/, in a temporary worktree.
        $temp = Join-Path ([IO.Path]::GetTempPath()) ('test-before-' + [guid]::NewGuid().ToString('N').Substring(0, 8))
        $work = Join-Path $temp 'old'
        Invoke-Git @('worktree', 'add', '--detach', $work, $baseCommit) | Out-Null
        if (-not (Test-Path -LiteralPath (Join-Path $work $solution.Name))) { throw "BLOCKED: $($solution.Name) did not exist at $short, so there is no old code to compare with. Commit a new project once, before its first feature." }
        $oldTests = Join-Path $work 'tests'
        if (Test-Path -LiteralPath $oldTests) { Remove-Item -LiteralPath $oldTests -Recurse -Force }
        Get-ChildItem -LiteralPath (Join-Path $root 'tests') -Recurse -File -Force | Where-Object { $_.FullName -notmatch '[\\/](bin|obj|TestResults)[\\/]' } | ForEach-Object {
            $target = Join-Path $work $_.FullName.Substring($root.Length + 1)
            New-Item -ItemType Directory -Force -Path (Split-Path -Parent $target) | Out-Null
            Copy-Item -LiteralPath $_.FullName -Destination $target
        }
        $packages = Join-Path $root 'Directory.Packages.props'   # versions a new test package needs
        if (Test-Path -LiteralPath $packages) { Copy-Item -LiteralPath $packages -Destination $work -Force }

        # A test that does not compile against the old code is set aside as NO BUILD BEFORE, one method at a time.
        $noBuild = [ordered]@{}; $built = $false
        $testsFolder = [IO.Path]::GetFullPath($oldTests) + [IO.Path]::DirectorySeparatorChar
        for ($round = 1; $round -le 6; $round++) {
            $build = Invoke-Tool $work dotnet @('build', $solution.Name, '--nologo', '--disable-build-servers', '-p:TreatWarningsAsErrors=false')
            if ($build.Code -eq 0) { $built = $true; break }
            $errors = @($build.Output | ForEach-Object { if ($_ -match '^\s*(.+?)\((\d+),\d+\): error \w+') { [pscustomobject]@{ File = [IO.Path]::GetFullPath($Matches[1]); Line = [int]$Matches[2] } } })
            $elsewhere = @($errors | Where-Object { -not $_.File.StartsWith($testsFolder, [StringComparison]::OrdinalIgnoreCase) })
            if (-not $errors.Count -or $elsewhere.Count) { throw "BLOCKED: the code at $short does not build:`n$(($build.Output -match ' error ' | Select-Object -Unique -First 5) -join "`n")" }
            foreach ($group in ($errors | Group-Object File)) {
                $lines = [IO.File]::ReadAllLines($group.Name); $methods = @(Get-TestMethods $lines)
                $drop = New-Object 'System.Collections.Generic.HashSet[int]'; $whole = $false
                foreach ($n in ($group.Group.Line | Sort-Object -Unique)) {
                    $method = $methods | Where-Object { $n -ge $_.Start -and $n -le $_.End } | Select-Object -First 1
                    if ($method) { $noBuild[$method.FullName] = $true; foreach ($k in $method.Start..$method.End) { [void]$drop.Add($k) } }
                    elseif ($lines[$n - 1].Trim() -match '^using\s') { [void]$drop.Add($n) }   # a namespace that did not exist yet
                    else { $whole = $true }
                }
                if ($whole) { foreach ($method in $methods) { $noBuild[$method.FullName] = $true }; Remove-Item -LiteralPath $group.Name -Force; continue }
                [IO.File]::WriteAllLines($group.Name, [string[]]@(for ($k = 1; $k -le $lines.Count; $k++) { if (-not $drop.Contains($k)) { $lines[$k - 1] } }))
            }
        }
        if (-not $built) { throw 'BLOCKED: the old code still does not build after setting aside the tests that need new code' }

        # 3. Run the tests: the runnable ones on the old code, all of them on the current code.
        $results = Join-Path $temp 'results'
        $filterOf = { param($list) ($list | ForEach-Object { "FullyQualifiedName=$($_.FullName)" }) -join '|' }
        $runnable = @($tests.Values | Where-Object { -not $noBuild.Contains($_.FullName) })
        $before = @{}
        if ($runnable.Count) {
            Invoke-Tool $work dotnet @('test', $solution.Name, '--no-build', '--nologo', '--filter', (& $filterOf $runnable), '--logger', 'trx', '--results-directory', (Join-Path $results 'before')) | Out-Null
            $before = Read-Trx (Join-Path $results 'before')
        }
        $current = Invoke-Tool $root dotnet @('test', $solution.Name, '--nologo', '--filter', (& $filterOf @($tests.Values)), '--logger', 'trx', '--results-directory', (Join-Path $results 'now'))
        $now = Read-Trx (Join-Path $results 'now')
        if (-not $now.Count -and ($current.Output -match ': error ')) {
            Write-Output 'FAILS NOW        the current code does not build:'
            $current.Output -match ': error ' | Select-Object -Unique -First 5 | Write-Output
            $code = 1
        } else {
            # 4. One line per test.
            $count = [ordered]@{}; $failed = $false
            foreach ($test in $tests.Values) {
                $status, $note = if ($now[$test.FullName] -eq 'Failed') { 'FAILS NOW', 'fails on the current code' }
                    elseif ($now[$test.FullName] -ne 'Passed') { 'NOT RUN', 'the test run did not run it' }
                    elseif ($noBuild.Contains($test.FullName)) { 'NO BUILD BEFORE', 'needs code that did not exist yet; proves nothing about behavior' }
                    elseif ($before[$test.FullName] -eq 'Failed') { 'RED BEFORE', '' }
                    elseif ($before[$test.FullName] -eq 'Passed') { 'PASSES BEFORE', 'passes on the old code too: keep it only if it pins a required behavior, and say why' }
                    else { 'NOT RUN BEFORE', 'the old code did not run it' }
                Write-Output ('{0,-16} {1}{2}' -f $status, $test.Short, $(if ($note) { "   ($note)" }))
                $count[$status] = 1 + [int]$count[$status]
                if ($status -notin 'RED BEFORE', 'NO BUILD BEFORE', 'PASSES BEFORE') { $failed = $true }
            }
            if ($count['FAILS NOW'] -and -not (Test-Docker)) { throw 'BLOCKED: Docker is not running, so the database tests cannot run' }
            if ($srcChanged -and -not $count['RED BEFORE'] -and $count['NO BUILD BEFORE'] -and $newModules -and -not $oldCode) {
                Write-Output "NEW MODULE       $($newModules -join ', ') had no use case at $short, so no test could fail on its old code (a warning)"
            } elseif ($srcChanged -and -not $count['RED BEFORE']) { Write-Output "NO RED TEST      code under src/ changed, but none of the new or changed tests fails on the code at $short$(if ($Refactor) { ' (refactor: a warning)' })"; if (-not $Refactor) { $failed = $true } }
            if ($helpers) { Write-Output "Also changed outside test methods, so run the whole suite: $($helpers -join ', ')" }
            $summary = ($count.GetEnumerator() | ForEach-Object { "$($_.Value) $($_.Key.ToLower())" }) -join ', '
            Write-Output $(if ($failed) { "RESULT: FAIL ($summary)" } else { "RESULT: PASS ($summary)" })
            $code = [int]$failed
        }
    }
} catch {
    $message = "$($_.Exception.Message)"
    Write-Output $(if ($message -like 'BLOCKED: *') { $message } else { "BLOCKED: $message" })
    $code = 2
} finally {
    if ($work -and (Test-Path -LiteralPath $work)) { Invoke-Tool $root git @('worktree', 'remove', '--force', $work) | Out-Null }
    Invoke-Tool $root git @('worktree', 'prune') | Out-Null
    if ($temp -and (Test-Path -LiteralPath $temp)) { Remove-Item -LiteralPath $temp -Recurse -Force -ErrorAction SilentlyContinue }
}
exit $code
