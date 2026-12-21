[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$installer = Join-Path $PSScriptRoot 'Install-Klynt.ps1'
$root = Join-Path ([IO.Path]::GetTempPath()) ('klynt-project-skill-' + [Guid]::NewGuid().ToString('N'))
$p = Join-Path $root 'selected'
$other = Join-Path $root 'unselected'
$c = Join-Path $p '.claude\skills\klynt'
$a = Join-Path $p '.agents\skills\klynt'
$cw = Join-Path $p '.claude\skills\engineering-judgment'
$aw = Join-Path $p '.agents\skills\engineering-judgment'
$passed = 0
function Check([string]$Name, [scriptblock]$Test) {
    & $Test
    $script:passed++
    Write-Output "PASS: $Name"
}
function Assert([bool]$Condition, [string]$Message) {
    if (-not $Condition) { throw $Message }
}
function Expect-Failure([scriptblock]$Action) {
    $failed = $false
    try { & $Action | Out-Null } catch { $failed = $true }
    Assert $failed 'Expected a refusal.'
}
try {
    New-Item -ItemType Directory -Path $p,$other -Force | Out-Null
    $existing = Join-Path $p 'AGENTS.md'
    [IO.File]::WriteAllText($existing,'Existing project instructions.')
    Check 'Status is read-only and absent' {
        $status = & $installer -Project $p -Action Status
        Assert (@($status -match 'ABSENT').Count -eq 2) 'Unexpected initial status.'
        Assert (-not (Test-Path (Join-Path $p '.claude'))) 'Status created files.'
    }
    Check 'Claude-only manual installation' {
        & $installer -Project $p -Agent Claude | Out-Null
        Assert (([IO.File]::ReadAllText((Join-Path $c 'SKILL.md'))) -match '(?m)^disable-model-invocation: true\r?$') 'Claude manual flag missing.'
        Assert (-not (Test-Path $a)) 'Unselected agent modified.'
        Assert ([IO.File]::ReadAllText($existing) -ceq 'Existing project instructions.') 'Project instructions changed.'
    }
    Check 'Codex-only manual installation' {
        & $installer -Project $p -Agent Codex | Out-Null
        Assert (([IO.File]::ReadAllText((Join-Path $a 'agents\openai.yaml'))) -match 'allow_implicit_invocation: false') 'Codex manual flag missing.'
        Assert (([IO.File]::ReadAllText((Join-Path $a 'SKILL.md'))) -notmatch 'disable-model-invocation') 'Claude metadata leaked.'
    }
    Check 'Both agents report managed manual mode' {
        $status = & $installer -Project $p -Action Status
        Assert (@($status -match 'MANAGED Manual').Count -eq 2) 'Wrong managed state.'
    }
    Check 'Explicit switch to automatic mode' {
        & $installer -Project $p -Agent Both -Activation Automatic | Out-Null
        Assert (([IO.File]::ReadAllText((Join-Path $c 'SKILL.md'))) -match 'disable-model-invocation: true') 'Claude entry point must remain manual.'
        Assert (([IO.File]::ReadAllText((Join-Path $cw 'SKILL.md'))) -notmatch 'disable-model-invocation') 'Claude workflow automatic flag wrong.'
        Assert (([IO.File]::ReadAllText((Join-Path $a 'agents\openai.yaml'))) -match 'allow_implicit_invocation: false') 'Codex entry point must remain manual.'
        Assert (([IO.File]::ReadAllText((Join-Path $aw 'agents\openai.yaml'))) -match 'allow_implicit_invocation: true') 'Codex workflow automatic flag wrong.'
    }
    Check 'Installed rules name this Klynt folder' {
        $klyntRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
        Assert ([IO.File]::ReadAllText((Join-Path $cw 'SKILL.md')).Contains('(default ' + [char]96 + $klyntRoot + [char]96 + ')')) 'Installed rules point at another folder.'
    }
    Check 'Manual activation hides both entry point and workflow' {
        & $installer -Project $p -Action SetActivation -Activation Manual | Out-Null
        Assert (([IO.File]::ReadAllText((Join-Path $cw 'SKILL.md'))) -match 'disable-model-invocation: true') 'Claude workflow remains automatic.'
        Assert (([IO.File]::ReadAllText((Join-Path $aw 'agents\openai.yaml'))) -match 'allow_implicit_invocation: false') 'Codex workflow remains automatic.'
        & $installer -Project $p -Action SetActivation -Activation Automatic | Out-Null
    }
    Check 'Repeat install preserves skill hashes' {
        $before = (Get-FileHash -LiteralPath (Join-Path $c 'SKILL.md')).Hash
        & $installer -Project $p -Activation Automatic | Out-Null
        Assert ((Get-FileHash -LiteralPath (Join-Path $c 'SKILL.md')).Hash -ceq $before) 'Repeat changed content.'
        Assert (-not (Test-Path (Join-Path $other '.claude'))) 'Other project changed.'
    }
    Check 'One-agent removal leaves the other installed' {
        & $installer -Project $p -Agent Claude -Action Remove | Out-Null
        Assert (-not (Test-Path $c)) 'Claude skill remains.'
        Assert (-not (Test-Path $cw)) 'Claude workflow remains.'
        Assert (Test-Path $a) 'Codex skill removed unexpectedly.'
    }
    Check 'Unmanaged conflict refuses before modifying either agent' {
        New-Item -ItemType Directory -Path $c -Force | Out-Null
        [IO.File]::WriteAllText((Join-Path $c 'SKILL.md'),'Unmanaged skill.')
        $before = (Get-FileHash -LiteralPath (Join-Path $a 'SKILL.md')).Hash
        Expect-Failure { & $installer -Project $p -Agent Both -Activation Manual }
        Assert ((Get-FileHash -LiteralPath (Join-Path $a 'SKILL.md')).Hash -ceq $before) 'Other agent changed.'
        Assert ([IO.File]::ReadAllText((Join-Path $c 'SKILL.md')) -ceq 'Unmanaged skill.') 'Unmanaged file overwritten.'
        Remove-Item -LiteralPath (Join-Path $c 'SKILL.md'); Remove-Item -LiteralPath $c
    }
    Check 'Unmanaged workflow collision is refused' {
        New-Item -ItemType Directory -Path $cw -Force | Out-Null
        [IO.File]::WriteAllText((Join-Path $cw 'SKILL.md'),'Unmanaged workflow.')
        Expect-Failure { & $installer -Project $p -Agent Both }
        Assert (-not (Test-Path $c)) 'Alias unexpectedly installed.'
        Assert ([IO.File]::ReadAllText((Join-Path $cw 'SKILL.md')) -ceq 'Unmanaged workflow.') 'Unmanaged workflow changed.'
        Remove-Item -LiteralPath (Join-Path $cw 'SKILL.md'); Remove-Item -LiteralPath $cw
    }
    Check 'Edited managed skill is not overwritten or removed' {
        $file = Join-Path $a 'SKILL.md'
        $original = [IO.File]::ReadAllText($file)
        [IO.File]::WriteAllText($file,$original+'Changed')
        Expect-Failure { & $installer -Project $p -Agent Codex }
        Expect-Failure { & $installer -Project $p -Agent Codex -Action Remove }
        Assert (([IO.File]::ReadAllText($file)).EndsWith('Changed')) 'Edited file changed.'
        [IO.File]::WriteAllText($file,$original,(New-Object System.Text.UTF8Encoding($false)))
    }
    Check 'CRLF checkout of a committed skill is not an edit' {
        $file = Join-Path $a 'SKILL.md'
        $original = [IO.File]::ReadAllText($file)
        [IO.File]::WriteAllText($file,$original.Replace("`n","`r`n"))
        $status = & $installer -Project $p -Agent Codex -Action Status
        Assert (@($status -match 'MANAGED').Count -eq 1) 'CRLF checkout reported as a conflict.'
        [IO.File]::WriteAllText($file,$original)
    }
    Check 'A copy an older Klynt installed is OUTDATED for both agents, and install refreshes it' {
        & $installer -Project $p -Agent Claude | Out-Null
        foreach ($folder in $cw,$aw) {   # unedited since install, so its manifest hash matches, but Klynt's skill has changed since
            $older = [IO.File]::ReadAllText((Join-Path $folder 'SKILL.md')) + "A rule Klynt has since dropped.`n"
            [IO.File]::WriteAllText((Join-Path $folder 'SKILL.md'),$older)
            $meta = [IO.File]::ReadAllText((Join-Path $folder '.klynt-install.json')) | ConvertFrom-Json
            ($meta.files | Where-Object { $_.path -eq 'SKILL.md' }).sha256 = [BitConverter]::ToString([Security.Cryptography.SHA256]::Create().ComputeHash((New-Object System.Text.UTF8Encoding($false)).GetBytes($older))).Replace('-','')
            [IO.File]::WriteAllText((Join-Path $folder '.klynt-install.json'),($meta | ConvertTo-Json -Depth 5))
        }
        $status = & $installer -Project $p -Action Status
        Assert (@($status -match '^(Claude|Codex): OUTDATED ').Count -eq 2) "A stale copy reported as: $status"
        & $installer -Project $p -Agent Both -Activation Automatic | Out-Null
        $status = & $installer -Project $p -Action Status
        Assert (@($status -match '^(Claude|Codex): MANAGED Automatic').Count -eq 2) "After install: $status"
    }
    Check 'Extra user file prevents removal' {
        $extra = Join-Path $a 'keep.md'
        [IO.File]::WriteAllText($extra,'Keep me.')
        Expect-Failure { & $installer -Project $p -Agent Codex -Action Remove }
        Assert (Test-Path $extra) 'Extra file removed.'
        Remove-Item -LiteralPath $extra
    }
    Check 'Home and invalid project are rejected' {
        Expect-Failure { & $installer -Project $env:USERPROFILE -Action Status }
        Expect-Failure { & $installer -Project (Join-Path $root 'missing') }
    }
    Check 'Final removal preserves existing project instructions' {
        & $installer -Project $p -Agent Both -Action Remove | Out-Null
        Assert (-not (Test-Path $a)) 'Codex skill remains.'
        Assert (-not (Test-Path $aw)) 'Codex workflow remains.'
        Assert ([IO.File]::ReadAllText($existing) -ceq 'Existing project instructions.') 'Project instructions changed.'
    }
    Write-Output "SUMMARY: $passed passed; 0 failed."
} finally {
    if (Test-Path -LiteralPath $root) { Remove-Item -LiteralPath $root -Recurse -Force }
}