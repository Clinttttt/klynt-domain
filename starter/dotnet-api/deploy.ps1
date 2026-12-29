# Rehearses a production deploy on this PC with the steps a server would run: one container image per commit,
# PostgreSQL in Docker, migrations as a one-off step, a smoke test after every deploy, and a rollback when it fails.
# Needs Docker and dotnet-ef. From Git Bash: powershell -NoProfile -ExecutionPolicy Bypass -File deploy.ps1 deploy. On Linux: pwsh ./deploy.ps1 deploy
#   .\deploy.ps1 deploy         build, migrate, switch, smoke test; on failure, switch back to the running version
#   .\deploy.ps1 rollback       switch to the version before the current one
#   .\deploy.ps1 status         current and previous version, and whether the API is ready
#   .\deploy.ps1 backup         a pg_dump of the database into .deploy/backups
#   .\deploy.ps1 restore-test   restores the newest backup into a scratch database, checks it, and reports the recovery time;
#                               it compares row counts with the live database, so run it while nothing writes
#   .\deploy.ps1 load [-Rate 50] [-Spike | -Soak]
#                               k6 load test from tests/load/load.js; compare the result with the Scale targets in .klynt/project.md
#   .\deploy.ps1 stop           stops the containers; data and CSRF keys stay in their volumes
# Migrations must only add (columns, tables, indexes), so the previous version still runs after a rollback; the architecture tests fail on one that does not.
param(
    [Parameter(Mandatory)][ValidateSet('deploy', 'rollback', 'status', 'backup', 'restore-test', 'load', 'stop')][string]$Action,
    [int]$Rate = 50,   # load: requests a second, the peak for the capacity test and the normal load for -Spike and -Soak
    [switch]$Spike,
    [switch]$Soak
)
$ErrorActionPreference = 'Stop'
trap { "FAILED: $_"; exit 1 }
[Console]::OutputEncoding = $OutputEncoding = New-Object System.Text.UTF8Encoding($false)
$root = $PSScriptRoot
$state = Join-Path $root '.deploy'
$compose = Join-Path $root 'compose.yaml'
$onWindows = $env:OS -eq 'Windows_NT'   # on a Linux server the same steps run under pwsh
$project = Join-Path $root 'src/Project.Api'
$env:IMAGE = $image = 'Project.Api'.ToLowerInvariant()   # image names are lower case

function Run([scriptblock]$command) {   # a program that fails stops the script
    $ErrorActionPreference = 'Continue'
    $output = & $command 2>&1 | ForEach-Object { "$_" }
    if ($LASTEXITCODE -ne 0) { throw "$command`n$($output -join "`n")" }
    $output
}
function Invoke-Sql([string]$database, [string]$sql) { Run { $sql | docker compose -f $compose exec -T db psql -U postgres -d $database -v ON_ERROR_STOP=1 -q -At } }
function Read-State([string]$name) { $file = Join-Path $state $name; if (Test-Path -LiteralPath $file) { [IO.File]::ReadAllText($file).Trim() } }
function Write-State([string]$name, [string]$value) { [IO.File]::WriteAllText((Join-Path $state $name), $value) }
function Get-FreePort { $listener = [Net.Sockets.TcpListener]::new([Net.IPAddress]::Loopback, 0); $listener.Start(); $listener.LocalEndpoint.Port; $listener.Stop() }
function Initialize {   # the first run picks secrets and free ports; later runs reuse them and add any that a newer deploy.ps1 needs
    New-Item -ItemType Directory -Force -Path $state | Out-Null
    if (-not $onWindows) { chmod 700 $state }   # it holds the database passwords and the backups
    $settings = Join-Path $state 'settings'
    $values = [ordered]@{}
    if (Test-Path -LiteralPath $settings) { foreach ($line in [IO.File]::ReadAllLines($settings)) { $name, $value = $line -split '=', 2; $values[$name] = $value } }
    foreach ($name in 'DB_PASSWORD', 'API_DB_PASSWORD', 'SMOKE_PASSWORD', 'JWT_SECRET_KEY') {
        if (-not $values[$name]) { $bytes = New-Object byte[] 32; [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($bytes); $values[$name] = -join ($bytes | ForEach-Object { $_.ToString('x2') }) }
    }
    foreach ($name in 'API_PORT', 'DASHBOARD_PORT') { if (-not $values[$name]) { $values[$name] = Get-FreePort } }
    [IO.File]::WriteAllLines($settings, [string[]]@($values.Keys | ForEach-Object { "$_=$($values[$_])" }))
    foreach ($name in $values.Keys) { Set-Item "env:$name" $values[$name] }
    $script:url = "http://localhost:$env:API_PORT"   # on localhost curl sends the sign-in cookie without HTTPS
    $script:cookies = Join-Path $state 'smoke.cookies'
    $env:TAG = Read-State 'current'
}
$curl = if ($onWindows) { 'curl.exe' } else { 'curl' }   # Windows PowerShell's "curl" is Invoke-WebRequest
function Status([string]$path, [string]$json) {   # the HTTP status of one request; curl keeps the sign-in cookie
    $options = @('-s', '-o', $(if ($onWindows) { 'NUL' } else { '/dev/null' }), '-w', '%{http_code}', '-b', $cookies, '-c', $cookies, "$url/$path")
    if ($json) { $json | & $curl @options -H 'Content-Type: application/json' --data-binary '@-' } else { & $curl @options }
}
function Test-Smoke {   # what a new user does first, as one fixed account: the first deploy registers it, later ones find it taken
    Remove-Item -LiteralPath $cookies -ErrorAction SilentlyContinue
    $json = '{"username":"smoke_check","password":"' + $env:SMOKE_PASSWORD + '"}'
    $steps = [ordered]@{ ready = { Status 'health/ready' }; register = { Status 'api/users/register' $json }; login = { Status 'api/users/login' $json }; 'read orders' = { Status 'api/orders/00000000-0000-0000-0000-000000000000' } }
    $expected = @{ ready = '200'; register = '201|409'; login = '204'; 'read orders' = '404' }
    foreach ($step in $steps.Keys) { $got = & $steps[$step]; if ($got -notmatch "^($($expected[$step]))$") { "$step ($got)" } }
}
function Wait-Ready { for ($i = 0; $i -lt 60 -and (Status 'health/ready') -ne '200'; $i++) { Start-Sleep -Seconds 1 } }
function Get-NetworkRange {   # this stack's Docker network, the range a proxy on the host or in a container calls the API from
    $db = Run { docker compose -f $compose ps -q db }
    $network = Run { docker inspect $db --format '{{range .NetworkSettings.Networks}}{{.NetworkID}}{{end}}' }
    (Run { docker network inspect $network --format '{{range .IPAM.Config}}{{.Subnet}},{{end}}' }).TrimEnd(',')
}
function Switch-To([string]$tag) {   # replaces the API container and waits until it is ready
    $env:TAG = $tag; $env:TRUSTED_PROXIES = Get-NetworkRange
    Run { docker compose -f $compose up -d --no-deps api } | Out-Null
    Wait-Ready
}
function Grant-ApiRole {   # the API's own role reads and writes rows; every deploy repeats the grants, so new modules and tables are covered
    Invoke-Sql 'postgres' @"
DO `$`$ BEGIN IF NOT EXISTS (SELECT FROM pg_roles WHERE rolname = 'api') THEN CREATE ROLE api LOGIN; END IF; END `$`$;
ALTER ROLE api PASSWORD '$env:API_DB_PASSWORD';
DO `$`$ DECLARE module text; BEGIN
  FOR module IN SELECT nspname FROM pg_namespace WHERE nspname NOT LIKE 'pg\_%' AND nspname <> 'information_schema' LOOP
    EXECUTE format('GRANT USAGE ON SCHEMA %1`$I TO api; GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA %1`$I TO api; GRANT USAGE, SELECT ON ALL SEQUENCES IN SCHEMA %1`$I TO api', module);
  END LOOP;
END `$`$;
REVOKE ALL ON "__EFMigrationsHistory" FROM api;
"@ | Out-Null
}
function New-Tag {   # the commit; uncommitted changes, or no Git yet, add a time stamp so every image tag stays unique
    $ErrorActionPreference = 'Continue'
    $stamp = [DateTime]::UtcNow.ToString('yyyyMMddHHmmss')
    $sha = git -C $root rev-parse --short HEAD 2>$null
    if ($LASTEXITCODE -ne 0) { return "build-$stamp" }
    if (git -C $root status --porcelain) { "$sha-dirty-$stamp" } else { $sha }
}

Initialize
switch ($Action) {
    'deploy' {
        $tag = New-Tag
        Run { dotnet publish $project -c Release --os linux --arch x64 /t:PublishContainer "-p:ContainerRepository=$image" "-p:ContainerImageTag=$tag" --nologo } | Out-Null
        $env:BUNDLE = "efbundle-$tag"   # a new file per deploy: Windows may still hold the last one open
        Run { dotnet ef migrations bundle --project $project --startup-project $project --configuration Release --self-contained --target-runtime linux-x64 --output (Join-Path $state $env:BUNDLE) --force --verbose } | Out-Null
        Run { docker compose -f $compose up -d --wait db dashboard } | Out-Null
        Run { docker compose -f $compose run --rm migrate } | Out-Null
        Grant-ApiRole
        Get-ChildItem -LiteralPath $state -Filter 'efbundle-*' | Where-Object Name -ne $env:BUNDLE | Remove-Item -ErrorAction SilentlyContinue
        $previous = Read-State 'current'
        Switch-To $tag
        $failed = @(Test-Smoke)
        if (-not $failed) {
            if ($previous -and $previous -ne $tag) { Write-State 'previous' $previous }
            Write-State 'current' $tag
            "Deployed $tag at $url. Metrics, traces and logs: http://localhost:$env:DASHBOARD_PORT"; exit 0
        }
        "Smoke test failed on ${tag}: $($failed -join ', ')"
        if (-not $previous) { 'Nothing to roll back to.'; exit 1 }
        Switch-To $previous
        $after = @(Test-Smoke)
        if ($after) { "Rolled back to $previous, which fails too: $($after -join ', ')" } else { "Rolled back to $previous; it passes the smoke test." }
        exit 1
    }
    'rollback' {
        $previous = Read-State 'previous'; $current = Read-State 'current'
        if (-not $previous) { throw 'There is no previous version.' }
        Switch-To $previous
        $failed = @(Test-Smoke)
        if ($failed) { throw "$previous fails the smoke test: $($failed -join ', ')" }
        Write-State 'current' $previous; Write-State 'previous' $current
        "Rolled back to $previous at $url"
    }
    'status' { "Current: $(Read-State 'current'). Previous: $(Read-State 'previous'). Ready: $(Status 'health/ready'). Dashboard: http://localhost:$env:DASHBOARD_PORT" }
    'backup' {
        $backups = Join-Path $state 'backups'
        New-Item -ItemType Directory -Force -Path $backups | Out-Null
        $name = "postgres-$([DateTime]::UtcNow.ToString('yyyyMMdd-HHmmss')).dump"
        Run { docker compose -f $compose up -d --wait db } | Out-Null
        Run { docker compose -f $compose exec -T db pg_dump -U postgres -Fc -f "/tmp/$name" postgres } | Out-Null
        Run { docker compose -f $compose cp "db:/tmp/$name" (Join-Path $backups $name) } | Out-Null
        Run { docker compose -f $compose exec -T db rm "/tmp/$name" } | Out-Null
        "Backed up to $(Join-Path $backups $name). It sits on the same PC as the database: keep a copy elsewhere, and run restore-test."
    }
    'restore-test' {
        $backup = Get-ChildItem -LiteralPath (Join-Path $state 'backups') -Filter '*.dump' -ErrorAction SilentlyContinue | Sort-Object Name | Select-Object -Last 1
        if (-not $backup) { throw 'There is no backup yet: run .\deploy.ps1 backup first.' }
        if (-not $env:TAG) { throw 'Nothing is deployed yet.' }
        $clock = [Diagnostics.Stopwatch]::StartNew()
        $counts = @'
SELECT string_agg(format('%s.%s=%s', table_schema, table_name, (xpath('/row/c/text()', query_to_xml(format('SELECT count(*) AS c FROM %I.%I', table_schema, table_name), false, true, '')))[1]), ' ' ORDER BY table_schema, table_name)
FROM information_schema.tables WHERE table_schema NOT IN ('pg_catalog', 'information_schema') AND table_type = 'BASE TABLE';
SELECT string_agg(migration_id, ' ' ORDER BY migration_id) FROM "__EFMigrationsHistory";
'@
        try {
            Run { docker compose -f $compose cp $backup.FullName db:/tmp/restore.dump } | Out-Null
            Invoke-Sql 'postgres' "DROP DATABASE IF EXISTS restore_test WITH (FORCE);`nCREATE DATABASE restore_test;" | Out-Null
            Run { docker compose -f $compose exec -T db pg_restore -U postgres -d restore_test --exit-on-error /tmp/restore.dump } | Out-Null
            $live = Invoke-Sql 'postgres' $counts; $restored = Invoke-Sql 'restore_test' $counts
            if ("$live" -ne "$restored") { throw "The restored database differs from the live one (did something write after the backup?).`nLive:     $live`nRestored: $restored" }

            $port = Get-FreePort
            $env:DB_NAME = 'restore_test'
            & { $ErrorActionPreference = 'Continue'; docker rm -f restore-test-api *> $null }
            Run { docker compose -f $compose run -d --no-deps --name restore-test-api -p "127.0.0.1:${port}:8080" api } | Out-Null
            $script:url = "http://localhost:$port"
            Wait-Ready
            $failed = @(Test-Smoke)
            if ($failed) { throw "An API on the restored database fails the smoke test: $($failed -join ', ')" }
        } finally {
            $env:DB_NAME = $null
            $ErrorActionPreference = 'Continue'
            docker rm -f restore-test-api *> $null
            'DROP DATABASE IF EXISTS restore_test WITH (FORCE);' | docker compose -f $compose exec -T db psql -U postgres -q *> $null
            docker compose -f $compose exec -T db rm -f /tmp/restore.dump *> $null
        }
        $tables = ("$live" -split '\s+' | Where-Object { $_ -match '=' }).Count
        "Restored $($backup.Name) in $([int]$clock.Elapsed.TotalSeconds) s: $tables tables with the same row counts, the same migrations, and the smoke test passes."
        "That is the recovery time; the backup is $([int]([DateTime]::Now - $backup.LastWriteTime).TotalMinutes) minutes old. Compare both with Data loss in .klynt/project.md."
    }
    'load' {   # seed realistic data first when the requests read lists
        if (-not $env:TAG) { throw 'Nothing is deployed yet.' }
        $scenario = if ($Spike) { 'spike' } elseif ($Soak) { 'soak' } else { 'capacity' }
        [IO.File]::WriteAllText((Join-Path $state 'load.env'), "SignInAttemptsPerMinute=1000000`nJwt__ExpirationInMinutes=1440`n")   # k6 sends everything from one address, and signs in once
        try {
            Switch-To $env:TAG
            # k6 shares the API container's network, so no port forwarder sits between them: Docker Desktop's drops connections under load
            $api = Run { docker compose -f $compose ps -q api }
            Get-Content -Raw (Join-Path $root 'tests/load/load.js') |
                docker run --rm -i --network "container:$api" -e 'BASE_URL=http://localhost:8080' -e "SCENARIO=$scenario" -e "RATE=$Rate" grafana/k6 run --quiet -
            $exit = $LASTEXITCODE
        } finally {
            Remove-Item -LiteralPath (Join-Path $state 'load.env') -ErrorAction SilentlyContinue
            Switch-To $env:TAG
        }
        exit $exit
    }
    'stop' { Run { docker compose -f $compose down } | Out-Null; 'Stopped. Data and CSRF keys stay in their volumes; docker compose down -v removes them.' }
}
