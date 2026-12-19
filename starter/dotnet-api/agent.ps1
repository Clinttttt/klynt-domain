# Runs one task with nobody watching: a Claude Code agent works on its own branch, a second agent reviews the commit, and the owner's
# merge of the pull request approves the result.
# Needs Claude Code, Git and the GitHub CLI signed in. From Git Bash: powershell -NoProfile -ExecutionPolicy Bypass -File agent.ps1 "<task>"
#   .\agent.ps1 "Add an optional SKU to products"          branch agent/<name> from the last commit; a pull request at the end
#   .\agent.ps1 "<task>" -Name product-sku -Budget 5        the branch name, and the most the run may spend in US dollars
#   .\agent.ps1 "<task>" -ReviewBudget 2                    the most the review may spend
# Gated work (the ask rules in .claude/settings.json) is approved by this script, as the run's PermissionRequest hook, and listed in the
# pull request. Always refused: the gate's own files, database commands, `migrations remove`, paths outside the run's folder, pushing
# and merging. Before the push, a fresh agent with no edit tools and no approval hook reviews the commit, reruns the checks and marks
# each claim in the report; its review ends the pull request. Only the project's settings and skills load. Records stay in .agent-runs/<name>.
param([Parameter(Position = 0)][string]$Task, [string]$Name, [decimal]$Budget = 5, [decimal]$ReviewBudget = 2, [string]$Approve)   # -Approve <folder>: the hook
$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = $OutputEncoding = New-Object System.Text.UTF8Encoding($false)

if ($Approve) {   # Claude Code sends each request it would ask the owner about; nothing else may be printed here
    function Answer([string]$why) {
        $decision = if ($why) { @{ behavior = 'deny'; message = "Not allowed in an unattended run: $why. Do not work around it: finish what you can and name this step in your report." } } else { @{ behavior = 'allow' } }
        @{ hookSpecificOutput = @{ hookEventName = 'PermissionRequest'; decision = $decision } } | ConvertTo-Json -Depth 4 -Compress
        exit 0
    }
    trap { Answer "the approval hook failed ($_)" }   # fail closed
    $request = [Console]::In.ReadToEnd() | ConvertFrom-Json
    $work = [IO.Path]::GetFullPath($Approve).TrimEnd('\', '/')
    $record = Join-Path (Split-Path $work) 'approved.txt'
    $input_ = $request.tool_input
    if ($request.tool_name -in 'Edit', 'Write', 'MultiEdit', 'NotebookEdit') {
        $path = @($input_.file_path, $input_.notebook_path) | Where-Object { $_ } | Select-Object -First 1
        $full = [IO.Path]::GetFullPath($(if ([IO.Path]::IsPathRooted($path)) { $path } else { Join-Path $work $path }))
        if (-not $full.StartsWith("$work$([IO.Path]::DirectorySeparatorChar)", [StringComparison]::OrdinalIgnoreCase)) { Answer 'that path is outside the run''s folder' }
        $relative = $full.Substring($work.Length + 1).Replace('\', '/')
        if ($relative -match '^\.claude/' -or $relative -eq 'agent.ps1') { Answer 'the owner gate''s own files change only with the owner' }
        Add-Content -LiteralPath $record -Value "edit $relative"; Answer ''
    }
    if ($request.tool_name -eq 'Bash') {
        $command = "$($input_.command)".Trim()
        if ($command -match '[;&|<>`$\r\n]') { Answer 'run gated commands one at a time, without pipes or redirects' }
        if ($command -match '^dotnet add ') { Add-Content -LiteralPath $record -Value "run $command"; Answer '' }
        if ($command -match '^(powershell|pwsh)(\.exe)?( -(NoProfile|NonInteractive|ExecutionPolicy Bypass))* -File (\./|\.\\)?(dev|test-before)\.ps1( [\w.:/-]+)*$') { Answer '' }
    }
    if ($request.tool_name -in 'Read', 'Glob', 'Grep') { Answer 'reading outside the run''s folder and Klynt' }
    Answer "$($request.tool_name) $(if ($request.tool_name -eq 'Bash') { "``$($input_.command)`` " })is not on the unattended list"
}

function Run([scriptblock]$command) {   # a program that fails stops the script
    $ErrorActionPreference = 'Continue'
    $output = & $command 2>&1 | ForEach-Object { "$_" }
    if ($LASTEXITCODE -ne 0) { throw "$command`n$($output -join "`n")" }
    $output
}
if (-not $Task) { throw 'Give the task: .\agent.ps1 "<task>"' }
$root = $PSScriptRoot
if (-not $Name) { $Name = ($Task.ToLowerInvariant() -replace '[^a-z0-9]+', '-').Trim('-'); $Name = $Name.Substring(0, [Math]::Min(40, $Name.Length)).Trim('-') }
$branch = "agent/$Name"
$runs = Join-Path $root ".agent-runs\$Name"; $work = Join-Path $runs 'work'
if (Test-Path -LiteralPath $runs) { throw "$runs exists: give another -Name" }
$base = Run { git -C $root rev-parse --abbrev-ref HEAD }
if ((Run { git -C $root ls-remote --heads origin $branch })) { throw "$branch already exists on GitHub: give another -Name" }
Run { git -C $root worktree add -q -b $branch $work HEAD } | Out-Null

$slash = { param($path) $path.Replace('\', '/') }
$absolute = { param($path) $path = & $slash $path; if ($path -match '^([A-Za-z]):(.*)$') { "/$($Matches[1].ToLowerInvariant())$($Matches[2])" } else { $path } }   # c:/x becomes /c/x
if (-not $env:KLYNT_ROOT) { $env:KLYNT_ROOT = 'C:\Klynt Domain' }   # Klynt's default place; its docs are readable in the run
$klynt = $env:KLYNT_ROOT
$env:BASH_DEFAULT_TIMEOUT_MS = '900000'; $env:BASH_MAX_TIMEOUT_MS = '1200000'   # the database tests start containers
$allow = @('Skill', 'Bash(dotnet *)', 'Bash(git status*)', 'Bash(git diff*)', 'Bash(git log*)', 'Bash(git show*)', 'Bash(ls*)', 'Bash(cat *)', 'Bash(head *)',
    'Bash(tail *)', 'Bash(grep *)', 'Bash(find *)', 'Bash(wc *)', 'Bash(pwd)', 'Bash(cd *)', 'Bash(sed -n *)', 'Bash(docker ps*)', 'Bash(docker info*)')
if (Test-Path -LiteralPath $klynt) { $allow += "Read(/$(& $absolute $klynt)/**)" }
$hook = "`"$(& $slash (Get-Process -Id $PID).Path)`" -NoProfile -ExecutionPolicy Bypass -File `"$(& $slash "$root\agent.ps1")`" -Approve `"$(& $slash $work)`""
$deny = @('Bash(git push*)', 'Bash(git remote*)', 'Bash(gh *)', "Edit(/$(& $absolute $work)/.claude/**)", "Edit(/$(& $absolute $work)/agent.ps1)")
$settings = Join-Path $runs 'settings.json'
[IO.File]::WriteAllText($settings, (@{
    permissions = @{ allow = $allow; deny = $deny }
    hooks = @{ PermissionRequest = @(@{ matcher = '*'; hooks = @(@{ type = 'command'; command = $hook }) }) }
} | ConvertTo-Json -Depth 6))
function Agent([string]$prompt, [string]$settings, [string]$mode, [string]$tools, [decimal]$budget, [string]$name) {   # one headless run in the run's folder
    Push-Location $work
    try {   # shortcut: no time limit, only the budget; add one if a run ever hangs
        $output = $prompt | & claude -p --model sonnet --setting-sources project --strict-mcp-config --permission-mode $mode --settings $settings `
            --tools $tools --output-format stream-json --verbose --no-session-persistence --max-budget-usd $budget
    } finally { Pop-Location }
    [IO.File]::WriteAllLines((Join-Path $runs "$name.jsonl"), [string[]]@($output))   # every step, so the owner can see what was really run
    $result = try { $output | Where-Object { "$_" -match '"type"\s*:\s*"result"' } | Select-Object -Last 1 | ConvertFrom-Json } catch { $null }   # key order varies
    if (-not $result) { $result = @{ subtype = 'no result'; total_cost_usd = 0 } }
    @{ text = $(if ($result.result) { $result.result } else { "No $name`: the run ended with $($result.subtype)." }); spent = '{0:0.00}' -f [decimal]$result.total_cost_usd }
}

$prompt = @"
$Task

You work unattended on branch $branch, so nobody can answer a question or approve a step. Follow the project's instructions. Gated steps (sign-in, migrations, packages) are approved for you and listed for the owner; a refused step stays refused, so name it in your report instead of working around it. Check your work with ``dotnet test``, then ``powershell -NoProfile -ExecutionPolicy Bypass -File test-before.ps1``. Do not commit: agent.ps1 commits, pushes the branch and opens the pull request. End with a short report: what changed, the evidence, and anything left for the owner.
"@
"Running $branch (at most `$$Budget)..."
$author = Agent $prompt $settings 'acceptEdits' 'Bash,Read,Edit,Write,Glob,Grep,Skill,TaskOutput,TaskStop' $Budget 'report'
$report = $author.text; $spent = $author.spent

Run { git -C $work add -A } | Out-Null
$changed = @(Run { git -C $work diff --cached --name-only })
if (-not $changed) {
    Run { git -C $root worktree remove --force $work } | Out-Null; Run { git -C $root branch -D $branch } | Out-Null
    "No change to push (`$$spent). The agent's report:`n$report"; exit 1
}
$title = ($Task -split "`n")[0].Trim(); if ($title.Length -gt 72) { $title = $title.Substring(0, 69) + '...' }
Run { git -C $work commit -q -m $title -m "Unattended run by agent.ps1; the owner's merge approves it." } | Out-Null

$globs = (Get-Content -Raw (Join-Path $root '.claude\settings.json') | ConvertFrom-Json).permissions.ask | ForEach-Object { if ($_ -match '^Edit\(/(.+)\)$') { $Matches[1] } }
$patterns = $globs | ForEach-Object { '^' + ([regex]::Escape($_) -replace '\\\*\\\*/', '(.*/)?' -replace '\\\*\\\*', '.*' -replace '\\\*', '[^/]*') + '$' }
$gated = @($changed | Where-Object { $file = $_; $patterns | Where-Object { $file -match $_ } })
$approved = @(if (Test-Path -LiteralPath (Join-Path $runs 'approved.txt')) { Get-Content -LiteralPath (Join-Path $runs 'approved.txt') })
$list = { param($items) if ($items) { ($items | ForEach-Object { "- ``$_``" }) -join "`n" } else { 'None.' } }
$body = Join-Path $runs 'pull-request.md'
[IO.File]::WriteAllText($body, @"
Unattended run by ``agent.ps1`` (at most `$$Budget, spent `$$spent). Nothing here is merged until the owner merges it, and merging approves the gated changes below.

## Task

$Task

## Gated files changed

$(& $list $gated)

## Gated steps the run approved

$(& $list $approved)

## The agent's report

$report
"@)

# The review: dontAsk refuses whatever the allow list does not name, and the project's ask rules still apply.
$checks = "powershell -NoProfile -ExecutionPolicy Bypass -File test-before.ps1 -Base $base"
$reviewSettings = Join-Path $runs 'review-settings.json'
[IO.File]::WriteAllText($reviewSettings, (@{ permissions = @{ allow = $allow + "Bash($checks*)"; deny = $deny } } | ConvertTo-Json -Depth 4))
$reviewPrompt = @"
Review the change on branch $branch, everything since $base (``git diff $base...HEAD``), before the owner merges it. Another agent wrote it; its pull request description follows, and none of its claims is verified. Follow the project's instructions for a review. Rerun the checks yourself, ``dotnet test`` and then ``$checks``, and mark each claim in the description PASS, FAIL or NOT RUN by what you ran. You cannot change code, and nobody can answer a question. End with your findings, most serious first, each with its place, what triggers it and what it breaks; then what you checked; then one last line, ``Verdict: merge`` or ``Verdict: changes needed``.

$([IO.File]::ReadAllText($body))
"@
"Reviewing $branch (at most `$$ReviewBudget)..."
$review = Agent $reviewPrompt $reviewSettings 'dontAsk' 'Bash,Read,Glob,Grep,Skill,TaskOutput,TaskStop' $ReviewBudget 'review'
[IO.File]::AppendAllText($body, @"


## Second-agent review

A separate agent, which cannot change code, reviewed the commit (at most `$$ReviewBudget, spent `$$($review.spent)). The owner's merge still decides.

$($review.text)
"@)
$verdict = [regex]::Match($review.text, 'Verdict: (merge|changes needed)').Value

Run { git -C $work push -q -u origin $branch } | Out-Null
Push-Location $root
try { $url = Run { gh pr create --base $base --head $branch --title $title --body-file $body } | Select-Object -Last 1 } finally { Pop-Location }
Run { git -C $root worktree remove --force $work } | Out-Null
"Pull request: $url ($($gated.Count) gated files, `$$spent; review `$$($review.spent), $(if ($verdict) { $verdict } else { 'no verdict' })). Records: $runs"
