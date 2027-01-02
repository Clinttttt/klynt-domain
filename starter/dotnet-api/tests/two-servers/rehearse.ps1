# Rehearses a second API server on this PC: two servers behind a proxy (Caddy) on one database, and a check for each row of
# "Before the second server" in Klynt's docs/architecture/scaling.md. Each check is also shown failing where it should.
# It runs on a clone of the last commit in a temporary folder, so this project's .deploy state, containers and images stay
# as they are. Needs what deploy.ps1 needs. About 10 minutes.
#   .\tests\two-servers\rehearse.ps1                   HEAD beside the release deploy.ps1 runs now, or beside HEAD~1
#   .\tests\two-servers\rehearse.ps1 -Older <commit>   HEAD beside that commit
#   -Keep leaves the stack and the clone running, to look at
param([string]$Older, [switch]$Keep)
$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = $OutputEncoding = New-Object System.Text.UTF8Encoding($false)
$project = (Resolve-Path "$PSScriptRoot\..\..").Path
$work = Join-Path ([IO.Path]::GetTempPath()) ('two-servers-' + [guid]::NewGuid().ToString('N').Substring(0, 8))
$name = Split-Path $work -Leaf   # compose names the containers and the network after the folder
$network = "${name}_default"
$clients = 'a', 'b' | ForEach-Object { "$name-client-$_" }
$built = @(); $failed = 0
$burst = @'
import http from 'k6/http';
const statuses = ['0', '200', '429', '500', '502', '503', '504'];   // a threshold per status makes the summary count each one
export const options = { vus: 150, duration: '20s', thresholds: Object.fromEntries(statuses.map(s => [`http_reqs{status:${s}}`, ['count>=0']])) };
export default function () { http.get('http://proxy/health/ready'); }
'@

function Check([string]$check, [bool]$ok, $detail) { if ($ok) { "PASS: $check" } else { $script:failed++; "FAIL: $check"; @($detail) | ForEach-Object { "    $_" } } }
function Native([scriptblock]$command) { $ErrorActionPreference = 'Continue'; & $command 2>&1 | ForEach-Object { "$_" } }
function Get-FreePort { $listener = [Net.Sockets.TcpListener]::new([Net.IPAddress]::Loopback, 0); $listener.Start(); $listener.LocalEndpoint.Port; $listener.Stop() }
function Status([string]$url, [string]$json, [string]$cookies) {   # the HTTP status of one request from this PC
    $options = @('-s', '-o', 'NUL', '-w', '%{http_code}', $url)
    if ($cookies) {
        $options += '-b', $cookies, '-c', $cookies
        $token = if (Test-Path -LiteralPath $cookies) { [regex]::Match([IO.File]::ReadAllText($cookies), 'XSRF-TOKEN\s+(\S+)').Groups[1].Value }
        if ($token) { $options += '-H', "X-XSRF-TOKEN: $token" }
    }
    if ($json) { $json | & curl.exe @options -H 'Content-Type: application/json' --data-binary '@-' } else { & curl.exe @options }
}
function Deploy([string]$commit) {   # deploys a commit of the clone with that commit's deploy.ps1; returns the image tag
    Native { git -C $work checkout -q --force $commit } | Out-Null
    Push-Location -LiteralPath $work   # an older deploy.ps1 takes EF's startup project from the current folder
    try { $output = Native { & (Get-Process -Id $PID).Path -NoProfile -ExecutionPolicy Bypass -File "$work\deploy.ps1" deploy } } finally { Pop-Location }
    if ("$output" -notmatch 'Deployed') { throw "deploy.ps1 failed on ${commit}: $output" }
    $tag = [IO.File]::ReadAllText("$work\.deploy\current").Trim()
    $script:built += $tag
    $tag
}
function Up([hashtable]$settings, [string[]]$services = @('api', 'api2', 'proxy'), [switch]$Restart) {   # applies settings, waits for both servers
    foreach ($key in $settings.Keys) { Set-Item "env:$key" $settings[$key] }
    $extra = @(if ($Restart) { '--force-recreate' })   # an array: PowerShell splats a lone string one character at a time
    Native { docker compose @files up -d --no-deps @extra @services } | Out-Null
    foreach ($port in $env:API_PORT, $env:API2_PORT) { for ($i = 0; $i -lt 90 -and (Status "http://localhost:$port/health/ready") -ne '200'; $i++) { Start-Sleep -Seconds 1 } }
}
function Attempts([string]$client, [int]$count) {   # failed sign-ins through the proxy from one client container, each with a new username
    1..$count | ForEach-Object {
        $json = "{`"username`":`"nobody_$_$(Get-Random)`",`"password`":`"wrong-password-123`"}"
        Native { $json | docker exec -i $client curl -s -o /dev/null -w '%{http_code}' -H 'Content-Type: application/json' --data-binary '@-' http://proxy/api/users/login }
    }
}
function Burst {   # 150 users call /health/ready, which opens a database connection, for 20 seconds; returns the failed share in %
    $output = Native { $burst | docker run --rm -i --network $network grafana/k6 run --quiet - }
    $script:statuses = ([regex]::Matches("$output", '\{ status:(\d+) \}\.*:\s*(\d+)') | ForEach-Object { "$($_.Groups[1].Value): $($_.Groups[2].Value)" }) -join ', '
    $match = [regex]::Match("$output", 'http_req_failed\.*:\s*([\d.]+)%')
    if ($match.Success) { [double]$match.Groups[1].Value } else { "no k6 summary: $output" }
}

try {
    if (Native { git -C $project status --porcelain }) { 'Uncommitted changes are left out: the rehearsal runs the last commit.' }
    'Pulling images (proxy, client, k6)...'
    foreach ($image in 'caddy:2-alpine', 'curlimages/curl', 'grafana/k6') { Native { docker pull -q $image } | Out-Null }
    Native { git clone -q $project $work } | Out-Null
    if (-not (Test-Path -LiteralPath "$work\deploy.ps1")) { throw "No deploy.ps1 in the last commit of $project; the rehearsal needs Git and a commit." }
    $files = @('-f', "$work\compose.yaml")
    $image = (Get-Item "$work\src\*\Modules\Users" | Select-Object -First 1).Parent.Parent.Name.ToLowerInvariant()   # deploy.ps1 names the image after the project
    $before = @(Native { docker images $image --format '{{.Tag}}' })
    $head = "$(Native { git -C $work rev-parse HEAD })"
    $current = if (Test-Path -LiteralPath "$project\.deploy\current") { ([IO.File]::ReadAllText("$project\.deploy\current").Trim() -split '-')[0] }
    $older = foreach ($candidate in $(if ($Older) { $Older } else { $current, 'HEAD~1' })) {
        if (-not $candidate) { continue }
        $sha = "$(Native { git -C $work rev-parse --verify --quiet "$candidate^{commit}" })"
        if ($sha -match '^[0-9a-f]{40}$' -and $sha -ne $head) { $sha; break }
    }
    if ($Older -and -not $older) { throw "-Older $Older is not a commit of $project other than HEAD." }

    $olderTag = if ($older) { Deploy $older }
    $env:TAG = Deploy $head
    'Deployed: HEAD as ' + $env:TAG + $(if ($olderTag) { ", and $olderTag before it" })
    foreach ($line in [IO.File]::ReadAllLines("$work\.deploy\settings")) { $key, $value = $line -split '=', 2; Set-Item "env:$key" $value }
    $env:IMAGE = $image; $env:API2_PORT = Get-FreePort; $env:PROXY_PORT = Get-FreePort
    $proxies = (Native { docker network inspect $network --format '{{range .IPAM.Config}}{{.Subnet}},{{end}}' }).TrimEnd(',')
    $env:TRUSTED_PROXIES = $proxies
    $files += '-f', "$PSScriptRoot\two-servers.yaml"

    # CSRF keys in shared storage: someone who signed in on server 1 can change something on server 2.
    Up @{ API2_HOME = 'home2' }
    $cookies = "$work\keys.cookies"; $user = '{"username":"rehearsal_keys","password":"rehearsal-password-1"}'
    $null = Status "http://localhost:$env:API_PORT/api/users/register" $user $cookies
    $login = Status "http://localhost:$env:API_PORT/api/users/login" $user $cookies
    $ownKeys = Status "http://localhost:$env:API2_PORT/api/users/logout" '{}' $cookies
    Up @{ API2_HOME = 'home' }
    $sharedKeys = Status "http://localhost:$env:API2_PORT/api/users/logout" '{}' $cookies
    Check 'shared keys: signed in on server 1, a change on server 2 answers 204 (with its own keys: 400)' ($login -eq '204' -and $ownKeys -eq '400' -and $sharedKeys -eq '204') "login $login, own keys $ownKeys, shared keys $sharedKeys"

    # Forwarded headers, and limits counted per server. Two client containers have two addresses.
    foreach ($client in $clients) { Native { docker run -d --name $client --network $network --entrypoint sleep curlimages/curl 900 } | Out-Null }
    Up @{ SIGN_IN_LIMIT = '3' }
    $a = @(Attempts $clients[0] 10); $b = @(Attempts $clients[1] 1)
    Check 'forwarded headers: the limit counts each client, so B gets through after A is limited' ($a[-1] -eq '429' -and $b[0] -eq '401') "A: $($a -join ' '); B: $($b -join ' ')"
    Check 'limits count per server: 3 a minute on each of 2 servers lets one client make 6 attempts' (@($a | Where-Object { $_ -eq '401' }).Count -eq 6) "A: $($a -join ' ')"
    Up @{ TRUSTED_PROXIES = '' }
    $a = @(Attempts $clients[0] 7); $b = @(Attempts $clients[1] 1)
    Check 'without a trusted proxy, every client shares the proxy''s limit (the failure the check catches)' ($b[0] -eq '429') "A: $($a -join ' '); B: $($b -join ' ')"

    Up @{ TRUSTED_PROXIES = $proxies; SIGN_IN_LIMIT = '30' }   # back to the defaults for the checks below

    # Two versions at once, as during a rolling deploy: HEAD on server 1, the older commit on server 2, on HEAD's schema.
    if ($olderTag) {
        Up @{ API2_TAG = $olderTag } @('api2')
        $cookies = "$work\versions.cookies"; $user = '{"username":"rehearsal_versions","password":"rehearsal-password-1"}'
        $register = Status "http://localhost:$env:API_PORT/api/users/register" $user $cookies   # HEAD writes the account
        $login = Status "http://localhost:$env:API2_PORT/api/users/login" $user $cookies         # the older commit reads it and writes a refresh token
        $session = Status "http://localhost:$env:API_PORT/api/users/refresh" '{}' $cookies       # HEAD reads that token
        Check "two versions: HEAD ($env:TAG) and $olderTag serve side by side on HEAD's schema and read each other's rows" ($register -eq '201' -and $login -eq '204' -and $session -eq '204') "register on HEAD $register, login on $olderTag $login, refresh on HEAD $session"
        $rollback = Native { & (Get-Process -Id $PID).Path -NoProfile -ExecutionPolicy Bypass -File "$work\deploy.ps1" rollback }
        $session = Status "http://localhost:$env:API_PORT/api/users/me" '' $cookies
        Check "rollback with 2 servers: both on $olderTag, still on HEAD's schema, and the sign-in still works" ("$rollback" -match "Rolled back to $olderTag" -and $session -eq '200') "rollback: $rollback; session $session"
    } else { 'NOT RUN: two versions and rollback (no older commit; pass -Older <commit>)' }

    # Pool budget: max_connections 15 leaves 12 for the API role. Two servers with Npgsql's default pool of 100 overrun it;
    # 5 each (10 in all) fit, with room left for migrations and admin.
    Up @{ DB_MAX_CONNECTIONS = '15'; POOL = '100'; API2_TAG = '' } @('db', 'api', 'api2', 'proxy')
    $overrun = Burst; $overrunStatuses = $statuses
    $refused = @(Native { docker logs "$name-db-1" } | Select-String 'too many clients|remaining connection slots are reserved').Count
    Up @{ POOL = '5' } @('db', 'api', 'api2', 'proxy') -Restart
    $fits = Burst
    Check 'pool budget: pools that sum past max_connections fail under load; pools that fit do not' ($overrun -is [double] -and $overrun -gt 0 -and $refused -gt 0 -and $fits -is [double] -and $fits -eq 0) "default pools: $overrun% failed ($overrunStatuses), $refused refused by PostgreSQL; 5 each: $fits% failed ($statuses)"

    # Database restart (maintenance, failover): the servers' pooled connections are closed; commands retry on new ones.
    $null = Native { docker compose @files restart db }
    for ($i = 0; $i -lt 30 -and "$(Native { docker compose @files exec -T db pg_isready -U postgres })" -notmatch 'accepting'; $i++) { Start-Sleep -Seconds 1 }
    $logins = @(1..10 | ForEach-Object { Status "http://localhost:$env:API2_PORT/api/users/login" '{"username":"rehearsal_keys","password":"rehearsal-password-1"}' })
    Check 'database restart: server 2 retries on its closed connections, so 10 of 10 sign-ins succeed' (@($logins | Where-Object { $_ -ne '204' }).Count -eq 0) "sign-ins: $($logins -join ' ')"
} finally {
    $ErrorActionPreference = 'Continue'
    if ($Keep) { "Kept $work. To remove it: docker compose -f `"$work\compose.yaml`" -f `"$PSScriptRoot\two-servers.yaml`" down -v, then delete the folder." }
    elseif ($files) {
        foreach ($key in 'DB_PASSWORD', 'JWT_SECRET_KEY') { if (-not (Test-Path "env:$key")) { Set-Item "env:$key" 'unused' } }   # compose stops without them
        foreach ($client in $clients) { docker rm -f $client *> $null }
        $env:API2_HOME = 'home2'   # down -v removes only the volumes a server uses
        docker compose @files down -v --remove-orphans *> $null
        foreach ($tag in $built) { if ($before -notcontains $tag) { docker rmi "${image}:$tag" *> $null } }   # only the tags this run added
    }
    if (-not $Keep -and (Test-Path -LiteralPath $work)) { Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction SilentlyContinue }
}
"SUMMARY: $(if ($failed) { "$failed failed" } else { 'all passed' })"
exit [int]($failed -gt 0)
