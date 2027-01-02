# Runs one task with nobody watching: a Claude Code agent works on its own branch, a second agent reviews the commit, and the owner's
# merge of the pull request approves the result.
# Needs Claude Code, Git and the GitHub CLI signed in. From Git Bash: powershell -NoProfile -ExecutionPolicy Bypass -File agent.ps1 "<task>"
#   .\agent.ps1 "Add an optional SKU to products"          branch agent/<name> from the last commit; a pull request at the end
#   .\agent.ps1 "<task>" -Name product-sku -Budget 5        the branch name, and the most the run may spend in US dollars
#   .\agent.ps1 "<task>" -ReviewBudget 2                    the most the review may spend
# It starts only on a branch with no uncommitted or unpushed work, so nothing but the agent's change reaches its pull request.
# Gated work (the ask rules in .claude/settings.json) is approved by this script, as the run's PermissionRequest hook, and listed in the
# pull request. Always refused: the gate's own files, the project's checks (test-before.ps1, BannedSymbols.txt, CodeMetricsConfig.txt, Directory.Build.props,
# .editorconfig, .github/, the architecture tests), the module list the owner approved (.klynt/modules.md), database commands,
# `migrations remove`, packages from another feed, paths outside the run's folder, pushing and merging. A commit that changes the gate or a check anyway is not pushed.
# Both agents run signed out of GitHub (no git credential helper, an empty gh configuration); this script pushes after them. That
# stops accidents and prompt injection, not deliberately hostile code: Windows Credential Manager stays readable to the owner's processes.
# Before the push, a fresh agent with no edit tools and no approval hook reviews the commit, reruns the checks and marks each claim in
# the report. Its review ends the pull request, which opens as a draft unless the review's last line is "Verdict: merge".
# Only the project's settings and skills load. Records stay in .agent-runs/<name>, also when a run fails.
param([Parameter(Position = 0)][string]$Task, [string]$Name, [decimal]$Budget = 5, [decimal]$ReviewBudget = 2, [string]$Approve)   # -Approve <folder>: the hook
$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = $OutputEncoding = New-Object System.Text.UTF8Encoding($false)
$gate = '^(\.claude/.*|\.codex/.*|agent\.ps1)$'
$checkFiles = '^(test-before\.ps1|BannedSymbols\.txt|CodeMetricsConfig\.txt|\.klynt/modules\.md|Directory\.Build\.props|\.editorconfig|\.github/.*|tests/[^/]*ArchitectureTests/.*)$'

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
        if ($relative -match $gate) { Answer 'the owner gate''s own files change only with the owner' }
        if ($relative -match $checkFiles) { Answer 'the project''s checks change only with the owner' }
        Add-Content -LiteralPath $record -Value "edit $relative"; Answer ''
    }
    if ($request.tool_name -eq 'Bash') {
        $command = "$($input_.command)".Trim()
        if ($command -match '[;&|<>`$\r\n]') { Answer 'run gated commands one at a time, without pipes or redirects' }
        if ($command -match '\.\.|\s[\\/]') { Answer 'that path can be outside the run''s folder; give it relative to that folder' }
        if ($command -match '^dotnet (add( [\w./\\-]+)? package|package add) [\w.-]+( --version [\w.*+-]+| --project [\w./\\-]+)*$') { Add-Content -LiteralPath $record -Value "run $command"; Answer '' }   # nuget.org only: no --source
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
function Quiet { $ErrorActionPreference = 'Continue'; & git @args 2>&1 | Out-Null }   # cleanup must not hide the error that caused it
if (-not $Task) { throw 'Give the task: .\agent.ps1 "<task>"' }
$root = $PSScriptRoot
if (-not $Name) { $Name = ($Task.ToLowerInvariant() -replace '[^a-z0-9]+', '-').Trim('-'); $Name = $Name.Substring(0, [Math]::Min(40, $Name.Length)).Trim('-') }
if ($Name -cnotmatch '^[a-z0-9][a-z0-9-]{0,39}$') { throw "-Name takes lower-case letters, digits and hyphens, at most 40: '$Name'" }
$branch = "agent/$Name"
$runs = Join-Path $root ".agent-runs\$Name"; $work = Join-Path $runs 'work'
if (Test-Path -LiteralPath $runs) { throw "$runs exists: give another -Name" }

# Checked before anything is spent: the branch must match GitHub, so only the agent's work rides into its pull request.
$base = Run { git -C $root rev-parse --abbrev-ref HEAD }
if ($base -eq 'HEAD') { throw 'HEAD is detached: check out the branch the pull request should go into' }
if (Run { git -C $root status --porcelain }) { throw 'There are uncommitted changes: commit or stash them first' }
try { Run { git -C $root rev-parse --abbrev-ref '@{u}' } | Out-Null } catch { throw "$base has no upstream: push it first (git push -u origin $base)" }
if ([int](Run { git -C $root rev-list --count '@{u}..HEAD' } | Select-Object -Last 1)) { throw "$base has commits that are not pushed: push them first, or they ride into the agent's pull request" }
if ((Run { git -C $root ls-remote --heads origin $branch })) { throw "$branch already exists on GitHub: give another -Name" }
$start = Run { git -C $root rev-parse HEAD } | Select-Object -Last 1
Run { git -C $root worktree add -q -b $branch $work $start } | Out-Null
$pushed = $false
try {
    $slash = { param($path) $path.Replace('\', '/') }
    $absolute = { param($path) $path = & $slash $path; if ($path -match '^([A-Za-z]):(.*)$') { "/$($Matches[1].ToLowerInvariant())$($Matches[2])" } else { $path } }   # c:/x becomes /c/x
    if (-not $env:KLYNT_ROOT) { $env:KLYNT_ROOT = 'C:\Klynt Domain' }   # Klynt's default place; its docs are readable in the run
    $klynt = $env:KLYNT_ROOT
    $env:BASH_DEFAULT_TIMEOUT_MS = '900000'; $env:BASH_MAX_TIMEOUT_MS = '1200000'   # the database tests start containers
    $allow = @('Skill', 'Bash(dotnet *)', 'Bash(git status*)', 'Bash(git diff*)', 'Bash(git log*)', 'Bash(git show*)', 'Bash(ls*)', 'Bash(cat *)', 'Bash(head *)',
        'Bash(tail *)', 'Bash(grep *)', 'Bash(find *)', 'Bash(wc *)', 'Bash(pwd)', 'Bash(cd *)', 'Bash(sed -n *)', 'Bash(docker ps*)', 'Bash(docker info*)')
    if (Test-Path -LiteralPath $klynt) { $allow += "Read(/$(& $absolute $klynt)/**)" }
    $hook = "`"$(& $slash (Get-Process -Id $PID).Path)`" -NoProfile -ExecutionPolicy Bypass -File `"$(& $slash "$root\agent.ps1")`" -Approve `"$(& $slash $work)`""
    $deny = @('Bash(git push*)', 'Bash(git remote*)', 'Bash(gh *)', 'Bash(dotnet *..*)', 'Bash(dotnet *--migrate*)') + @('.claude/**', 'agent.ps1', 'test-before.ps1', 'BannedSymbols.txt', 'CodeMetricsConfig.txt', '.klynt/modules.md', 'Directory.Build.props',
        '.editorconfig', '.github/**', 'tests/*ArchitectureTests/**' | ForEach-Object { "Edit(/$(& $absolute $work)/$_)" })
    $settings = Join-Path $runs 'settings.json'
    [IO.File]::WriteAllText($settings, (@{
        permissions = @{ allow = $allow; deny = $deny }
        hooks = @{ PermissionRequest = @(@{ matcher = '*'; hooks = @(@{ type = 'command'; command = $hook }) }) }
    } | ConvertTo-Json -Depth 6))
    $signedOut = Join-Path $runs 'no-github-login'   # an empty gh configuration
    New-Item -ItemType Directory -Force -Path $signedOut | Out-Null
    $offline = [ordered]@{   # an empty credential.helper clears the helper list; Windows cannot hold an empty variable, so it goes in GIT_CONFIG_PARAMETERS
        GIT_CONFIG_PARAMETERS = "'credential.helper='"; GIT_TERMINAL_PROMPT = '0'; GCM_INTERACTIVE = 'Never'; GIT_ASKPASS = $null; SSH_ASKPASS = $null
        GIT_SSH_COMMAND = 'false'; GH_CONFIG_DIR = $signedOut; GH_TOKEN = $null; GITHUB_TOKEN = $null
    }
    function Agent([string]$prompt, [string]$settings, [string]$mode, [string]$tools, [decimal]$budget, [string]$name) {   # one headless run in the run's folder, signed out of GitHub
        $saved = @{}
        foreach ($key in $offline.Keys) { $saved[$key] = [Environment]::GetEnvironmentVariable($key); [Environment]::SetEnvironmentVariable($key, $offline[$key]) }
        Push-Location $work
        try {   # shortcut: no time limit, only the budget; add one if a run ever hangs
            $output = $prompt | & claude -p --model sonnet --setting-sources project --strict-mcp-config --permission-mode $mode --settings $settings `
                --tools $tools --output-format stream-json --verbose --no-session-persistence --max-budget-usd $budget
        } finally {
            Pop-Location
            foreach ($key in $saved.Keys) { [Environment]::SetEnvironmentVariable($key, $saved[$key]) }
        }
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

    $title = ($Task -split "`n")[0].Trim(); if ($title.Length -gt 72) { $title = $title.Substring(0, 69) + '...' }
    Run { git -C $work add -A } | Out-Null
    if (Run { git -C $work diff --cached --name-only }) { Run { git -C $work commit -q -m $title -m "Unattended run by agent.ps1; the owner's merge approves it." } | Out-Null }
    $changed = @(Run { git -C $work diff --name-only $start HEAD })
    if (-not $changed) { "No change to push (`$$spent). The agent's report:`n$report"; exit 1 }
    $owners = @($changed | Where-Object { $_ -match $gate -or $_ -match $checkFiles })   # whatever route the edit took
    if ($owners) {
        [IO.File]::WriteAllLines((Join-Path $runs 'changes.diff'), [string[]]@(Run { git -C $work diff $start HEAD }))
        throw "Not pushed: the run changed files only the owner changes ($($owners -join ', ')). The change is in $runs\changes.diff (`$$spent)."
    }
    $commit = Run { git -C $work rev-parse HEAD } | Select-Object -Last 1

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

    # The review: dontAsk refuses whatever the allow list does not name, and the project's ask rules still apply. Its test-before.ps1
    # is the base branch's copy, since a commit that changes a check is not pushed.
    $testBefore = "powershell -NoProfile -ExecutionPolicy Bypass -File test-before.ps1 -Base $base"
    $reviewSettings = Join-Path $runs 'review-settings.json'
    [IO.File]::WriteAllText($reviewSettings, (@{ permissions = @{ allow = $allow + "Bash($testBefore*)"; deny = $deny } } | ConvertTo-Json -Depth 4))
    $reviewPrompt = @"
Review the change on branch $branch, everything since $base (``git diff $base...HEAD``), before the owner merges it. Another agent wrote it; its pull request description follows, and none of its claims is verified. Follow the project's instructions for a review. Rerun the checks yourself, ``dotnet test`` and then ``$testBefore``, and mark each claim in the description PASS, FAIL or NOT RUN by what you ran. For each REMOVED TEST line, say whether the removal is justified. You cannot change code, and nobody can answer a question. End with your findings, most serious first, each with its place, what triggers it and what it breaks; then what you checked; then one last line, exactly ``Verdict: merge`` or ``Verdict: changes needed``.

$([IO.File]::ReadAllText($body))
"@
    "Reviewing $branch (at most `$$ReviewBudget)..."
    $review = Agent $reviewPrompt $reviewSettings 'dontAsk' 'Bash,Read,Glob,Grep,Skill,TaskOutput,TaskStop' $ReviewBudget 'review'
    [IO.File]::AppendAllText($body, @"


## Second-agent review

A separate agent, which cannot change code, reviewed the commit (at most `$$ReviewBudget, spent `$$($review.spent)). The owner's merge still decides.

$($review.text)
"@)
    $last = @($review.text -split "`r?`n" | ForEach-Object { $_.Trim() } | Where-Object { $_ }) | Select-Object -Last 1
    $verdict = if ($last -cmatch '^Verdict: (merge|changes needed)$') { $Matches[1] } else { 'none' }

    Run { git -C $work push -q origin "${commit}:refs/heads/$branch" } | Out-Null   # the commit that was checked and reviewed
    $pushed = $true
    $create = { param([string[]]$extra, [string]$heading) Run { gh pr create --base $base --head $branch --title $heading --body-file $body @extra } | Select-Object -Last 1 }
    Push-Location $root
    try {
        if ($verdict -eq 'merge') { $url = & $create @() $title; $state = 'ready' }
        else {
            try { $url = & $create @('--draft') $title; $state = 'draft' }
            catch { $url = & $create @() "[review: $verdict] $title"; $state = 'ready, marked in the title: this repository has no draft pull requests' }
        }
    } finally { Pop-Location }
    "Pull request, $state`: $url ($($gated.Count) gated files, `$$spent; review `$$($review.spent), verdict: $verdict). Records: $runs"
} finally {
    if (Test-Path -LiteralPath $work) { Quiet -C $root worktree remove --force $work }
    if (-not $pushed) { Quiet -C $root branch -D $branch }   # nothing reached GitHub; the records stay
}
