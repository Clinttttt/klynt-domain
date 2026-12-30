# The real-host rehearsal: deploy.ps1 on a Linux server, reached from the internet over HTTPS through a
# Cloudflare quick tunnel, which needs no account. .github/workflows/real-host.yml runs it on a GitHub-hosted Ubuntu runner.
# Needs pwsh, Docker, the .NET 11 SDK, dotnet-ef, curl and cloudflared; -Project is a project from starter/New-KlyntApi.ps1 -Delivery.
# Exit code 0 means every check passed.
param([Parameter(Mandatory)][string]$Project, [int]$Rate = 50)
$ErrorActionPreference = 'Stop'
$deploy = Join-Path $Project 'deploy.ps1'
$state = Join-Path $Project '.deploy'
$cookies = Join-Path $state 'rehearsal.cookies'
$body = Join-Path $state 'rehearsal.body'
$report = New-Object 'System.Collections.Generic.List[string]'
$failed = 0
$tunnel = $null

function Check([string]$name, [bool]$ok, $output) {
    $line = "$(if ($ok) { 'PASS' } else { 'FAIL' }): $name"; $report.Add($line); Write-Output $line
    if (-not $ok) { $output | Write-Output; $script:failed++ }
}
function Request([string]$base, [string]$method, [string]$path, [string]$json, [string[]]$headers = @()) {   # the HTTP status; curl keeps the cookies
    $ErrorActionPreference = 'Continue'
    $options = @('-s', '-o', $body, '-w', '%{http_code}', '-X', $method, '-b', $cookies, '-c', $cookies) + @($headers | ForEach-Object { '-H', $_ }) + "$base/$path"
    if ($json) { $json | & curl @options -H 'Content-Type: application/json' --data-binary '@-' } else { & curl @options }
}
function Login([string]$base, [string]$username, [string[]]$headers = @()) { Request $base POST 'api/users/login' ('{"username":"' + $username + '","password":"wrong-password"}') $headers }

try {
    $null = & $deploy status   # picks the passwords and ports first, so they are masked before any step could print one
    $settings = @{}
    foreach ($line in [IO.File]::ReadAllLines((Join-Path $state 'settings'))) { $name, $value = $line -split '=', 2; $settings[$name] = $value }
    if ($env:GITHUB_ACTIONS -eq 'true') { $settings.Keys | Where-Object { $_ -like '*PASSWORD' } | ForEach-Object { Write-Output "::add-mask::$($settings[$_])" } }
    $local = "http://localhost:$($settings.API_PORT)"
    $mode = (Get-Item -LiteralPath $state -Force).UnixMode   # -Force: Linux hides a folder whose name starts with a dot
    Check 'deploy.ps1 keeps its folder, with the database passwords and backups, to its owner' ($mode -eq 'drwx------') $mode

    $output = & $deploy deploy
    Check 'deploy.ps1 deploys on Linux and passes its smoke test' ($LASTEXITCODE -eq 0) $output
    if ($failed) { throw 'Nothing to rehearse without a deploy.' }

    $log = Join-Path $state 'tunnel.log'
    $tunnel = Start-Process cloudflared -ArgumentList 'tunnel', '--no-autoupdate', '--url', $local -RedirectStandardError $log -RedirectStandardOutput "$log.out" -PassThru
    $public = ''
    for ($i = 0; $i -lt 60 -and -not $public; $i++) { Start-Sleep -Seconds 1; if (Test-Path -LiteralPath $log) { $public = [regex]::Match([IO.File]::ReadAllText($log), 'https://[a-z0-9.-]+\.trycloudflare\.com').Value } }
    for ($i = 0; $i -lt 1200 -and $public -and (Request $public GET 'health/ready') -ne '200'; $i++) { Start-Sleep -Seconds 1 }   # Cloudflare can publish a new name many minutes late (cloudflared issue 1835); a new tunnel would start that wait again
    $answer = & { $ErrorActionPreference = 'Continue'; "$(& curl -sS -o $body -w '%{http_code}' "$public/health/ready" 2>&1)" }
    Check "the API answers from the internet over HTTPS, through the tunnel ($public)" ($public -and $answer -eq '200') ("last answer: $answer", (Get-Content -Raw -LiteralPath $log))
    if ($failed) { throw 'The API is not reachable from the internet.' }

    $password = -join (1..18 | ForEach-Object { '{0:x2}' -f (Get-Random -Maximum 256) })
    $user = '{"username":"rehearsal_user","password":"' + $password + '"}'
    $steps = @((Request $public POST 'api/users/register' $user), (Request $public POST 'api/users/login' $user))
    $xsrf = (@(Get-Content -LiteralPath $cookies) -match "`tXSRF-TOKEN`t" | Select-Object -Last 1) -split "`t" | Select-Object -Last 1
    $steps += Request $public POST 'api/orders' '{"reference":"R-1","quantity":2}' @("X-XSRF-TOKEN: $xsrf")
    $id = try { ([IO.File]::ReadAllText($body) | ConvertFrom-Json).id } catch { 'none' }
    $steps += Request $public GET "api/orders/$id"
    Check 'over HTTPS through the proxy, a person registers, signs in, places an order and reads it (cookie and CSRF header intact)' ("$steps" -eq '201 204 201 200') "$steps"

    # 30 sign-in attempts a minute per address, whatever the username.
    Remove-Item -LiteralPath $cookies
    $codes = @(); for ($i = 1; $i -le 70 -and $codes[-1] -ne '429'; $i++) { $codes += Login $public "nobody_$i" }
    $server = Login $local 'nobody_on_server'   # cloudflared and this request reach the API from the same address
    $forged = Login $public 'nobody_forged' @('X-Forwarded-For: 203.0.113.7')
    Check 'the sign-in limit counts each client: a limited internet client leaves a client on the server alone' ($codes[-1] -eq '429' -and $server -eq '401') "internet: $codes; on the server: $server"
    Check 'a limited client cannot escape by sending its own X-Forwarded-For' ($forged -eq '429') "forged: $forged"

    Stop-Process -Id $tunnel.Id; $tunnel = $null   # the rest runs on the server, with nothing writing from outside
    $output = & $deploy load -Rate $Rate
    Check "capacity at $Rate requests a second on this runner ($([Environment]::ProcessorCount) cores): under 1% errors and p95 under 500 ms" ($LASTEXITCODE -eq 0) $output
    $output | Where-Object { "$_" -match 'http_req_duration|http_req_failed|http_reqs' } | ForEach-Object { $report.Add("  load: $("$_".Trim())") }

    $output = & $deploy backup
    Check 'deploy.ps1 backup writes a dump' ($LASTEXITCODE -eq 0) $output
    $output = & $deploy restore-test
    Check 'deploy.ps1 restore-test restores it, with the same rows, and the smoke test passes on the copy' ($LASTEXITCODE -eq 0 -and "$output" -match 'the smoke test passes') $output
    $output | Where-Object { "$_" -match '^Restored' } | ForEach-Object { $report.Add("  restore: $_") }
} catch {
    Check "the rehearsal runs to the end ($_)" $false $null
} finally {
    if ($tunnel) { Stop-Process -Id $tunnel.Id -ErrorAction SilentlyContinue }   # the runner, with the deploy's containers, is discarded after the job
}
$summary = if ($failed) { "SUMMARY: $failed failed" } else { 'SUMMARY: all passed' }
if ($env:GITHUB_STEP_SUMMARY) { [IO.File]::AppendAllLines($env:GITHUB_STEP_SUMMARY, [string[]](@($report | ForEach-Object { "    $_" }) + '' + $summary)) }
Write-Output $summary
exit [int]($failed -gt 0)
