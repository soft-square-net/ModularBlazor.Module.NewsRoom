# The NewsRoom demo, on site (DEVELOPMENT ONLY, this laptop, no network needed). Needs Docker Desktop only.
#   onsite.ps1 start          first time: loads the images and the seeded data; then starts the demo and puts the team on duty
#   onsite.ps1 shift          puts the team on duty again (start does it too; a shift lasts at most 24 hours)
#   onsite.ps1 unlock         the tenant admin force-unlocks the seeded locked content, with a reason
#   onsite.ps1 stop           stops the demo (what was done in it is kept)
#   onsite.ps1 reset -Force   throws away what was done in the demo and goes back to the seeded data
#   onsite.ps1 logs           the last lines each service wrote
param(
    [ValidateSet('start', 'shift', 'unlock', 'stop', 'reset', 'logs')] [string] $Command = 'start',
    [switch] $Force
)
$ErrorActionPreference = 'Stop'
$here = $PSScriptRoot
$project = 'newsroom-onsite'
$scripts = Join-Path $here 'scripts'
$volumes = 'pgdata', 'core-data', 'core-home', 'identity-home'
function Step([string] $text) { Write-Host "`n== $text" -ForegroundColor Cyan }
# Windows PowerShell turns a native command's stderr (Docker's progress and warnings) into errors: only exit codes count.
function Compose {
    $ErrorActionPreference = 'Continue'
    Push-Location $here
    try { & docker compose -p $project @args; if ($LASTEXITCODE) { throw "docker compose $($args -join ' ') failed." } }
    finally { Pop-Location }
}
function Test-Volumes { $have = @(docker volume ls -q); @($volumes | Where-Object { "${project}_$_" -notin $have }).Count -eq 0 }
function Restore-Snapshot {
    Step 'Restoring the seeded data'
    Compose create --no-recreate
    $ErrorActionPreference = 'Continue'
    foreach ($v in $volumes) {
        & docker run --rm -v "${project}_${v}:/v" -v "$(Join-Path $here 'snapshot'):/b:ro" postgres:18.4 sh -c "rm -rf /v/* /v/..?* /v/.[!.]* ; tar xzmf /b/$v.tgz -C /v"
        if ($LASTEXITCODE) { throw "Restoring $v failed." }
    }
    # The scripts' record of the seeded data (ids, the shift), as it was when the snapshot was taken.
    Copy-Item (Join-Path $here 'snapshot\state.json') (Join-Path $scripts 'state.json') -Force
}
function Wait-Platform {
    Write-Host 'Waiting for the platform to answer (a minute or two)...'
    $deadline = (Get-Date).AddMinutes(6)
    do {
        Start-Sleep -Seconds 3
        $ready = $true
        foreach ($url in 'http://localhost:5090/health', 'http://localhost:5080/health', 'http://localhost:5070/') {
            try { Invoke-WebRequest $url -UseBasicParsing -TimeoutSec 5 | Out-Null } catch { $ready = $false; break }
        }
    } until ($ready -or (Get-Date) -gt $deadline)
    if (-not $ready) { throw 'The platform did not answer in 6 minutes. See: onsite.ps1 logs' }
}
# The demo scripts (shift.ps1, common.ps1) read the same settings as on the build machine.
function Set-ScriptEnvironment {
    $env:DEMO_REPOS = Join-Path $scripts 'repos'
    $env:DEMO_IDENTITY_PORT = '5090'; $env:DEMO_GATEWAY_PORT = '5080'; $env:DEMO_CLIENT_PORT = '5070'
    foreach ($line in Get-Content (Join-Path $here '.env')) {
        $k, $v = $line -split '=', 2
        if ($k -eq 'DEMO_PASSWORD') { $env:DEMO_PASSWORD = $v }
    }
}
function Show-Accounts {
    $dev = Get-Content (Join-Path $env:DEMO_REPOS 'Platform\src\WebApi\Identity\WebApi.Identity.Server\appsettings.Development.json') -Raw | ConvertFrom-Json
    $list = foreach ($role in 'reporter', 'moderator', 'writer', 'desk', 'editor', 'reviewer', 'manager', 'sportlead', 'member', 'acme-admin') {
        $email = "$role@modular.local"
        $user = $dev.Identity.Seed.Users | Where-Object Email -eq $email
        [pscustomobject]@{ Role = $role; Email = $email; Password = $(if ($user) { $user.Password } else { $env:DEMO_PASSWORD }) }
    }
    $list | Format-Table -AutoSize | Out-Host
}

docker info --format '{{.ServerVersion}}' | Out-Null
if ($LASTEXITCODE) { throw 'Docker is not running. Start Docker Desktop, wait until it says it is running, then run this again.' }

switch ($Command) {
    'stop' { Compose stop; Write-Host 'The demo is stopped. What was done in it is kept.'; return }
    'logs' { Compose logs --tail 40; return }
    'reset' {
        if (-not $Force) { throw 'reset throws away everything done in the demo since it was seeded. Run: onsite.ps1 reset -Force' }
        Compose down -v
        Write-Host 'Back to the seeded data. Starting again.'
    }
}
Set-ScriptEnvironment
if ($Command -in 'start', 'reset') {
    $missing = @("$project/identity:latest", "$project/core:latest", "$project/gateway:latest", 'postgres:18.4', 'rabbitmq:4.3' |
        Where-Object { -not (docker image ls -q $_) })
    if ($missing.Count) {
        Step 'Loading the images (once, a few minutes)'
        $ErrorActionPreference = 'Continue'
        & docker load -i (Join-Path $here 'images.tar')
        if ($LASTEXITCODE) { throw 'Loading the images failed.' }
        $ErrorActionPreference = 'Stop'
    }
    if (-not (Test-Volumes)) { Restore-Snapshot }
    foreach ($port in 5070, 5080, 5090) {
        $owner = Get-NetTCPConnection -State Listen -LocalPort $port -ErrorAction SilentlyContinue | Select-Object -First 1
        if ($owner -and (Get-Process -Id $owner.OwningProcess -ErrorAction SilentlyContinue).ProcessName -notmatch 'com.docker|wslrelay|vpnkit') {
            throw "Port $port is in use by another program. Stop it (the Aspire demo: demo.ps1 stop), then run this again."
        }
    }
    Step 'Starting the demo'
    Compose up -d
    Wait-Platform
}
if ($Command -in 'start', 'reset', 'shift') {
    Step 'The team goes on duty'
    & (Join-Path $scripts 'shift.ps1')
}
if ($Command -eq 'unlock') {
    . (Join-Path $scripts 'common.ps1')
    if (-not $S.locked) { throw 'The demo has no locked content.' }
    $r = Api POST "content/contents/$($S.locked.contentId)/lock/force" @{ reason = 'Demo: the tenant admin takes the lock off' }
    if ($r.Status -ge 300) { throw "unlock failed: $(Show $r 600)" }
    Write-Host "unlock -> $(Show $r 600)"
    return
}
Step 'Ready'
Write-Host "Links page : $(Join-Path $here 'demo-links.html')"
Write-Host 'Application: http://localhost:5070/login   (organisation: acme)'
Write-Host 'Demo accounts (made for this bundle; use them nowhere else):'
Show-Accounts
