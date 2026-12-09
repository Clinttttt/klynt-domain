# Connects this Klynt folder to your Windows account: adds the `klynt` command and sets KLYNT_ROOT.
# Safe to re-run. Run it again after moving the folder.
$ErrorActionPreference = 'Stop'
$bin = Join-Path $env:USERPROFILE '.local\bin'
$cli = Join-Path $PSScriptRoot 'klynt Agent\integration\scripts\klynt.ps1'

New-Item -ItemType Directory -Force -Path $bin | Out-Null
Set-Content -LiteralPath (Join-Path $bin 'klynt.cmd') -Encoding Oem -Value @(
    '@echo off'
    '"%SystemRoot%\System32\WindowsPowerShell\v1.0\powershell.exe" -NoLogo -NoProfile -File "' + $cli + '" %*'
    'exit /b %errorlevel%'
)

# Read and write PATH unexpanded, so entries such as %USERPROFILE%\... stay as they are.
$userPath = (Get-Item 'HKCU:\Environment').GetValue('Path', '', 'DoNotExpandEnvironmentNames')
if ("$env:Path;$userPath" -split ';' -notcontains $bin) {
    Set-ItemProperty 'HKCU:\Environment' Path "$userPath;$bin".TrimStart(';') -Type ExpandString
}
# Last, because this call also tells Windows that the environment changed.
[Environment]::SetEnvironmentVariable('KLYNT_ROOT', $PSScriptRoot, 'User')

Write-Output "Klynt is ready ($PSScriptRoot)."
Write-Output 'Open a new terminal in a project and run: klynt install both auto'
