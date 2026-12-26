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
    if ($cookies) { $options += '-b', $cookies, '-c', $cookies }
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
        Native { $json | docker exec -i $client curl -s -o /dev/null -w '%{http_code}' -H 'Content-Type: application/json' --data-binary '@-' http://proxy/api/auth/login }
    }
}
function Sql([string]$query) { Native { docker compose @files exec -T db psql -U postgres -At -c $query } }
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
    $image = (Get-ChildItem "$work\src\*\*.csproj" | Select-Object -First 1).BaseName.ToLowerInvariant()   # deploy.ps1 names the image after the project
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
    $files += '-f', "$PSScriptRoot\two-servers.yaml"

    # Sign-in keys in shared storage: a sign-in on server 1 works on server 2.
    Up @{ API2_HOME = 'home2' }
    $cookies = "$work\keys.cookies"; $user = '{"username":"rehearsal_keys","password":"rehearsal-password-1"}'
    $null = Status "http://localhost:$env:API_PORT/api/auth/register" $user $cookies
    $login = Status "http://localhost:$env:API_PORT/api/auth/login" $user $cookies
    $ownKeys = Status "http://localhost:$env:API2_PORT/api/auth/session" '' $cookies
    Up @{ API2_HOME = 'home' }
    $sharedKeys = Status "http://localhost:$env:API2_PORT/api/auth/session" '' $cookies
    Check 'shared keys: signed in on server 1, server 2 answers 200 (with its own keys: 401)' ($login -eq '200' -and $ownKeys -eq '401' -and $sharedKeys -eq '200') "login $login, own keys $ownKeys, shared keys $sharedKeys"

    # Forwarded headers, and limits counted per server. Two client containers have two addresses.
    foreach ($client in $clients) { Native { docker run -d --name $client --network $network --entrypoint sleep curlimages/curl 900 } | Out-Null }
    Up @{ FORWARDED = 'true'; SIGN_IN_LIMIT = '3' }
    $a = @(Attempts $clients[0] 10); $b = @(Attempts $clients[1] 1)
    Check 'forwarded headers: the limit counts each client, so B gets through after A is limited' ($a[-1] -eq '429' -and $b[0] -eq '401') "A: $($a -join ' '); B: $($b -join ' ')"
    Check 'limits count per server: 3 a minute on each of 2 servers lets one client make 6 attempts' (@($a | Where-Object { $_ -eq '401' }).Count -eq 6) "A: $($a -join ' ')"
    Up @{ FORWARDED = 'false' }
    $a = @(Attempts $clients[0] 7); $b = @(Attempts $clients[1] 1)
    Check 'without forwarded headers, every client shares the proxy''s limit (the failure the check catches)' ($b[0] -eq '429') "A: $($a -join ' '); B: $($b -join ' ')"

    # Background jobs: the session cleanup runs on both servers at once and still deletes everything, without errors.
    Up @{ FORWARDED = 'true'; SIGN_IN_LIMIT = '30' }
    $null = Sql "INSERT INTO account_sessions (id, account_id, expires_at) SELECT gen_random_uuid(), a.id, now() - interval '1 day' FROM accounts a, generate_series(1, 5000) WHERE a.username = 'smoke_check'"
    $expired = Sql 'SELECT count(*) FROM account_sessions WHERE expires_at <= now()'
    Up @{ CLEANUP_INTERVAL = '00:00:20' } -Restart
    Start-Sleep -Seconds 30   # the first cleanup runs one interval after each server starts
    $left = Sql 'SELECT count(*) FROM account_sessions WHERE expires_at <= now()'
    $warnings = foreach ($server in 'api', 'api2') { Native { docker logs "$name-$server-1" } | Select-String 'Deleting expired sessions failed' }
    Check 'jobs on 2 servers: both clean up at once, all 5000 expired sessions go, no errors' ("$expired".Trim() -eq '5000' -and "$left".Trim() -eq '0' -and -not $warnings) "before $expired, after $left, warnings: $warnings"

    # Two versions at once, as during a rolling deploy: HEAD on server 1, the older commit on server 2, on HEAD's schema.
    if ($olderTag) {
        Up @{ API2_TAG = $olderTag } @('api2')
        $cookies = "$work\versions.cookies"; $user = '{"username":"rehearsal_versions","password":"rehearsal-password-1"}'
        $register = Status "http://localhost:$env:API_PORT/api/auth/register" $user $cookies   # HEAD writes the account
        $login = Status "http://localhost:$env:API2_PORT/api/auth/login" $user $cookies         # the older commit reads it and writes a session
        $session = Status "http://localhost:$env:API_PORT/api/auth/session" '' $cookies         # HEAD reads that session
        Check "two versions: HEAD ($env:TAG) and $olderTag serve side by side on HEAD's schema and read each other's rows" ($register -eq '201' -and $login -eq '200' -and $session -eq '200') "register on HEAD $register, login on $olderTag $login, session on HEAD $session"
        $rollback = Native { & (Get-Process -Id $PID).Path -NoProfile -ExecutionPolicy Bypass -File "$work\deploy.ps1" rollback }
        $session = Status "http://localhost:$env:API_PORT/api/auth/session" '' $cookies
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
    $logins = @(1..10 | ForEach-Object { Status "http://localhost:$env:API2_PORT/api/auth/login" '{"username":"rehearsal_keys","password":"rehearsal-password-1"}' })
    Check 'database restart: server 2 retries on its closed connections, so 10 of 10 sign-ins succeed' (@($logins | Where-Object { $_ -ne '200' }).Count -eq 0) "sign-ins: $($logins -join ' ')"
} finally {
    $ErrorActionPreference = 'Continue'
    if ($Keep) { "Kept $work. To remove it: docker compose -f `"$work\compose.yaml`" -f `"$PSScriptRoot\two-servers.yaml`" down -v, then delete the folder." }
    elseif ($files) {
        if (-not $env:DB_PASSWORD) { $env:DB_PASSWORD = 'unused' }
        foreach ($client in $clients) { docker rm -f $client *> $null }
        docker compose @files down -v --remove-orphans *> $null
        foreach ($tag in $built) { if ($before -notcontains $tag) { docker rmi "${image}:$tag" *> $null } }   # only the tags this run added
    }
    if (-not $Keep -and (Test-Path -LiteralPath $work)) { Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction SilentlyContinue }
}
"SUMMARY: $(if ($failed) { "$failed failed" } else { 'all passed' })"
exit [int]($failed -gt 0)
