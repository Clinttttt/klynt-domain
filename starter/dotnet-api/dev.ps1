# Runs this API against a throwaway database, so you can try it and see what it did. Needs Docker.
#   .\dev.ps1 start                              database, migrations, API, and two accounts: user and admin
#   .\dev.ps1 start -Dashboard                   the same, and a page with every request's traces, SQL and logs
#   .\dev.ps1 send user POST api/invoices '{"reference":"A-1","amount":2}'
#                                                one request as user, admin or nobody: the answer, then what the API logged
#   .\dev.ps1 sql "SELECT * FROM users.users"    what is in the database
#   .\dev.ps1 stop                               removes everything
# After a code change, start again: it rebuilds and begins with an empty database. Tests can run meanwhile.
# From Git Bash: powershell -NoProfile -ExecutionPolicy Bypass -File dev.ps1 start
param([Parameter(Mandatory)][ValidateSet('start', 'send', 'sql', 'stop')][string]$Action, [string]$Account, [string]$Method = 'GET', [string]$Path, [string]$Body, [switch]$Dashboard)
$ErrorActionPreference = 'Stop'
trap { "FAILED: $_"; if ($Action -eq 'start') { Stop-All }; exit 1 }
[Console]::OutputEncoding = $OutputEncoding = New-Object System.Text.UTF8Encoding($false)
$project = Join-Path $PSScriptRoot 'src/Project.Api'
$state = Join-Path $PSScriptRoot '.dev'
$log = Join-Path $state 'api.log'
$password = 'throwaway-database-only'
$jwt = "--Jwt:SecretKey $([guid]::NewGuid().ToString('N') * 2) --Jwt:ExpirationInMinutes 1440"   # a day, so send stays signed in

function Run([scriptblock]$command) {   # a program that fails stops the script
    $ErrorActionPreference = 'Continue'
    $output = & $command 2>&1 | ForEach-Object { "$_" }
    if ($LASTEXITCODE -ne 0) { throw "$command`n$($output -join "`n")" }
    $output
}
function Read-State([string]$name) { $file = Join-Path $state $name; if (Test-Path -LiteralPath $file) { [IO.File]::ReadAllText($file) } }
function Read-Log { $stream = [IO.File]::Open($log, 'Open', 'Read', 'ReadWrite'); try { (New-Object IO.StreamReader($stream)).ReadToEnd() } finally { $stream.Dispose() } }
function Stop-All {
    $id, $started = (Read-State 'process') -split '\|'
    if ($id -and "$((Get-Process -Id $id -ErrorAction SilentlyContinue).StartTime.Ticks)" -eq $started) {   # cmd and the API it started
        $ids = @($id) + (Get-CimInstance Win32_Process -Filter "ParentProcessId=$id").ProcessId
        Get-Process -Id $ids -ErrorAction SilentlyContinue | Stop-Process -Force -PassThru | Wait-Process
    }
    foreach ($container in (Read-State 'container'), (Read-State 'dashboard')) {
        if ($container -and (docker ps -aq --no-trunc --filter "id=$container")) { Run { docker rm -fv $container } | Out-Null }   # -v: the database keeps its rows in a volume of its own
    }
    if (Test-Path -LiteralPath $state) { Remove-Item -LiteralPath $state -Recurse -Force }
}
function Send([string]$account, [string]$method, [string]$path, [string]$json) {   # curl keeps the sign-in cookie
    $cookies = Join-Path $state "$account.cookies"
    $options = @('-sS', '-i', '-X', $method, "$(Read-State 'url')/$($path.TrimStart('/'))")
    if ($account -ne 'nobody') { $options += '-b', $cookies, '-c', $cookies }   # nobody is never signed in, even after a login
    $token = [regex]::Match("$(Read-State "$account.cookies")", 'XSRF-TOKEN\s+(\S+)').Groups[1].Value
    if ($token) { $options += '-H', "X-XSRF-TOKEN: $token" }
    if ($json) { $json | & curl.exe @options -H 'Content-Type: application/json' --data-binary '@-' } else { & curl.exe @options }
}
if ($Action -in 'send', 'sql' -and -not (Read-State 'url')) { throw 'Not running. Start it with: .\dev.ps1 start' }

switch ($Action) {
    'start' {
        Stop-All
        New-Item -ItemType Directory -Path $state | Out-Null
        $container = Run { docker run -d --rm -e "POSTGRES_PASSWORD=$password" -p '127.0.0.1::5432' postgres:18-alpine } | Select-Object -Last 1
        [IO.File]::WriteAllText("$state/container", $container)
        $port = (Run { docker port $container 5432/tcp }) -replace '^.*:', ''
        for ($i = 0; $i -lt 60; $i++) { docker exec $container pg_isready -q -h 127.0.0.1; if ($LASTEXITCODE -eq 0) { break }; Start-Sleep -Milliseconds 500 }

        $connection = "Host=127.0.0.1;Port=$port;Database=postgres;Username=postgres;Password=$password"
        Run { dotnet publish $project -c Debug -o "$state/app" --nologo } | Out-Null   # its own copy, so the tests can rebuild while it runs
        Run { dotnet "$state/app/Project.Api.dll" --ConnectionStrings:Default $connection --migrate } | Out-Null
        New-Item -ItemType File -Path $log | Out-Null
        if ($Dashboard) {   # the same image as compose.yaml, open only on this PC
            $viewer = Run { docker run -d --rm -e DOTNET_DASHBOARD_UNSECURED_ALLOW_ANONYMOUS=true -p '127.0.0.1::18888' -p '127.0.0.1::18889' mcr.microsoft.com/dotnet/aspire-dashboard:13 } | Select-Object -Last 1
            [IO.File]::WriteAllText("$state/dashboard", $viewer)
            $page, $endpoint = 18888, 18889 | ForEach-Object { 'http://127.0.0.1:' + ((Run { docker port $viewer "$_/tcp" }) -replace '^.*:', '') }
            $telemetry = "--OTEL_EXPORTER_OTLP_ENDPOINT $endpoint"
        }
        # cmd writes the log: with Start-Process -Redirect, the API would keep this script's output open and whoever reads it would wait forever
        $command = "/c dotnet Project.Api.dll --environment Development --urls http://127.0.0.1:0 --SignInAttemptsPerMinute 1000 --Logging:LogLevel:Microsoft.EntityFrameworkCore.Database.Command Information $jwt $telemetry --ConnectionStrings:Default $connection > ..\api.log 2>&1"
        $process = Start-Process cmd $command -WorkingDirectory "$state/app" -WindowStyle Hidden -PassThru
        [IO.File]::WriteAllText("$state/process", "$($process.Id)|$($process.StartTime.Ticks)")
        for ($i = 0; $i -lt 120 -and -not $url; $i++) {
            if ($process.HasExited) { throw "The API stopped:`n$(Read-Log)" }
            Start-Sleep -Milliseconds 250
            $url = [regex]::Match((Read-Log), 'Now listening on: (\S+)').Groups[1].Value
        }
        [IO.File]::WriteAllText("$state/url", $url.Replace('127.0.0.1', 'localhost'))   # on localhost the sign-in cookie works without HTTPS

        foreach ($name in 'user', 'admin') {
            $json = "{""username"":""$name"",""password"":""$password""}"
            Send $name POST api/users/register $json | Out-Null
            if ($name -eq 'admin') { Run { docker exec $container psql -qU postgres -c "UPDATE users.users SET role = 'Admin' WHERE username = 'admin'" } | Out-Null }
            $answer = Send $name POST api/users/login $json
            if ("$answer" -notmatch '^HTTP/\S+ 204') { throw "Could not sign in as ${name}:`n$($answer -join "`n")" }
        }
        "Running at $(Read-State 'url') with the accounts user and admin (password: $password). Log: $log"
        if ($page) { "Traces and logs, a few seconds after each request: $page" }
    }
    'send' {
        if ($Path -match '^[A-Za-z]:') { throw 'Git Bash changed the path. Write it without the first slash: api/users/me' }
        if ($Account -notin 'user', 'admin', 'nobody') { throw 'Say who sends it: user, admin or nobody.' }
        $before = (Read-Log).Length
        Send $Account $Method $Path $Body
        $exit = $LASTEXITCODE
        Start-Sleep -Milliseconds 200   # the log is written a moment later
        "`n--- logged"
        ((Read-Log).Substring($before) -split '(?m)^(?=\w{4}: )' | Where-Object { $_ -notmatch 'outbox_messages\s+WHERE processed_at IS NULL' }) -join ''   # without the worker's look for events, every second
        exit $exit
    }
    'sql' { docker exec (Read-State 'container') psql -U postgres -c $Account; exit $LASTEXITCODE }
    'stop' { Stop-All }
}
