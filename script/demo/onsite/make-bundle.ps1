# Makes the on-site demo bundle (DEVELOPMENT ONLY): a folder that runs the whole NewsRoom demo on a laptop with Docker
# and no network. Run it on the build machine, with the network, the repositories and the .NET SDK:
#   make-bundle.ps1 [-Out <folder>] [-ReposRoot <folder>]
# It publishes the hosts, builds their images, starts them with Docker Compose, installs the modules and seeds the demo
# data (install.ps1, seed.ps1), then saves the images and a snapshot of the data into the folder. On site, onsite.ps1
# in that folder starts it (README.md). The Aspire demo (demo.ps1) must be stopped: both use the same ports.
param(
    [string] $Out,
    [string] $ReposRoot,
    # Keep the images and module builds of an earlier run (after a failure later on): skips publishing and building.
    [switch] $Reuse
)
$ErrorActionPreference = 'Stop'
$onsite = $PSScriptRoot
$demo = Split-Path $onsite -Parent
if (-not $Out) { $Out = Join-Path $demo '.data\onsite-bundle' }
if (-not $ReposRoot) { $ReposRoot = Join-Path $demo '..\..\..' }
$ReposRoot = (Resolve-Path $ReposRoot).Path
$work = Join-Path $demo '.data\onsite-work'
$project = 'newsroom-onsite'
function Step([string] $text) { Write-Host "`n== $text" -ForegroundColor Cyan }
function Run([string] $what) {
    # Runs the native command line in $args and stops on failure. Windows PowerShell turns a native command's stderr
    # (Docker's progress and warnings) into errors, so only the exit code counts here.
    $ErrorActionPreference = 'Continue'
    & $args[0] $args[1..($args.Count - 1)]
    if ($LASTEXITCODE) { throw "$what failed (exit $LASTEXITCODE)." }
}

Step 'Checks'
docker info --format '{{.ServerVersion}}' | Out-Null
if ($LASTEXITCODE) { throw 'Docker is not running.' }
foreach ($port in 5070, 5080, 5081, 5090) {
    if (Get-NetTCPConnection -State Listen -LocalPort $port -ErrorAction SilentlyContinue) {
        throw "Port $port is in use. Stop the Aspire demo (demo.ps1 stop) or whatever uses it, then run this again."
    }
}
if (Test-Path $Out) { throw "$Out already exists. Delete it or pass another -Out." }
foreach ($dir in $work, $Out) { if (Test-Path $dir) { Remove-Item $dir -Recurse -Force }; New-Item -ItemType Directory -Force $dir | Out-Null }

# The ports the platform's web client is built for; the bundle uses them as they are.
$env:DEMO_REPOS = $ReposRoot
$env:DEMO_IDENTITY_PORT = '5090'; $env:DEMO_GATEWAY_PORT = '5080'; $env:DEMO_CLIENT_PORT = '5070'
$env:DEMO_BLOB_ROOT = '/data/blobs'

# Passwords and service secrets of this bundle only, made now. They stay in the bundle's .env.
$random = { [Guid]::NewGuid().ToString('N') }
$secrets = [ordered]@{
    PG_PASSWORD = & $random; RABBIT_PASSWORD = & $random; DEMO_PASSWORD = "Demo-$((& $random).Substring(0, 10))-1a"
    DEMO_ELSA_SECRET = "svc-$(& $random)"; DEMO_ORGANIZATION_SECRET = "svc-$(& $random)"; DEMO_SHIFTS_SECRET = "svc-$(& $random)"
    DEMO_CONTENTDESIGNER_SECRET = "svc-$(& $random)"; DEMO_IMPERSONATION_SECRET = "svc-$(& $random)"
}
foreach ($k in $secrets.Keys) { Set-Item "env:$k" $secrets[$k] }
Copy-Item (Join-Path $onsite 'compose.yaml') $Out
Copy-Item (Join-Path $onsite 'initdb') $Out -Recurse
Set-Content (Join-Path $Out '.env') ($secrets.Keys | ForEach-Object { "$_=$($secrets[$_])" }) -Encoding ASCII

if (-not $Reuse) {
    Step 'Publishing the hosts'
    $pub = Join-Path $work 'publish'
    $hosts = [ordered]@{
        identity = @{ Project = 'Platform\src\WebApi\Identity\WebApi.Identity.Server\WebApi.Identity.Server.csproj' }
        core     = @{ Project = 'Platform\src\WebApi\WebApi\WebApi.csproj' }
        client   = @{ Project = 'Platform\src\apps\blazor\ModularBlazor.BlzWebClient\ModularBlazor.BlzWebClient.csproj' }
        studio   = @{ Project = 'Module.Elsa\studio\ElsaStudio.Host' }
        gateway  = @{ Project = (Join-Path $onsite 'gateway\Gateway.csproj') }
    }
    foreach ($name in $hosts.Keys) {
        $path = $hosts[$name].Project
        if (-not [IO.Path]::IsPathRooted($path)) { $path = Join-Path $ReposRoot $path }
        Write-Host "publishing $name"
        Run "Publishing $name" dotnet publish $path -c Release -o (Join-Path $pub $name) -v q -nologo '-clp:ErrorsOnly'
    }
    # The gateway serves the two static apps: the Blazor client and Elsa Studio (signing in at the identity service's port).
    $apps = Join-Path $pub 'gateway\apps'
    New-Item -ItemType Directory -Force $apps | Out-Null
    Copy-Item (Join-Path $pub 'client\wwwroot') (Join-Path $apps 'client') -Recurse
    Copy-Item (Join-Path $pub 'studio\wwwroot') (Join-Path $apps 'studio') -Recurse
    $studioSettings = Join-Path $apps 'studio\appsettings.json'
    $studio = Get-Content $studioSettings -Raw -Encoding UTF8 | ConvertFrom-Json
    $studio.Authentication.OpenIdConnect.Authority = "http://localhost:$env:DEMO_IDENTITY_PORT/"
    $studio | ConvertTo-Json -Depth 10 | Set-Content $studioSettings -Encoding UTF8
    Remove-Item "$studioSettings.br", "$studioSettings.gz" -ErrorAction SilentlyContinue

    Step 'Building the images'
    $entry = @{ identity = 'soft.square.net.WebApi.Identity.Server.dll'; core = 'soft.square.net.WebApi.dll'; gateway = 'Gateway.dll' }
    foreach ($name in $entry.Keys) {
        $dll = Join-Path $pub "$name\$($entry[$name])"
        if (-not (Test-Path $dll)) {
            $found = @(Get-ChildItem (Join-Path $pub $name) -Filter '*.runtimeconfig.json' | ForEach-Object { $_.Name -replace '\.runtimeconfig\.json$', '.dll' })
            throw "$dll not found. Entry assemblies there: $($found -join ', ')"
        }
        Run "Building the $name image" docker build -q -f (Join-Path $onsite 'Dockerfile') -t "$project/${name}:latest" --build-arg "DLL=$($entry[$name])" (Join-Path $pub $name)
    }

    Step 'Building the modules'
    $modules = 'Organization', 'Shifts', 'DynamicFields', 'Content', 'NewsRoom', 'Storage', 'ContentDesigner', 'Keywords', 'Impersonation'
    $projects = foreach ($m in $modules) {
        foreach ($part in @("WebApi.Modules.$m.Web", "WebApi.Modules.$m.Client", "Module.$m") + $(if ($m -eq 'Storage') { 'Module.Storage.Shares' })) { "Module.$m\src\$part" }
    }
    $projects += 'Module.Site\src\WebApi.Modules.Site.Web', 'Module.Elsa\src\WebApi.Modules.Elsa.Infrastructure'
    foreach ($p in $projects) {
        Write-Host "building $(Split-Path $p -Leaf)"
        Run "Building $p" dotnet build (Join-Path $ReposRoot $p) -c Debug -v q -nologo '-clp:ErrorsOnly'
    }

}

Step 'Starting the containers (empty)'
Push-Location $Out
try {
    Run 'docker compose down' docker compose -p $project down -v
    Run 'docker compose up' docker compose -p $project up -d --quiet-pull
}
finally { Pop-Location }
Write-Host 'Waiting for the platform to answer...'
$deadline = (Get-Date).AddMinutes(8)
do {
    Start-Sleep -Seconds 3
    $ready = $true
    foreach ($url in 'http://localhost:5090/health', 'http://localhost:5080/health', 'http://localhost:5070/') {
        try { Invoke-WebRequest $url -UseBasicParsing -TimeoutSec 5 | Out-Null } catch { $ready = $false; break }
    }
} until ($ready -or (Get-Date) -gt $deadline)
if (-not $ready) { throw "The platform did not answer in 8 minutes: docker compose -p $project logs" }

# The demo scripts run from a copy in the bundle, so their state (state.json) is the bundle's, not the Aspire demo's.
Step 'Installing the modules and seeding the demo data'
$scripts = Join-Path $Out 'scripts'
New-Item -ItemType Directory -Force $scripts | Out-Null
Get-ChildItem $demo -File | Where-Object { $_.Extension -in '.ps1', '.json' -and $_.Name -notin 'state.json', 'appsettings.json' } |
    Copy-Item -Destination $scripts
& (Join-Path $scripts 'install.ps1')
& (Join-Path $scripts 'seed.ps1')
if (-not (Get-Content (Join-Path $scripts 'state.json') -Raw | ConvertFrom-Json).seeded) { throw 'Seeding did not finish.' }

Step 'Saving the data snapshot and the images'
Push-Location $Out
try { Run 'docker compose stop' docker compose -p $project stop }
finally { Pop-Location }
$snapshot = Join-Path $Out 'snapshot'
New-Item -ItemType Directory -Force $snapshot | Out-Null
foreach ($v in 'pgdata', 'core-data', 'core-home', 'identity-home') {
    Run "Saving volume $v" docker run --rm -v "${project}_${v}:/v:ro" -v "${snapshot}:/b" postgres:18.4 tar czf "/b/$v.tgz" -C /v .
}
Copy-Item (Join-Path $scripts 'state.json') $snapshot
$images = "$project/identity:latest", "$project/core:latest", "$project/gateway:latest", 'postgres:18.4', 'rabbitmq:4.3'
Run 'docker save' docker save -o (Join-Path $Out 'images.tar') @images

# What onsite.ps1 needs on site: the demo accounts' file of the identity service (shift.ps1 signs in with them), the
# links page, and the scripts.
$devJson = 'Platform\src\WebApi\Identity\WebApi.Identity.Server\appsettings.Development.json'
$mirror = Join-Path $scripts "repos\$(Split-Path $devJson -Parent)"
New-Item -ItemType Directory -Force $mirror | Out-Null
Copy-Item (Join-Path $ReposRoot $devJson) $mirror
& (Join-Path $scripts 'links.ps1') -StatePath (Join-Path $scripts 'state.json') -LinksFile (Join-Path $Out 'demo-links.html')
Copy-Item (Join-Path $onsite 'onsite.ps1'), (Join-Path $onsite 'README.md') $Out
Remove-Item (Join-Path $scripts '.data') -Recurse -Force -ErrorAction SilentlyContinue
Remove-Item $work -Recurse -Force

Step 'Done'
$size = (Get-ChildItem $Out -Recurse -File | Measure-Object Length -Sum).Sum / 1GB
Write-Host ("Bundle: {0} ({1:N1} GB). On site: powershell -ExecutionPolicy Bypass -File `"{0}\onsite.ps1`" start" -f $Out, $size)
Write-Host "The demo's containers are stopped; onsite.ps1 start (here or on site) restores the snapshot and starts them."
