# Proves that the starter's build checks work: a new project builds clean, and the build refuses every mistake planted below.
# Needs the .NET 10 SDK, not Docker. Exit code 0 means every check passed.
$ErrorActionPreference = 'Stop'
$root = Join-Path ([IO.Path]::GetTempPath()) ('klynt-starter-' + [guid]::NewGuid().ToString('N'))

# Each comment names the error the build must report on that line. To add a mistake, add a line.
$mistakes = @'
namespace Todo.Api   // IDE0161 old namespace style
{
    using System.Text;   // IDE0065 using inside a namespace

    public class Mistakes
    {
        public async Task NotAwaited() { Task.Run(() => 1); await Task.Yield(); }   // CS4014 call not awaited
        public async void Fire() => await Task.Yield();   // VSTHRD100 async void
        public void Block() => Task.Delay(1).Wait();   // VSTHRD002 .Wait() blocks the thread
        public int Read() => Task.FromResult(1).Result;   // VSTHRD002 .Result blocks the thread
        public Task Ignore(CancellationToken ct) => Task.Delay(1);   // CA2016 CancellationToken not passed on
        public DateTime Today() => DateTime.Now;   // RS0030 local time
    }
}
'@ -replace "`r", ''

function Build { $ErrorActionPreference = 'Continue'; & dotnet build (Join-Path $root 'Todo.Api.slnx') --nologo }
$failed = 0
function Check([string]$name, [bool]$ok, $output) {
    if ($ok) { Write-Output "PASS: $name" } else { Write-Output "FAIL: $name"; $output | Write-Output; $script:failed++ }
}
try {
    & (Join-Path $PSScriptRoot '..\..\starter\New-KlyntApi.ps1') -Name Todo.Api -Path $root | Out-Null
    $output = Build
    Check 'a new project builds clean' ($LASTEXITCODE -eq 0) ($output | Select-String ': error ')

    [IO.File]::WriteAllText((Join-Path $root 'src\Todo.Api\Mistakes.cs'), $mistakes)
    $errors = Build | Select-String 'Mistakes\.cs\((\d+),\d+\): error (\w+)' | ForEach-Object { $_.Matches[0].Groups[1].Value + ' ' + $_.Matches[0].Groups[2].Value }
    $number = 0
    foreach ($line in $mistakes -split "`n") {
        $number++
        if ($line -match '// (\w+\d+) (.+)$') { Check "refused: $($Matches[2])" ($errors -contains "$number $($Matches[1])") }
    }
} finally {
    if (Test-Path -LiteralPath $root) { Remove-Item -LiteralPath $root -Recurse -Force }
}
Write-Output $(if ($failed) { "SUMMARY: $failed failed" } else { 'SUMMARY: all passed' })
exit [int]($failed -gt 0)
