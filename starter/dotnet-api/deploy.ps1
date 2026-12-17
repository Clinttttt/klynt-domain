# Rehearses a production deploy on this PC with the steps a server would run: one container image per commit,
# PostgreSQL in Docker, migrations as a one-off step, a smoke test after every deploy, and a rollback when it fails.
# Needs Docker and dotnet-ef. From Git Bash: powershell -NoProfile -ExecutionPolicy Bypass -File deploy.ps1 deploy
#   .\deploy.ps1 deploy      build, migrate, switch, smoke test; on failure, switch back to the running version
#   .\deploy.ps1 rollback    switch to the version before the current one
#   .\deploy.ps1 status      current and previous version, and whether the API is ready
#   .\deploy.ps1 load        load test from tests/load/load.js; record the result in .klynt/verification.md
#   .\deploy.ps1 stop        stops the containers; data and sign-in keys stay in their volumes
# Migrations must only add (columns, tables, indexes), so the previous version still runs after a rollback; the architecture tests fail on one that does not.
param([Parameter(Mandatory)][ValidateSet('deploy', 'rollback', 'status', 'load', 'stop')][string]$Action)
$ErrorActionPreference = 'Stop'
trap { "FAILED: $_"; exit 1 }
[Console]::OutputEncoding = $OutputEncoding = New-Object System.Text.UTF8Encoding($false)
$root = $PSScriptRoot
$state = Join-Path $root '.deploy'
$compose = Join-Path $root 'compose.yaml'
$project = Join-Path $root 'src/Project.Api'
$env:IMAGE = $image = 'Project.Api'.ToLowerInvariant()   # image names are lower case

function Run([scriptblock]$command) {   # a program that fails stops the script
    $ErrorActionPreference = 'Continue'
    $output = & $command 2>&1 | ForEach-Object { "$_" }
    if ($LASTEXITCODE -ne 0) { throw "$command`n$($output -join "`n")" }
    $output
}
function Read-State([string]$name) { $file = Join-Path $state $name; if (Test-Path -LiteralPath $file) { [IO.File]::ReadAllText($file).Trim() } }
function Write-State([string]$name, [string]$value) { [IO.File]::WriteAllText((Join-Path $state $name), $value) }
function Initialize {   # the first run picks a database password and a free port; later runs reuse them
    New-Item -ItemType Directory -Force -Path $state | Out-Null
    $settings = Join-Path $state 'settings'
    if (-not (Test-Path -LiteralPath $settings)) {
        $bytes = New-Object byte[] 18; [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($bytes)
        $listener = [Net.Sockets.TcpListener]::new([Net.IPAddress]::Loopback, 0); $listener.Start(); $port = $listener.LocalEndpoint.Port; $listener.Stop()
        [IO.File]::WriteAllText($settings, "DB_PASSWORD=$(-join ($bytes | ForEach-Object { $_.ToString('x2') }))`nAPI_PORT=$port")
    }
    foreach ($line in [IO.File]::ReadAllLines($settings)) { $name, $value = $line -split '=', 2; Set-Item "env:$name" $value }
    $script:url = "http://localhost:$env:API_PORT"   # on localhost curl sends the sign-in cookie without HTTPS
    $env:TAG = Read-State 'current'
}
function Status([string]$path, [string]$json) {   # the HTTP status of one request; curl keeps the sign-in cookie
    $options = @('-s', '-o', 'NUL', '-w', '%{http_code}', '-b', $cookies, '-c', $cookies, "$url/$path")
    if ($json) { $json | & curl.exe @options -H 'Content-Type: application/json' --data-binary '@-' } else { & curl.exe @options }
}
function Test-Smoke {   # what a new user does first; returns the steps that failed
    $script:cookies = Join-Path $state 'smoke.cookies'
    Remove-Item -LiteralPath $cookies -ErrorAction SilentlyContinue
    $json = '{"username":"smoke_' + [DateTimeOffset]::UtcNow.ToUnixTimeMilliseconds() + '","password":"smoke-test-password"}'
    $steps = [ordered]@{ ready = { Status 'health/ready' }; register = { Status 'api/auth/register' $json }; login = { Status 'api/auth/login' $json }; 'read orders' = { Status 'api/orders/00000000-0000-0000-0000-000000000000' } }
    $expected = @{ ready = '200'; register = '201'; login = '200'; 'read orders' = '404' }
    foreach ($step in $steps.Keys) { $got = & $steps[$step]; if ($got -ne $expected[$step]) { "$step ($got)" } }
}
function Switch-To([string]$tag) {   # replaces the API container and waits until it is ready
    $env:TAG = $tag
    Run { docker compose -f $compose up -d --no-deps api } | Out-Null
    $script:cookies = Join-Path $state 'smoke.cookies'
    for ($i = 0; $i -lt 60 -and (Status 'health/ready') -ne '200'; $i++) { Start-Sleep -Seconds 1 }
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
        Run { dotnet ef migrations bundle --project $project --configuration Release --self-contained --target-runtime linux-x64 --output (Join-Path $state $env:BUNDLE) --force --verbose } | Out-Null
        Run { docker compose -f $compose up -d --wait db } | Out-Null
        Run { docker compose -f $compose run --rm migrate } | Out-Null
        Get-ChildItem -LiteralPath $state -Filter 'efbundle-*' | Where-Object Name -ne $env:BUNDLE | Remove-Item -ErrorAction SilentlyContinue
        $previous = Read-State 'current'
        Switch-To $tag
        $failed = @(Test-Smoke)
        if (-not $failed) {
            if ($previous -and $previous -ne $tag) { Write-State 'previous' $previous }
            Write-State 'current' $tag
            "Deployed $tag at $url"; exit 0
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
    'status' { $script:cookies = Join-Path $state 'smoke.cookies'; "Current: $(Read-State 'current'). Previous: $(Read-State 'previous'). Ready: $(Status 'health/ready')." }
    'load' {   # seed realistic data first when the request reads a list
        Get-Content -Raw (Join-Path $root 'tests/load/load.js') | docker run --rm -i -e "BASE_URL=http://host.docker.internal:$env:API_PORT" grafana/k6 run --quiet -
        exit $LASTEXITCODE
    }
    'stop' { Run { docker compose -f $compose down } | Out-Null; 'Stopped. Data and sign-in keys stay in their volumes; docker compose down -v removes them.' }
}
