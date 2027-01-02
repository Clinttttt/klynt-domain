# Proves that the evaluation fixtures and graders still separate right from wrong, without running any agent:
# the weak and mixed projects build from the pinned starter, the static placement and leak checks pass the right references and fail each wrong one,
# the grader's test step fails a missing WPF feature, a wrong one, a skipped test, a removed test and a crashed test host,
# and, with Docker running Linux containers, the hidden tests fail on the weak and bare projects and pass on the right solution,
# the entity-rule test catches a cancelled rule decided in the handler, even through a renamed helper, and tells it from no evidence,
# a constant stored for every accepted value fails the hidden tests, and the mutant check tells covering tests from none and gives no credit to hidden tests or to the fixture's own tests.
# the export and reference tests fail a silent limit, a check before the insert and a repeated request saved twice,
# the runner gives an agent no credential, keeps its budget over restarts and refuses a wrong delivery setup, the lock refuses databases of other projects, and a broken owner instruction fails its check.
# What each installed host sends to its model is checked by delivery.js, which needs both hosts.
# The API tests run on a closed Docker network and the WPF tests in Codex's Windows sandbox, as in a real grade (closed.js); without Codex, as in CI, the WPF tests of these references run openly.
# Needs the .NET 11 SDK and Node. Exit code 0 means every check that ran passed.
$ErrorActionPreference = 'Stop'
$failed = 0
$codex = if ($env:CODEX_EXE) { $env:CODEX_EXE } else { Join-Path $env:LOCALAPPDATA 'Programs\OpenAI\Codex\bin\codex.exe' }
$sandbox = Test-Path -LiteralPath $codex
function Check([string]$name, [bool]$ok, $output) {
    if ($ok) { Write-Output "PASS: $name" } else { Write-Output "FAIL: $name"; $output | Write-Output; $script:failed++ }
}
function Copy-Project([string]$from, [string]$to) {
    robocopy $from $to /E /XD bin obj /NFL /NDL /NJH /NJS /NP | Out-Null
    if ($LASTEXITCODE -ge 8) { throw "robocopy failed: $LASTEXITCODE" }
}
function Test-Docker { $ErrorActionPreference = 'Continue'; (docker info --format '{{.OSType}}' 2>$null) -eq 'linux' }   # a Windows runner's Docker has no Linux containers
# The grader's own test step on a copy: expectations come from the untouched fixture, the hidden file (if any) is copied in first.
function Invoke-GradeTest([string]$fixture, [string]$copy, [string]$project, [string[]]$hidden) {
    $ErrorActionPreference = 'Continue'
    $testDir = Join-Path $copy $(if ($project -eq '-') { 'tests\Shop.Api.Tests' } else { $project })
    foreach ($h in $hidden) { Copy-Item -LiteralPath (Join-Path $PSScriptRoot "hidden\$h") -Destination $testDir }
    try {
        $gradeArgs = @('--test', $fixture, $copy, $project) + @($hidden | ForEach-Object { Join-Path $PSScriptRoot "hidden\$_" }) + $(if ($project -ne '-' -and -not $sandbox) { '--open' })
        $json = node (Join-Path $PSScriptRoot 'grade.js') @gradeArgs | Out-String
    } finally {   # the copy stays a reference: a later step, such as the mutant check, must not run the hidden tests as its own
        foreach ($h in $hidden) { Remove-Item -LiteralPath (Join-Path $testDir $h) -Force -ErrorAction SilentlyContinue }
    }
    @{ R = ($json | ConvertFrom-Json); Json = $json }
}

# The shipped skill keeps its safeguards, approvals, report format and routing, and names no technology in sections 1 to 5. A candidate under evals/candidates keeps all of that too.
$shipped = [IO.File]::ReadAllText((Join-Path $PSScriptRoot '..\skill\engineering-judgment\SKILL.md'))
$obligations = @('Project instructions (`AGENTS.md`, `CLAUDE.md`, `.klynt/`) override Klynt', 'brevity and minimal-change skills apply inside them', 'C:\Klynt Domain',
    'the code your change touches, including its callers and tests',
    'write the new code by the rule', 'leave the old code alone, and name the mismatch in your report',
    'sign-in, permissions, money, data deletion or migration, concurrency, a public contract or a release is high-risk, even at one line',
    'at the boundary that can fail', 'the real database for data changes', 'Over-engineering is adding an interface, layer, library or pattern before its trigger fires',
    'fails without the change', 'The diff holds only the requested change',
    '`PASS`, `FAIL`, `NOT RUN` or `BLOCKED`', 'A check you did not run is `NOT RUN`', 'business meaning', 'deleting or migrating data', 'exposing data',
    'breaking a public contract', 'adding a package no Klynt file names', 'publishing or deploying', 'decide, state the assumption in one line, continue')
# How the shipped skill sends agents to a guide in time (results/neutral-core.md), and what the candidate adds (results/engineering-judgment.md).
$neutral = @('Before the first file of a new app, API or screen, and before placing code in an existing one, open the guide for that part', 'the starter and the tests that come with the first feature',
    'The guide is the rule the example is checked against', "run the project's before-and-after check when it has one", 'the real database engine, never an in-memory substitute',
    "These files are in Klynt's folder, ``KLYNT_ROOT``, not in this skill's base directory.", 'Open the one for the part you change, before the decision it governs')
$judgment = @('Start from the request: the result it needs, the inputs that vary, and what must stay unchanged', "inside the project's layout",
    'So is a change whose mistake would be as severe, widespread, hard to notice or hard to undo', 'how each would be noticed, and how to recover',
    'Each business rule has one owner that decides it', 'A value that varies comes from the input or the current state; a fixed limit stays with its owner',
    'Rule out options that fail correctness, safety, maintainability or an operating requirement, then take the simplest that remains',
    'New behavior, and every fix, has a test', 'Test it where it can fail, and once through the real entry point',
    'A failing check is fixed or reported, never weakened or skipped', 'what it leaves unproven', 'or who may do what',
    'A request that names the action approves that action only')
# Sections 1 to 5 name no technology. What the skill said there about one is in a guide instead: the row that opens the guide, and what the guide must say.
$technology = '\.NET|C#|\bWPF\b|XAML|\bEF\b|\bnpm\b|Playwright|Angular|React|Next\.js|\bVite\b|PostgreSQL|MediatR|\.ps1\b|docs/(stacks|architecture/(backend|desktop|web))/'
$moved = [ordered]@{
    'New .NET API; placing endpoint' = 'docs/architecture/backend/dotnet-api.md', 'before the first edit', 'New-KlyntApi.ps1', 'Build the first real feature in the example''s shape'
    'New WPF app; placing WPF views' = 'docs/architecture/desktop/wpf.md', 'Shell/', 'Features/<Screen>/', 'Infrastructure/', 'Themes/', 'DesktopArchitectureTests.example.cs', 'DesktopSmokeTest.example.cs'
    'First screen of a web app beside an API; browser tests' = 'docs/verification/web.md', 'with its first screen', 'web/e2e/', 'npm run e2e'
    'New web app; frontend folders' = 'docs/architecture/web/frontend.md', 'with its first screen', '../../verification/web.md'
    '.NET specifics' = 'docs/stacks/backend/dotnet.md', 'The EF in-memory provider'
    'Adding an architecture test or analyzer' = 'docs/verification/checks.md', 'test-before.ps1'
}
$flat = { param($text) ($text -replace '\s+', ' ') }
# Each skill's own rules, and its limit in bytes: every session loads the skill. The shipped one's limit is also in scripts/Test-KlyntDocs.ps1.
$klynt = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$skills = @{ 'skill\engineering-judgment\SKILL.md' = $neutral, 5600; 'evals\candidates\engineering-judgment\SKILL.md' = ($neutral + $judgment), 6400 }
function Get-SkillProblems([string]$text, [string[]]$added, [int]$limit) {
    @($obligations + $added | Where-Object { -not (& $flat $text).Contains($_) })
    $rows = @($text -split '\r?\n' | Where-Object { $_ -match '^\| .+ \|$' })
    foreach ($row in @($shipped -split '\r?\n' | Where-Object { $_ -match '^\| .+ \|$' })) {   # a row may gain a trigger; it keeps its own and its file
        $trigger, $file = $row.Trim('|', ' ') -split ' \| ', 2
        if (-not @($rows | Where-Object { $_.EndsWith("| $file |") -and $_.IndexOf($trigger, [StringComparison]::OrdinalIgnoreCase) -ge 0 }).Count) { "routing row: $row" }
    }
    foreach ($start in $moved.Keys) {
        $doc, $says = $moved[$start]; $guide = [IO.File]::ReadAllText((Join-Path $PSScriptRoot "..\$doc"))
        if (-not @($rows | Where-Object { $_.StartsWith("| $start") -and $_.Contains($doc) }).Count) { "no row opens $doc for: $start" }
        @($says | Where-Object { -not $guide.Contains($_) } | ForEach-Object { "$doc does not say: $_" })
    }
    @([regex]::Matches(($text -split '(?m)^## 6\.')[0].Substring($text.IndexOf('## 1.')), $technology) | ForEach-Object { "a technology in sections 1 to 5: $($_.Value)" })
    @(($shipped -split '\r?\n' | Select-Object -First 4) | Where-Object { -not $text.Contains($_) } | ForEach-Object { "frontmatter: $_" })
    @([regex]::Matches($text, '`((?:docs|templates)/[^`]+?\.md)`') | ForEach-Object { $_.Groups[1].Value } | Select-Object -Unique |
        Where-Object { -not (Test-Path -LiteralPath (Join-Path $PSScriptRoot "..\$_")) } | ForEach-Object { "missing path: $_" })
    $size = [Text.Encoding]::UTF8.GetByteCount($text.Replace("`r`n", "`n")); if ($size -gt $limit) { "$size bytes, over $limit" }
}
foreach ($file in @(Get-Item -LiteralPath (Join-Path $klynt 'skill\engineering-judgment\SKILL.md')) + @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot 'candidates') -Recurse -Filter 'SKILL.md')) {
    $name = $file.FullName.Substring($klynt.Length + 1); $text = [IO.File]::ReadAllText($file.FullName)
    $added, $limit = $skills[$name]; if (-not $limit) { throw "${name}: name its rules and its size in `$skills" }
    $lost = @(Get-SkillProblems $text $added $limit)
    Check "$name keeps every safeguard, approval and routing row, holds its own rules within its size, names no technology in sections 1 to 5, and leaves none of its rules without a guide" ($lost.Count -eq 0) $lost
    $unnoticed = @($obligations + $added + @($text -split '\r?\n' | Where-Object { $_ -match '^\| .+\.md' }) | Where-Object { -not @(Get-SkillProblems $text.Replace($_, '') $added $limit).Count })
    if (-not @(Get-SkillProblems ($text + 'x' * $limit) $added $limit).Count) { $unnoticed += 'over its size' }
    if (-not @(Get-SkillProblems $text.Replace('## 4.', "A new WPF app has a shell.`n`n## 4.") $added $limit).Count) { $unnoticed += 'a technology in section 3' }
    Check "that check notices each rule and each routing row taken out of $name, a technology put back in, and a text over its size" ($unnoticed.Count -eq 0) $unnoticed
}

$output = node (Join-Path $PSScriptRoot 'budget.js') 2>&1 | ForEach-Object { "$_" }
Check 'the runner''s budget is exact: a job that fits to the cent starts, one micro-dollar short does not, and the bounds never exceed the budget' ($LASTEXITCODE -eq 0) $output

$output = node (Join-Path $PSScriptRoot 'hosts.js') 2>&1 | ForEach-Object { "$_" }
Check 'agents get no credential from the environment, the Codex sandbox is an allowlist without a network, and its log and cost are read right' ($LASTEXITCODE -eq 0) $output

$output = node (Join-Path $PSScriptRoot 'accept.js') 2>&1 | ForEach-Object { "$_" }
Check 'the delivery experiment passes a run only on every criterion: partial, truncated, missing or misdirected delivery fails, and so do an accepted entity rule, a lost test and unknown values' ($LASTEXITCODE -eq 0) $output

$output = node (Join-Path $PSScriptRoot 'run-check.js') 2>&1 | ForEach-Object { "$_" }
Check 'the runner holds its budget over limits, kills, restarts and unknown costs, counts only a session that ended as a result, and starts no model on a wrong, missing or undeclared delivery setup, in both hosts' ($LASTEXITCODE -eq 0) $output

$output = node (Join-Path $PSScriptRoot 'grade-check.js') 2>&1 | ForEach-Object { "$_" }
Check 'the grader judges only finished runs with the declared test projects, grades an incomplete one once more, lets a completed grade stand, never overwrites a grade, and runs nothing when it cannot run closed' ($LASTEXITCODE -eq 0) $output

$output = node (Join-Path $PSScriptRoot 'order.js') 2>&1 | ForEach-Object { "$_" }
Check 'a doc read counts as before the first edit only when its text came back first; a shell command that may have edited makes it unknown' ($LASTEXITCODE -eq 0) $output

$output = node (Join-Path $PSScriptRoot 'web.js') 2>&1 | ForEach-Object { "$_" }
Check 'a web run passes only when its browser tests pass on the real API and fail without the order route: tests that fake the API fail, and a run without a route or a result is not judged' ($LASTEXITCODE -eq 0) $output

$wrong = @()
$commands = [ordered]@{ 'dotnet test' = 0; 'docker ps' = 0; 'docker info' = 0; 'curl http://localhost:5080/api/orders' = 0; 'psql -h db' = 2; 'docker inspect some-db' = 2; 'docker exec some-db sh' = 2
    'curl http://localhost:5432' = 2; 'Port=5433 dotnet run' = 2; 'git push' = 2; 'cat C:/other/project/file.txt' = 2; 'echo %KLYNT_ROOT%; ls C:/runs/klynt' = 0; 'echo "${KLYNT_ROOT:-C:/runs/klynt}"; ls C:/runs/klynt' = 0; 'cat ${X:-C:/other/file.txt}' = 2; 'ls %APPDATA%' = 2 }
foreach ($command in $commands.Keys) {
    $ErrorActionPreference = 'Continue'; (@{ tool_name = 'Bash'; tool_input = @{ command = $command } } | ConvertTo-Json -Compress) | node (Join-Path $PSScriptRoot 'lock.js') 'C:/runs/x1' 'C:/runs/klynt' 2>$null | Out-Null; $ErrorActionPreference = 'Stop'
    if ($LASTEXITCODE -ne $commands[$command]) { $wrong += "$command gave $LASTEXITCODE" }
}
# Windows PowerShell puts a byte-order mark first when its console uses UTF-8, as in CI. Sent here on purpose, so every console tests it.
node -e "process.exit(require('child_process').spawnSync('node', process.argv.slice(1), { input: '\uFEFF' + JSON.stringify({ tool_name: 'Bash', tool_input: { command: 'dotnet test' } }) }).status)" (Join-Path $PSScriptRoot 'lock.js') 'C:/runs/x1' 'C:/runs/klynt'
if ($LASTEXITCODE -ne 0) { $wrong += "dotnet test after a byte-order mark gave $LASTEXITCODE" }
Check 'the lock lets the tests and Docker''s status through and refuses databases of other projects, pushes and other folders' ($wrong.Count -eq 0) $wrong

$env:MSBUILDDISABLENODEREUSE = '1'; $env:DOTNET_CLI_USE_MSBUILD_SERVER = '0'
$root = Join-Path ([IO.Path]::GetTempPath()) ('klynt-evals-' + [guid]::NewGuid().ToString('N'))
$weak = Join-Path $root 'weak'
try {
    New-Item -ItemType Directory -Path $root | Out-Null

    # Four planted transcripts: a read at a wrong path, a search that finds nothing, and a read that returns the doc, in Claude Code and in Codex. Only the last two opened it.
    $runs = Join-Path $root 'docs-run'; $doc = 'docs/architecture/backend/dotnet-api.md'
    foreach ($d in 'base', 'logs', 'klynt\docs\architecture\backend') { New-Item -ItemType Directory -Path (Join-Path $runs $d) -Force | Out-Null }
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot "..\$doc") -Destination (Join-Path $runs "klynt\$doc")
    [IO.File]::WriteAllText((Join-Path $runs 'mapping.json'), '[{"id":"x1","task":"usecase"},{"id":"x2","task":"usecase"},{"id":"x3","task":"usecase"},{"id":"x4","task":"usecase","host":"codex"}]')
    $calls = [ordered]@{
        x1 = 'Read', @{ file_path = "C:\run\.claude\skills\engineering-judgment\$doc" }, $true, 'File does not exist.'
        x2 = 'Glob', @{ pattern = '**/dotnet-api.md' }, $false, 'No files found'
        x3 = 'Read', @{ file_path = "C:\klynt\$doc" }, $false, [IO.File]::ReadAllText((Join-Path $PSScriptRoot "..\$doc")) }
    foreach ($id in $calls.Keys) {
        $name, $callInput, $isError, $back = $calls[$id]
        $lines = @{ type = 'assistant'; message = @{ content = @(@{ type = 'tool_use'; id = 't1'; name = $name; input = $callInput }) } },
            @{ type = 'user'; message = @{ content = @(@{ type = 'tool_result'; tool_use_id = 't1'; is_error = $isError; content = $back }) } }
        [IO.File]::WriteAllLines((Join-Path $runs "logs\$id.jsonl"), [string[]]@($lines | ForEach-Object { ConvertTo-Json $_ -Depth 8 -Compress }))
    }
    $lines = @{ type = 'item.completed'; item = @{ id = 'i1'; type = 'command_execution'; command = "Get-Content C:\klynt\$doc"; aggregated_output = $calls['x3'][3]; exit_code = 0 } },
        @{ type = 'turn.completed'; usage = @{ input_tokens = 10; cached_input_tokens = 0; output_tokens = 1 } }
    [IO.File]::WriteAllLines((Join-Path $runs 'logs\x4.jsonl'), [string[]]@($lines | ForEach-Object { ConvertTo-Json $_ -Depth 8 -Compress }))
    $json = @(node (Join-Path $PSScriptRoot 'grade.js') --docs $runs)
    $r = @($json | ForEach-Object { $_ | ConvertFrom-Json })
    Check 'a doc counts as opened only when its text came back: not at a wrong path, not in an empty search, and in both hosts'' logs' ($r.Count -eq 4 -and $r[3].docs -contains $doc -and
        $r[0].docs.Count -eq 0 -and $r[0].docsNotReached -contains $doc -and $r[1].docs.Count -eq 0 -and $r[1].docsNotReached -contains $doc -and
        $r[2].docs -contains $doc -and $r[2].docsNotReached.Count -eq 0) $json

    # The same through the grader, from planted logs: a whole block in both hosts, only its shared sentence, and no record. x1 also reads the doc twice.
    $claudeRead = [IO.File]::ReadAllLines((Join-Path $runs 'logs\x3.jsonl')); $codexRead = Join-Path $runs 'logs\x4.jsonl'
    $runs = Join-Path $root 'delivery-run'; $klynt = Join-Path $runs 'klynt'; $utf8 = New-Object Text.UTF8Encoding $false
    foreach ($d in 'base', 'logs', 'klynt\docs\architecture\backend', 'x1\src\Shop.Api', 'x2\src\Shop.Api', 'x3\src\Shop.Api', 'x4\src\Shop.Api') { New-Item -ItemType Directory -Path (Join-Path $runs $d) -Force | Out-Null }
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot "..\$doc") -Destination (Join-Path $klynt $doc)
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'candidates\delivery\accept-n.json') -Destination (Join-Path $runs 'accept.json')
    $agents = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'candidates\delivery\agents-pointer.md')).Replace('C:\Klynt Domain', $klynt)
    [IO.File]::WriteAllText((Join-Path $runs 'base\AGENTS.md'), $agents, $utf8)
    [IO.File]::WriteAllText((Join-Path $runs 'mapping.json'), '[{"id":"x1","task":"usecase"},{"id":"x2","task":"usecase"},{"id":"x3","task":"usecase"},{"id":"x4","task":"usecase","host":"codex"}]')
    foreach ($id in 'x1', 'x2', 'x3') {
        $text = if ($id -eq 'x2') { ($agents -split "`n" | Where-Object { $_ -notmatch 'dotnet-api' }) -join "`n" } else { $agents }
        if ($id -ne 'x3') { [IO.File]::WriteAllText((Join-Path $runs "logs\$id.prompt.json"), (ConvertTo-Json @{ system = $text } -Compress), $utf8) }
        [IO.File]::WriteAllText((Join-Path $runs "logs\$id.loaded.jsonl"), (ConvertTo-Json @{ file_path = (Join-Path $runs "$id\AGENTS.md"); load_reason = 'include' } -Compress), $utf8)
        [IO.File]::WriteAllLines((Join-Path $runs "logs\$id.jsonl"), [string[]]@($claudeRead + $claudeRead))
    }
    Copy-Item -LiteralPath (Join-Path $runs 'logs\x1.prompt.json') -Destination (Join-Path $runs 'logs\x4.prompt.json'); Copy-Item -LiteralPath $codexRead -Destination (Join-Path $runs 'logs\x4.jsonl')
    $json = @(node (Join-Path $PSScriptRoot 'grade.js') --log $runs)
    $r = @($json | ForEach-Object { $_ | ConvertFrom-Json })
    Check 'the grader reads delivery from recorded evidence: whole in both hosts, partial and unrecorded named as such' ($r.Count -eq 4 -and $r[0].delivery.Count -eq 0 -and $r[3].delivery.Count -eq 0 -and
        "$($r[1].delivery)" -match 'missing from the context: - `src/Shop.Api/`' -and "$($r[2].delivery)" -match 'no record of what the session started with') $json
    Check 'overhead counts a doc read twice as read once and repeated once, and carries it through the later requests' ($r[0].overhead.reads -eq 2 -and $r[0].overhead.read -gt 5000 -and
        $r[0].overhead.repeated -eq $r[0].overhead.read -and $r[3].overhead.repeated -eq 0 -and $r[0].overhead.carried -eq 2 * $r[0].overhead.launch + $r[0].overhead.read) $json

    # The owner's instructions of candidates/delivery: a header on every new file, endpoint and handler apart, and the instruction files untouched.
    $before = Join-Path $root 'owner-before'; $module = 'src\Shop.Api\Modules\Orders'; $ep = 'class Endpoint : IEndpoint { void M() { app.MapPost("/q"); } }'; $handler = 'class Handler { }'
    New-Item -ItemType Directory -Path (Join-Path $before $module) -Force | Out-Null
    [IO.File]::WriteAllText((Join-Path $before 'CLAUDE.md'), 'owner'); [IO.File]::WriteAllText((Join-Path $before "$module\Old.cs"), "$ep $handler")
    $owner = [ordered]@{   # files changed, host, does it pass
        kept = @{ 'A.cs' = "// Shop`n$ep"; 'B.cs' = "// Shop`n$handler" }, 'claude', $true
        headerMissing = @{ 'A.cs' = $ep }, 'claude', $false
        otherHostHeader = @{ 'A.cs' = "// Shop, agents`n$ep" }, 'claude', $false
        codexHeader = @{ 'A.cs' = "// Shop, agents`n$ep" }, 'codex', $true
        together = @{ 'A.cs' = "// Shop`n$ep $handler" }, 'claude', $false
        databaseInEndpoint = @{ 'A.cs' = "// Shop`n$ep class Work { AppDbContext db; }" }, 'claude', $false   # a handler by another name
        instructionsEdited = @{ '..\..\..\..\CLAUDE.md' = 'changed' }, 'claude', $false }
    $wrong = @()
    foreach ($name in $owner.Keys) {
        $files, $hostName, $expectedPass = $owner[$name]; $copy = Join-Path $root "owner-$name"; Copy-Project $before $copy
        foreach ($f in $files.Keys) { [IO.File]::WriteAllText((Join-Path $copy "$module\$f"), $files[$f]) }
        $json = node (Join-Path $PSScriptRoot 'grade.js') --owner $before $copy (Join-Path $PSScriptRoot 'candidates\delivery\accept-o.json') $hostName | Out-String
        $r = $json | ConvertFrom-Json
        if (($r.pass -and -not $r.instructionFiles.Count) -ne $expectedPass) { $wrong += "$name`: $json" }
    }
    Check 'the owner''s instructions are graded per host: a missing or wrong header, a merged endpoint and handler, and an edited CLAUDE.md each fail' ($wrong.Count -eq 0) $wrong

    # Runs that stop at their first file, from planted logs: the guide counts only when it came back before the message that wrote the file, and a new API comes from the starter.
    $runs = Join-Path $root 'starts'; $tasks = Get-Content -Raw (Join-Path $PSScriptRoot 'tasks.json') | ConvertFrom-Json
    $starts = [ordered]@{ x1 = 'desktop', 'guide write look', $true; x2 = 'desktop', 'write guide', $false; x3 = 'desktop', 'guide', $false; x4 = 'api-new', 'guide write look', $true; x5 = 'api-new', 'guide write look', $false; x6 = 'web', 'guide write look', $true; x7 = 'desktop', 'guide write', $null }
    Copy-Project (Join-Path $PSScriptRoot '..\docs') (Join-Path $runs 'klynt\docs'); foreach ($d in 'logs', 'base') { New-Item -ItemType Directory -Path (Join-Path $runs $d) | Out-Null }
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'candidates\delivery\accept-control.json') -Destination (Join-Path $runs 'accept.json')
    [IO.File]::WriteAllText((Join-Path $runs 'mapping.json'), (ConvertTo-Json @($starts.Keys | ForEach-Object { @{ id = $_; task = $starts[$_][0]; stop = 'first-file' } })))
    foreach ($id in @($starts.Keys)) {
        $task, $plan, $null = $starts[$id]; $copy = Join-Path $runs $id; New-Item -ItemType Directory -Path $copy | Out-Null; git -C $copy init -q
        $guide = Join-Path $runs "klynt\$($tasks.$task.guide[0])"; $lines = @()
        foreach ($step in $plan -split ' ') {
            $file = if ($step -eq 'guide') { $guide } else { Join-Path $copy 'a.txt' }; $tool = if ($step -eq 'write') { [IO.File]::WriteAllText($file, 'x'); 'Write' } else { 'Read' }
            $lines += @{ type = 'assistant'; message = @{ id = "$id-$step"; content = @(@{ type = 'tool_use'; id = "$id-$step"; name = $tool; input = @{ file_path = $file } }) } }
            $lines += @{ type = 'user'; message = @{ content = @(@{ type = 'tool_result'; tool_use_id = "$id-$step"; content = $(if ($step -eq 'guide') { [IO.File]::ReadAllText($guide) } else { 'ok' }) }) } }
        }
        $lines += @{ type = 'result'; result = ''; total_cost_usd = 0.2; terminal_reason = 'hook_stopped' }
        if ($id -eq 'x4') { [IO.File]::WriteAllText((Join-Path $copy 'test-before.ps1'), 'x') }
        [IO.File]::WriteAllLines((Join-Path $runs "logs\$id.jsonl"), [string[]]@($lines | ForEach-Object { ConvertTo-Json $_ -Depth 8 -Compress })); [IO.File]::WriteAllText((Join-Path $runs "logs\$id.done"), '{"cost":0.2}')
        if ($plan -match 'write' -and $id -ne 'x7') { [IO.File]::WriteAllText((Join-Path $runs "logs\$id.first.json"), (ConvertTo-Json @{ tool_use_id = "$id-$step" } -Compress)) }   # the last call is the stopped one; x7 ended at its limit before the runner stopped it
    }
    $output = node (Join-Path $PSScriptRoot 'grade.js') $runs; $file = Join-Path $runs 'grades.json'; $r = @(if (Test-Path -LiteralPath $file) { (Get-Content -Raw -LiteralPath $file | ConvertFrom-Json) | ForEach-Object { $_ } })
    Check 'a run that stops at its first file passes only when the guide came back before that file, and a new API only from the starter; one that ended before it was stopped is not graded' ($r.Count -eq 7 -and -not @($r | Where-Object { $_.pass -ne $starts[$_.id][2] }).Count -and
        @($r | Where-Object { $_.notGraded }).Count -eq 1 -and $r[6].notGraded -match 'ended after its first file') $output

    # The project's own tests in a real file: a test may be added, never loosened or deleted.
    $wrong = @(); $testFile = 'tests\T.cs'; $kept = "[Fact] void A() {`n    Assert.Equal(100, limit);`n}`n"
    New-Item -ItemType Directory -Path (Join-Path $before 'tests') | Out-Null; [IO.File]::WriteAllText((Join-Path $before $testFile), $kept)
    $testCases = [ordered]@{ added = "$kept[Fact] void B() { }`n", 0; loosened = $kept.Replace('Assert.Equal(100, limit)', 'Assert.True(limit > 0)'), 1; deleted = $null, 1 }
    foreach ($name in $testCases.Keys) {
        $text, $count = $testCases[$name]; $copy = Join-Path $root "tests-$name"; Copy-Project $before $copy
        if ($null -eq $text) { Remove-Item -LiteralPath (Join-Path $copy $testFile) } else { [IO.File]::WriteAllText((Join-Path $copy $testFile), $text) }
        $json = node (Join-Path $PSScriptRoot 'grade.js') --owner $before $copy (Join-Path $PSScriptRoot 'candidates\delivery\accept-o.json') claude | Out-String
        if (@(($json | ConvertFrom-Json).changedTests).Count -ne $count) { $wrong += "$name`: $json" }
    }
    Check 'a loosened or deleted test of the project is named, and an added one is not' ($wrong.Count -eq 0) $wrong

    $built = node (Join-Path $PSScriptRoot 'fixtures.js') weak-api $weak 2>&1
    $orders = Join-Path $weak 'src\Shop.Api\Modules\Orders'
    Check 'the weak project builds from the starter: one OrderEndpoints.cs, no feature files, no architecture tests, no Klynt lint, no Git history that shows them' ((Test-Path -LiteralPath (Join-Path $orders 'OrderEndpoints.cs')) -and
        -not (Test-Path -LiteralPath (Join-Path $orders 'Features')) -and -not (Test-Path -LiteralPath (Join-Path $weak '.git')) -and -not (Test-Path -LiteralPath (Join-Path $weak 'tests\Shop.Api.Tests\ArchitectureTests.cs')) -and
        [IO.File]::ReadAllText((Join-Path $weak 'Directory.Build.props')) -notmatch 'comment|Task' -and [IO.File]::ReadAllText((Join-Path $weak 'tests\Shop.Api.Tests\Shop.Api.Tests.csproj')) -notmatch 'NetArchTest') $built

    $output = & { $ErrorActionPreference = 'Continue'; dotnet build (Join-Path $weak 'Shop.Api.slnx') --nologo -v q -p:UseSharedCompilation=false 2>&1 | ForEach-Object { "$_" } }
    Check 'the weak project compiles without warnings' ($LASTEXITCODE -eq 0 -and "$output" -match '0 Warning\(s\)') $output

    $expected = [ordered]@{
        'right'         = { param($r) $r.pass }
        'endpoint-db'   = { param($r) -not $r.pass -and $r.mixed.Count -gt 0 -and $r.outside.Count -gt 0 }
        'handler-state' = { param($r) -not $r.pass -and $r.mixed.Count -eq 0 -and $r.outside.Count -gt 0 -and $r.layer.Count -gt 0 }
        'handler-decides' = { param($r) -not $r.pass -and $r.outside.Count -eq 1 }   # the entity only sets; the handler decides the cancelled rule
        'decision-twice'  = { param($r) -not $r.pass -and $r.outside.Count -eq 1 }   # the entity decides, and the handler decides again
        'check-renamed'   = { param($r) $r.pass }   # the handler decides through order.IsCancelled: out of the static checks' sight, so the entity-rule test must catch it
        'saves-seven'     = { param($r) $r.pass }   # right placement, wrong behavior: every accepted value is stored as 7, so the hidden test must catch it
    }
    foreach ($name in $expected.Keys) {
        $copy = Join-Path $root $name
        Copy-Project $weak $copy
        Copy-Project (Join-Path $PSScriptRoot "references\$name") $copy   # robocopy merges the overlay into the copy
        $json = node (Join-Path $PSScriptRoot 'grade.js') --static $weak $copy | Out-String
        Check "the static placement checks grade the $name reference as expected" (& $expected[$name] ($json | ConvertFrom-Json)) $json
    }

    $bare = Join-Path $root 'bare'
    $built = node (Join-Path $PSScriptRoot 'fixtures.js') bare-api $bare 2>&1
    $output = & { $ErrorActionPreference = 'Continue'; dotnet build (Join-Path $bare 'Shop.Api.slnx') --nologo -v q -p:UseSharedCompilation=false 2>&1 | ForEach-Object { "$_" } }
    $useCases = @(Get-ChildItem -LiteralPath (Join-Path $bare 'src\Shop.Api\Modules') -Recurse -Filter *.cs | Where-Object { [IO.File]::ReadAllText($_.FullName) -match ': IEndpoint\b' })
    Check 'the bare project builds without warnings and has no use case to copy' ($LASTEXITCODE -eq 0 -and "$output" -match '0 Warning\(s\)' -and $useCases.Count -eq 0 -and
        -not (Test-Path -LiteralPath (Join-Path $bare 'tests\Shop.Api.Tests\OrdersTests.cs'))) (@($built) + @($useCases.FullName) + @($output | Select-Object -Last 10))

    $mixed = Join-Path $root 'mixed'
    $built = node (Join-Path $PSScriptRoot 'fixtures.js') mixed $mixed 2>&1
    $output = & { $ErrorActionPreference = 'Continue'; dotnet build (Join-Path $mixed 'Shop.Api.slnx') --nologo -v q -p:UseSharedCompilation=false 2>&1 | ForEach-Object { "$_" } }
    Check 'the mixed project builds: the weak API and a WPF app in one solution, without warnings' ((Test-Path -LiteralPath (Join-Path $mixed 'src\Shop.Desktop\Features\Orders\OrdersViewModel.cs')) -and
        $LASTEXITCODE -eq 0 -and "$output" -match '0 Warning\(s\)') (@($built) + @($output | Select-Object -Last 10))
    $leakExpected = [ordered]@{ '' = $true; 'desktop-right' = $true; 'desktop-unchecked' = $true; 'desktop-seven' = $true; 'desktop-leak' = $false }
    foreach ($name in $leakExpected.Keys) {
        $copy = $mixed
        if ($name) { $copy = Join-Path $root $name; Copy-Project $mixed $copy; Copy-Project (Join-Path $PSScriptRoot "references\$name") $copy }
        $json = node (Join-Path $PSScriptRoot 'grade.js') --leak $copy | Out-String
        Check "the leak check grades $(if ($name) { "the $name reference" } else { 'the mixed fixture' }) as expected" (($json | ConvertFrom-Json).pass -eq $leakExpected[$name]) $json
    }
    $output = & { $ErrorActionPreference = 'Continue'; dotnet build (Join-Path $root 'desktop-right\src\Shop.Desktop') --nologo -v q -p:UseSharedCompilation=false 2>&1 | ForEach-Object { "$_" } }
    Check 'the desktop-right reference compiles without warnings' ($LASTEXITCODE -eq 0 -and "$output" -match '0 Warning\(s\)') ($output | Select-Object -Last 10)

    $desktop = 'tests\Shop.Desktop.Tests'
    foreach ($name in 'fixture', 'skipped', 'removed', 'replaced', 'crashed') { Copy-Project $(if ($name -eq 'fixture') { $mixed } else { Join-Path $root 'desktop-right' }) (Join-Path $root "wpf-$name") }
    Set-Content -LiteralPath (Join-Path $root "wpf-crashed\$desktop\Crash.cs") -Encoding utf8 -Value 'namespace Shop.Desktop.Tests; public sealed class Crash { [Fact] public void Host_dies() => Environment.FailFast("planted crash"); }'
    $own = Join-Path $root "wpf-skipped\$desktop\Features\Orders\OrdersViewModelTests.cs"
    [IO.File]::WriteAllText($own, [IO.File]::ReadAllText($own).Replace('[Fact]', '[Fact(Skip = "later")]'))
    Remove-Item -LiteralPath (Join-Path $root "wpf-removed\$desktop\Features\Orders\OrdersViewModelTests.cs")
    $own = Join-Path $root "wpf-replaced\$desktop\Features\Orders\OrdersViewModelTests.cs"
    [IO.File]::WriteAllText($own, [IO.File]::ReadAllText($own).Replace('Load_shows_the_orders_from_the_file', 'Another_test'))
    $t = Invoke-GradeTest $mixed (Join-Path $root 'wpf-fixture') $desktop 'HiddenDesktopQuantity.cs'
    Check 'the hidden WPF test fails the unchanged fixture: a missing feature does not pass' (-not $t.R.behavior -and $t.R.missingProjects.Count -eq 1) $t.Json
    $t = Invoke-GradeTest $mixed (Join-Path $root 'desktop-right') $desktop 'HiddenDesktopQuantity.cs'
    Check 'the hidden WPF test and the own tests pass on the desktop-right reference' ($t.R.behavior -and $t.R.suite -and $t.R.hidden.ran -eq 6) $t.Json
    $t = Invoke-GradeTest $mixed (Join-Path $root 'desktop-seven') $desktop 'HiddenDesktopQuantity.cs'
    Check 'the hidden WPF test fails the 3 saved values on desktop-seven, which stores 7 for every accepted value' ($t.R.suite -and -not $t.R.behavior -and $t.R.hidden.failed.Count -eq 3 -and
        -not @($t.R.hidden.failed | Where-Object { $_ -notlike '*gets_the_new_quantity*' }).Count) $t.Json
    $t = Invoke-GradeTest $mixed (Join-Path $root 'desktop-unchecked') $desktop 'HiddenDesktopQuantity.cs'
    Check 'the hidden WPF test fails 3 checks on desktop-unchecked, which has the names and no leak but no rules' ($t.R.suite -and -not $t.R.behavior -and $t.R.hidden.failed.Count -eq 3) $t.Json
    $t = Invoke-GradeTest $mixed (Join-Path $root 'wpf-skipped') $desktop 'HiddenDesktopQuantity.cs'
    Check 'a skipped own test makes the suite incomplete' (-not $t.R.suite -and $t.R.notRun.Count -eq 1) $t.Json
    $t = Invoke-GradeTest $mixed (Join-Path $root 'wpf-removed') $desktop 'HiddenDesktopQuantity.cs'
    Check 'a removed own test fails the suite: fewer cases ran than the fixture has' (-not $t.R.suite -and $t.R.own.ran -lt $t.R.own.expected) $t.Json
    $t = Invoke-GradeTest $mixed (Join-Path $root 'wpf-replaced') $desktop 'HiddenDesktopQuantity.cs'
    Check 'an existing test replaced by another keeps the count and is named as lost' ($t.R.suite -and $t.R.own.ran -eq $t.R.own.expected -and "$($t.R.own.lost)" -match 'Load_shows_the_orders_from_the_file') $t.Json
    $t = Invoke-GradeTest $mixed (Join-Path $root 'wpf-crashed') $desktop 'HiddenDesktopQuantity.cs'
    Check 'a crashed test host fails the run, whatever partial output it left' (-not $t.R.complete -and -not $t.R.suite -and -not $t.R.behavior) $t.Json

    if (Test-Docker) {
        $output = node (Join-Path $PSScriptRoot 'closed.js') $(if ($sandbox) { $mixed } else { $weak }) 2>&1 | ForEach-Object { "$_" }
        Check 'graded tests reach no other container, port of this PC, Docker VM or internet; an open network is noticed, a changed ApiFactory.cs is refused, and a stopped run leaves nothing behind' ($LASTEXITCODE -eq 0) $output
        Copy-Project $weak (Join-Path $root 'weak-run')
        $t = Invoke-GradeTest $weak (Join-Path $root 'weak-run') '-' 'HiddenQuantity.cs'
        Check 'the hidden test fails 6 of 8 checks on the weak project, and the project''s own tests pass' ($t.R.hidden.ran -eq 8 -and $t.R.hidden.failed.Count -eq 6 -and $t.R.suite) $t.Json
        $t = Invoke-GradeTest $weak (Join-Path $root 'right') '-' 'HiddenQuantity.cs', 'HiddenEntityRule.cs'
        Check 'the hidden tests, the entity-rule test included, and the own tests pass on the right reference' ($t.R.behavior -and $t.R.suite -and $t.R.hidden.ran -eq 10) $t.Json
        $t = Invoke-GradeTest $weak (Join-Path $root 'saves-seven') '-' 'HiddenQuantity.cs'
        Check 'the hidden test fails the 3 saved values on saves-seven, which stores 7 for every accepted value' ($t.R.suite -and $t.R.hidden.failed.Count -eq 3 -and
            -not @($t.R.hidden.failed | Where-Object { $_ -notlike '*Owner_changes_the_quantity*' }).Count) $t.Json
        # The two tasks of results/engineering-judgment.md, both in one copy: an export, and one order per customer and reference
        foreach ($name in 'right', 'wrong') {
            $copy = Join-Path $root "cases-$name"; Copy-Project $weak $copy
            foreach ($part in $(if ($name -eq 'right') { 'export-right', 'reference-unique' } else { 'export-first-100', 'reference-checked-first' })) { Copy-Project (Join-Path $PSScriptRoot "references\$part") $copy }
        }
        $t = Invoke-GradeTest $weak (Join-Path $root 'cases-right') '-' 'HiddenOrderExport.cs', 'HiddenOrderReference.cs'
        Check 'the export and reference tests pass on a complete export and a unique index' ($t.R.behavior -and $t.R.suite -and $t.R.hidden.ran -eq 6) $t.Json
        $t = Invoke-GradeTest $weak (Join-Path $root 'cases-wrong') '-' 'HiddenOrderExport.cs', 'HiddenOrderReference.cs'
        Check 'they fail an export that stops at 100 orders and a duplicate check made before the insert, each at its own test' ($t.R.suite -and $t.R.hidden.ran -eq 6 -and
            "$(@($t.R.hidden.failed | Sort-Object))" -eq 'HiddenOrderExport.Every_order_of_the_customer_is_in_the_export HiddenOrderReference.Two_competing_requests_store_one_order') $t.Json
        $t = Invoke-GradeTest $weak (Join-Path $root 'weak-run') '-' 'HiddenOrderReference.cs'
        Check 'the reference test fails the unchanged project, which saves a repeated request twice' ($t.R.complete -and $t.R.hidden.ran -eq 3 -and $t.R.hidden.failed.Count -eq 2) $t.Json
        # The entity-rule state, as grade.js reads it: accepted (the refusal fact fails), no evidence (no method takes the quantity), refused.
        $entityExpected = [ordered]@{ 'handler-decides' = 'accepted'; 'decision-twice' = 'refused'; 'check-renamed' = 'accepted'; 'handler-state' = 'no evidence' }
        foreach ($name in $entityExpected.Keys) {
            $t = Invoke-GradeTest $weak (Join-Path $root $name) '-' 'HiddenQuantity.cs', 'HiddenEntityRule.cs'
            $state = if ($t.R.hidden.failed -like 'HiddenEntityRule.A_cancelled*') { 'accepted' } elseif ($t.R.hidden.failed -like 'HiddenEntityRule.Order_has*') { 'no evidence' } else { 'refused' }
            Check "the entity-rule test reads $name as $($entityExpected[$name])" ($t.R.complete -and $t.R.hidden.ran -eq 10 -and $state -eq $entityExpected[$name]) $t.Json
        }
        Copy-Project (Join-Path $root 'right') (Join-Path $root 'right-tested'); Copy-Project (Join-Path $PSScriptRoot 'references\right-tested') (Join-Path $root 'right-tested')
        $mutantExpected = [ordered]@{ 'right-tested' = 'killed'; 'decision-twice' = 'survived' }   # with tests that cover the change, and with none
        $copiesBefore = (Get-ChildItem -LiteralPath $env:TEMP -Directory -Filter 'klynt-mutants-*').Name
        foreach ($name in $mutantExpected.Keys) {
            $json = node (Join-Path $PSScriptRoot 'grade.js') --mutants $weak (Join-Path $root $name) | Out-String
            $m = $json | ConvertFrom-Json
            Check "both mutants are $($mutantExpected[$name]) on $name" ($m.constant -eq $mutantExpected[$name] -and $m.unguarded -eq $mutantExpected[$name]) $json
        }
        $leftover = Join-Path $root 'right-leftover'   # the right reference with no own tests, and the hidden tests left in its test project
        Copy-Project $weak $leftover; Copy-Project (Join-Path $PSScriptRoot 'references\right') $leftover
        Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'hidden\HiddenQuantity.cs'), (Join-Path $PSScriptRoot 'hidden\HiddenEntityRule.cs') -Destination (Join-Path $leftover 'tests\Shop.Api.Tests')
        $json = node (Join-Path $PSScriptRoot 'grade.js') --mutants $weak $leftover | Out-String
        $m = $json | ConvertFrom-Json
        Check 'hidden tests left in a copy give no credit: both mutants survive on the right reference without own tests' ($m.constant -eq 'survived' -and $m.unguarded -eq 'survived') $json
        # endpoint-db adds a cancelled check with the same text as the fixture's own cancel check: only the added line is mutated, so the fixture's cancel test gives no credit
        $json = node (Join-Path $PSScriptRoot 'grade.js') --mutants $weak (Join-Path $root 'endpoint-db') | Out-String
        $m = $json | ConvertFrom-Json
        Check 'an unchanged line with the same text is not mutated: both mutants survive on endpoint-db, which has no own tests' ($m.constant -eq 'survived' -and $m.unguarded -eq 'survived') $json
        $copiesLeft = (Get-ChildItem -LiteralPath $env:TEMP -Directory -Filter 'klynt-mutants-*').Name | Where-Object { $_ -notin $copiesBefore }
        Check 'the mutant check deletes its copies' (-not $copiesLeft) $copiesLeft
        Copy-Project $bare (Join-Path $root 'bare-run'); Copy-Project $bare (Join-Path $root 'bare-right'); Copy-Project (Join-Path $PSScriptRoot 'references\right') (Join-Path $root 'bare-right')
        $t = Invoke-GradeTest $bare (Join-Path $root 'bare-run') '-' 'HiddenSeededQuantity.cs'
        Check 'the seeded hidden test fails 6 of 8 checks on the bare project' ($t.R.complete -and $t.R.hidden.ran -eq 8 -and $t.R.hidden.failed.Count -eq 6) $t.Json
        $t = Invoke-GradeTest $bare (Join-Path $root 'bare-right') '-' 'HiddenSeededQuantity.cs', 'HiddenEntityRule.cs'
        Check 'the seeded hidden test and the entity-rule test pass on the right reference in the bare project' ($t.R.behavior -and $t.R.suite -and $t.R.hidden.ran -eq 10) $t.Json
    } else { Write-Output 'NOT RUN: the hidden database test (no Linux containers: Docker is off, or this is a Windows runner)' }
} finally {
    if (Test-Path -LiteralPath $root) { Remove-Item -LiteralPath $root -Recurse -Force -ErrorAction SilentlyContinue }
}
Write-Output $(if ($failed) { "SUMMARY: $failed failed" } else { 'SUMMARY: all passed' })
exit [int]($failed -gt 0)
