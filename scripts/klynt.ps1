[CmdletBinding(PositionalBinding=$false)]
param(
    [Parameter(Position=0)][ValidateSet('install','status','remove','help','auto','manual')][string]$Action = 'help',
    [Parameter(Position=1)][ValidateSet('both','claude','codex')][string]$Agent = 'both',
    [Parameter(Position=2)][ValidateSet('manual','auto','automatic')][string]$Activation = 'manual'
)
$ErrorActionPreference = 'Stop'
$rich = $false
try {
    $rich = -not [Console]::IsOutputRedirected -and -not (Test-Path Env:NO_COLOR) -and $env:TERM -ne 'dumb' -and $Host.UI.RawUI.WindowSize.Width -ge 58
} catch { }
function Write-Line([string]$Text = '', [ConsoleColor]$Color = [ConsoleColor]::Gray) {
    if ($rich) { Write-Host $Text -ForegroundColor $Color }
    else { Write-Output $Text }
}
function Write-Heading([string]$Subtitle) {
    Write-Line
    if ($rich -and $Action -eq 'install') {
        # Braille bitmap of the original Klynt monogram; ASCII source for Windows PowerShell.
        $bitmap = @(
    ,@(10240,10240,10240,10240,10432,10468,10294,10294,10468,10432,10240,10240,10240,10240)
    ,@(10240,10464,10294,10267,10477,10308,10240,10240,10464,10477,10267,10294,10436,10240)
    ,@(10240,10311,10240,10240,10495,10439,10464,10494,10303,10251,10240,10240,10424,10240)
    ,@(10240,10311,10240,10240,10495,10495,10463,10305,10240,10240,10240,10240,10424,10240)
    ,@(10240,10311,10240,10240,10495,10319,10267,10431,10486,10436,10304,10240,10424,10240)
    ,@(10240,10265,10294,10468,10459,10243,10240,10240,10248,10459,10471,10294,10251,10240)
    ,@(10240,10240,10240,10240,10249,10267,10294,10294,10267,10249,10240,10240,10240,10240)
        )
        $labels = @('', '', 'KLYNT  /  v0.10', 'Project skills', $Subtitle, '', '')
        for ($i = 0; $i -lt $bitmap.Count; $i++) {
            $mark = -join ($bitmap[$i] | ForEach-Object { [char]$_ })
            Write-Host ('  ' + $mark + '   ') -NoNewline -ForegroundColor Cyan
            if ($i -eq 2) { Write-Host $labels[$i] -ForegroundColor White }
            else { Write-Host $labels[$i] -ForegroundColor Gray }
        }
    } else {
        Write-Line "  KLYNT  /  v0.10" Cyan
        Write-Line "  $Subtitle" Gray
    }
    Write-Line
}
if ($Action -eq 'help') {
    Write-Heading 'Project skills'
    Write-Line '  klynt install [both|claude|codex] [manual|auto]' White
    Write-Line '  klynt auto    [both|claude|codex]'
    Write-Line '  klynt manual  [both|claude|codex]'
    Write-Line '  klynt status  [both|claude|codex]'
    Write-Line '  klynt remove  [both|claude|codex]'
    Write-Line '  klynt help'
    Write-Line
    Write-Line '  Run from the project root. Default: both agents, manual activation.'
    Write-Line '  Auto and manual switch managed installations only.'
    Write-Line
    exit 0
}
try {
    if ($Action -ne 'install' -and $PSBoundParameters.ContainsKey('Activation')) {
        throw 'Activation is only supported for install.'
    }
    $location = Get-Location
    if ($location.Provider.Name -ne 'FileSystem') { throw 'Run from a project directory.' }
    $policy = if ($Action -eq 'auto' -or ($Action -eq 'install' -and $Activation -in @('auto','automatic'))) { 'Automatic' } else { 'Manual' }
    $target = switch ($Agent) { 'claude' {'Claude'} 'codex' {'Codex'} 'both' {'Both'} }
    $operation = switch ($Action) { 'install' {'Install'} 'status' {'Status'} 'remove' {'Remove'} 'auto' {'SetActivation'} 'manual' {'SetActivation'} }
    $subtitle = if ($Action -eq 'install') { "Install / $policy" } elseif ($operation -eq 'SetActivation') { "Activation / $policy" } else { $operation }
    Write-Heading $subtitle
    Write-Line ('  Project   ' + $location.Path)
    Write-Line
    $results = New-Object 'System.Collections.Generic.List[string]'
    & (Join-Path $PSScriptRoot 'Install-Klynt.ps1') -Project $location.Path -Action $operation -Agent $target -Activation $policy | ForEach-Object {
        $line = [string]$_
        $results.Add($line)
        if ($line -match '^(Claude|Codex): (INSTALLED|MANAGED|OUTDATED|REMOVED|ABSENT|UNMANAGED|CONFLICT|UPDATED|UNCHANGED)(?: (Manual|Automatic))?(?: (.*))?$') {
            $name = if ($Matches[1] -eq 'Claude') { 'Claude Code' } else { 'Codex' }
            $state = $Matches[2]
            $mode = if ($Matches.ContainsKey(3)) { $Matches[3] } else { '' }
            $path = if ($Matches.ContainsKey(4)) { $Matches[4].Trim() } else { '' }
            $prefix = $location.Path.TrimEnd('\') + '\'
            if ($path.StartsWith($prefix, [System.StringComparison]::OrdinalIgnoreCase)) { $path = $path.Substring($prefix.Length) }
            $color = switch ($state) {
                { $_ -in @('INSTALLED','MANAGED','REMOVED','UPDATED','UNCHANGED') } { [ConsoleColor]::Green }
                { $_ -in @('CONFLICT','UNMANAGED','OUTDATED') } { [ConsoleColor]::Yellow }
                default { [ConsoleColor]::Gray }
            }
            $label = $state.Substring(0,1) + $state.Substring(1).ToLowerInvariant()
            $detail = if ($mode) { "$label  /  $mode" } else { $label }
            if ($rich) {
                Write-Host ('  {0,-13}' -f $name) -NoNewline -ForegroundColor White
                Write-Host $detail -ForegroundColor $color
            } else { Write-Line ('  {0,-13}{1}' -f $name,$detail) }
            if ($path) { Write-Line ('               ' + $path) DarkGray; if ($state -in @('INSTALLED','MANAGED','OUTDATED','UPDATED','UNCHANGED')) { $workflowPath = Join-Path (Split-Path -Parent $path) 'engineering-judgment'; if (Test-Path -LiteralPath $workflowPath -PathType Container) { Write-Line ('               ' + $workflowPath) DarkGray } } }
        } else { Write-Line $line }
    }
    Write-Line
    if ($Action -eq 'install' -or $operation -eq 'SetActivation') {
        if ($operation -eq 'SetActivation') { Write-Line "  Activation set to $policy." Green }
        else { Write-Line '  Installation complete.' Green }
        Write-Line '  Start a new agent session.' Gray
        if ($policy -eq 'Manual') {
            if ($results -match '^Claude: (INSTALLED|UPDATED|UNCHANGED) ') { Write-Line '  Claude Code   /klynt' Cyan }
            if ($results -match '^Codex: (INSTALLED|UPDATED|UNCHANGED) ') { Write-Line '  Codex         $klynt' Cyan }
        } else { Write-Line '  Klynt is eligible for task-based activation.' Gray }
    } elseif ($Action -eq 'remove') {
        Write-Line '  Removal complete. Restart the agent session.' Green
    } else {
        Write-Line '  Project skill status. Global instructions are independent.' Gray
        if ($results -match ': OUTDATED ') { Write-Line '  Outdated: Klynt changed since this install. klynt install refreshes it.' Yellow }
    }
    Write-Line
    exit 0
} catch {
    Write-Line
    Write-Line '  Operation failed.' Red
    [Console]::Error.WriteLine('  ' + $_.Exception.Message)
    exit 1
}
