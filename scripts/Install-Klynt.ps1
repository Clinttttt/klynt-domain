[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Project,
    [ValidateSet('Claude','Codex','Both')][string]$Agent = 'Both',
    [ValidateSet('Manual','Automatic')][string]$Activation = 'Manual',
    [ValidateSet('Install','Status','Remove','SetActivation')][string]$Action = 'Install'
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$utf8 = New-Object System.Text.UTF8Encoding($false)
$manifestName = '.klynt-install.json'
$templatePath = Join-Path $PSScriptRoot '..\skill\klynt\SKILL.md'
$template = [IO.File]::ReadAllText($templatePath).TrimEnd() + "`n"
# The installed rules name the folder Klynt was installed from, so they resolve on any machine.
$klyntRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$workflowTemplate = [IO.File]::ReadAllText((Join-Path $PSScriptRoot '..\skill\engineering-judgment\SKILL.md')).Replace('C:\Klynt Domain', $klyntRoot).TrimEnd() + "`n"

function Get-SafeDirectory([string]$Path) {
    $item = Get-Item -LiteralPath $Path -Force
    if (-not $item.PSIsContainer -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw "Expected a real directory (not a junction or link): $Path"
    }
    return $item.FullName
}
$root = Get-SafeDirectory $Project
if ($root.TrimEnd('\') -ieq $env:USERPROFILE.TrimEnd('\') -or
    $root.TrimEnd('\') -ieq ([IO.Path]::GetPathRoot($root)).TrimEnd('\')) {
    throw 'Choose a specific project, not the user home or drive root.'
}
function Test-SafeChild([string]$Path, [bool]$Directory) {
    if (Test-Path -LiteralPath $Path) {
        $item = Get-Item -LiteralPath $Path -Force
        if (($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -or $item.PSIsContainer -ne $Directory) {
            throw "Refusing unexpected file type or link: $Path"
        }
    }
}
function Get-ExpectedFiles([string]$TargetAgent, [string]$Policy, [string]$Skill = 'klynt') {
    $text = if ($Skill -eq 'klynt') { $template } else { $workflowTemplate }
    if ($TargetAgent -eq 'Claude' -and $Policy -eq 'Manual') {
        $text = [regex]::Replace($text, '(?m)^---\r?$', '---', 1)
        $closing = $text.IndexOf("`n---", 3)
        if ($closing -lt 0) { throw 'Invalid skill frontmatter.' }
        $text = $text.Insert($closing, "`ndisable-model-invocation: true")
    }
    $files = [ordered]@{'SKILL.md' = $text}
    if ($TargetAgent -eq 'Codex') {
        $implicit = if ($Policy -eq 'Manual') {'false'} else {'true'}
        $label = if ($Skill -eq 'klynt') { 'Klynt' } else { 'Engineering Judgment' }
        $files['agents/openai.yaml'] = "interface:`n  display_name: $label`n  short_description: Context-aware engineering judgment and verification`npolicy:`n  allow_implicit_invocation: $implicit`n"
    }
    return $files
}
# Line endings are ignored: Git may check a committed skill out as CRLF on another machine, which is not an edit.
function Get-Hash([string]$Path) {
    $bytes = $utf8.GetBytes([IO.File]::ReadAllText($Path).Replace("`r`n", "`n"))
    return [BitConverter]::ToString([Security.Cryptography.SHA256]::Create().ComputeHash($bytes)).Replace('-', '')
}
function Get-State([string]$Path, [string]$TargetAgent, [string]$Skill) {
    if (-not (Test-Path -LiteralPath $Path)) { return [pscustomobject]@{State='ABSENT';Policy=$null} }
    Test-SafeChild $Path $true
    $manifest = Join-Path $Path $manifestName
    if (-not (Test-Path -LiteralPath $manifest -PathType Leaf)) { return [pscustomobject]@{State='UNMANAGED';Policy=$null} }
    try {
        Test-SafeChild $manifest $false
        $meta = [IO.File]::ReadAllText($manifest) | ConvertFrom-Json
        if ($meta.schemaVersion -ne 1 -or $meta.owner -cne 'Klynt' -or $meta.agent -cne $TargetAgent -or
            $meta.activation -notin @('Manual','Automatic')) { throw 'Invalid ownership metadata.' }
        $expected = Get-ExpectedFiles $TargetAgent $meta.activation $Skill
        $allowed = @('SKILL.md',$manifestName)
        if ($TargetAgent -eq 'Codex') { $allowed += 'agents' }
        $actual = @(Get-ChildItem -LiteralPath $Path -Force)
        if ($actual.Count -ne $allowed.Count -or @($actual | Where-Object {$_.Name -cnotin $allowed}).Count -ne 0) { throw 'Unexpected content.' }
        if ($TargetAgent -eq 'Codex') {
            $dir = Join-Path $Path 'agents'
            Test-SafeChild $dir $true
            $children = @(Get-ChildItem -LiteralPath $dir -Force)
            if ($children.Count -ne 1 -or $children[0].Name -cne 'openai.yaml') { throw 'Unexpected agent metadata.' }
        }
        if (@($meta.files).Count -ne $expected.Count) { throw 'Unexpected file manifest.' }
        foreach ($name in $expected.Keys) {
            $file = Join-Path $Path $name
            Test-SafeChild $file $false
            $entry = @($meta.files | Where-Object {$_.path -ceq $name})
            if ($entry.Count -ne 1 -or $entry[0].sha256 -cne (Get-Hash $file)) { throw 'Managed file changed.' }
        }
        # Unedited since install. OUTDATED when Klynt's skill changed after it: the copy differs from what an install writes now.
        $stale = @($expected.Keys | Where-Object { [IO.File]::ReadAllText((Join-Path $Path $_)).Replace("`r`n", "`n") -cne $expected[$_].Replace("`r`n", "`n") })
        return [pscustomobject]@{State=$(if ($stale.Count) { 'OUTDATED' } else { 'MANAGED' });Policy=$meta.activation}
    } catch {
        return [pscustomobject]@{State='CONFLICT';Policy=$null}
    }
}

$chosen = if ($Agent -eq 'Both') { @('Claude','Codex') } else { @($Agent) }
$plans = @()
foreach ($target in $chosen) {
    $parent = $root
    $parts = if ($target -eq 'Claude') { @('.claude','skills') } else { @('.agents','skills') }
    foreach ($part in $parts) {
        $parent = Join-Path $parent $part
        Test-SafeChild $parent $true
    }
    $aliasPath = Join-Path $parent 'klynt'
    $workflowPath = Join-Path $parent 'engineering-judgment'
    $alias = Get-State $aliasPath $target 'klynt'
    $workflow = Get-State $workflowPath $target 'engineering-judgment'
    $managed = @('MANAGED','OUTDATED')   # an outdated copy is still Klynt's own: install refreshes it, remove deletes it
    $legacy = $alias.State -in $managed -and $workflow.State -eq 'ABSENT'
    $state = if ($alias.State -in @('CONFLICT','UNMANAGED')) { $alias.State }
        elseif ($workflow.State -in @('CONFLICT','UNMANAGED')) { $workflow.State }
        elseif ($alias.State -eq 'ABSENT' -and $workflow.State -eq 'ABSENT') { 'ABSENT' }
        elseif ($legacy) { 'OUTDATED' }   # a klynt alias without engineering-judgment is the old layout
        elseif ($alias.State -in $managed -and $alias.Policy -eq 'Manual' -and $workflow.State -in $managed) { if ('OUTDATED' -in $alias.State, $workflow.State) { 'OUTDATED' } else { 'MANAGED' } }
        else { 'CONFLICT' }
    if ($Action -ne 'Status' -and $state -in @('UNMANAGED','CONFLICT')) {
        throw "Refusing to change $parent ($state). Inspect both Klynt skill folders first."
    }
    $policy = if ($state -in $managed) { if ($legacy) { $alias.Policy } else { $workflow.Policy } } else { $null }
    $plans += [pscustomobject]@{Agent=$target;Path=$aliasPath;WorkflowPath=$workflowPath;Alias=$alias;Workflow=$workflow;State=$state;Policy=$policy;Legacy=$legacy}
}
# Preflight every selected target before writing either skill.
if ($Action -eq 'SetActivation' -and @($plans | Where-Object {$_.State -in 'MANAGED','OUTDATED'}).Count -eq 0) {
    throw 'No managed Klynt installation for the selected agent(s). Run klynt install first.'
}
function Remove-ManagedSkill([string]$Path, [string]$TargetAgent, [string]$Policy) {
    $files = Get-ExpectedFiles $TargetAgent $Policy
    foreach ($name in $files.Keys) { Remove-Item -LiteralPath (Join-Path $Path $name) -Force }
    if ($TargetAgent -eq 'Codex') { Remove-Item -LiteralPath (Join-Path $Path 'agents') }
    Remove-Item -LiteralPath (Join-Path $Path $manifestName) -Force
    Remove-Item -LiteralPath $Path
}
function Write-ManagedSkill([string]$Path, [string]$TargetAgent, [string]$Policy, [string]$Skill) {
    $files = Get-ExpectedFiles $TargetAgent $Policy $Skill
    $entries = @()
    foreach ($name in $files.Keys) {
        $file = Join-Path $Path $name
        $dir = Split-Path -Parent $file
        if (-not (Test-Path -LiteralPath $dir)) { New-Item -ItemType Directory -Path $dir -Force | Out-Null }
        [IO.File]::WriteAllText($file, $files[$name], $utf8)
        $entries += [pscustomobject]@{path=$name;sha256=(Get-Hash $file)}
    }
    $metadata = [pscustomobject]@{schemaVersion=1;owner='Klynt';agent=$TargetAgent;activation=$Policy;files=$entries}
    [IO.File]::WriteAllText((Join-Path $Path $manifestName), ($metadata | ConvertTo-Json -Depth 5)+"`n",$utf8)
}
foreach ($plan in $plans) {
    if ($Action -eq 'SetActivation') {
        if ($plan.State -eq 'ABSENT') { Write-Output "$($plan.Agent): ABSENT"; continue }
        if ($plan.Policy -eq $Activation -and -not $plan.Legacy) {
            Write-Output "$($plan.Agent): UNCHANGED $Activation $($plan.Path)"
            continue
        }
    }
    if ($Action -eq 'Status') {
        Write-Output "$($plan.Agent): $($plan.State) $($plan.Policy) $($plan.Path)"
        continue
    }
    if ($Action -eq 'Remove') {
        if ($plan.State -eq 'ABSENT') { Write-Output "$($plan.Agent): ABSENT"; continue }
        if ($plan.Workflow.State -in 'MANAGED','OUTDATED') { Remove-ManagedSkill $plan.WorkflowPath $plan.Agent $plan.Workflow.Policy }
        Remove-ManagedSkill $plan.Path $plan.Agent $plan.Alias.Policy
        Write-Output "$($plan.Agent): REMOVED $($plan.Path)"
        continue
    }
    Write-ManagedSkill $plan.WorkflowPath $plan.Agent $Activation 'engineering-judgment'
    Write-ManagedSkill $plan.Path $plan.Agent 'Manual' 'klynt'
    $result = if ($Action -eq 'SetActivation') { 'UPDATED' } else { 'INSTALLED' }
    Write-Output "$($plan.Agent): $result $Activation $($plan.Path)"
}
