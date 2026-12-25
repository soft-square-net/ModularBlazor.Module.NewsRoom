# NewsRoom walkthrough demo (DEVELOPMENT ONLY, local machine only).
#   demo.ps1 start          start the platform; on the first run also build, install the modules and seed the demo data
#   demo.ps1 shift          run on the day of a demo: puts the team on duty again (a shift lasts at most 24 hours)
#   demo.ps1 shift-scenarios  adds shift testing cases on the Economy and Sport desks: handed over, running, closing, planned
#   demo.ps1 unlock         the tenant admin force-unlocks the seeded locked content, with a reason
#   demo.ps1 switch-off     turn Content's workflow switch off for acme (switch-on turns it on again)
#   demo.ps1 stop           stop the platform and remove its containers (the data stays)
#   demo.ps1 reset -Force   stop and DELETE the demo data, so that the next start seeds from nothing
# -ReposRoot: the folder that holds Platform and the Module.* repositories side by side. By default it is the folder
# that holds this repository; the script remembers the one you pass.
param(
    [ValidateSet('start', 'shift', 'shift-scenarios', 'unlock', 'switch-on', 'switch-off', 'stop', 'reset')] [string] $Command = 'start',
    [string] $ReposRoot,
    [switch] $Force
)
$ErrorActionPreference = 'Stop'
$demo = $PSScriptRoot
$data = Join-Path $demo '.data'
$pidFile = Join-Path $demo 'apphost.pid'
$statePath = Join-Path $demo 'state.json'
$linksFile = Join-Path $demo 'demo-links.html'
$rootFile = Join-Path $data 'repos-root.txt'
$secretsFile = Join-Path $data 'secrets.json'
# Its own volume: data of the older NewsRoom-only demo (newsroomdemo-data) cannot be upgraded to this one.
$volume = 'newsroomdemo-full-data'
$modules = 'Organization', 'Shifts', 'DynamicFields', 'Content', 'NewsRoom', 'Storage', 'ContentDesigner', 'Keywords', 'Impersonation', 'Taxonomies'

function Step([string] $text) { Write-Host "`n== $text" -ForegroundColor Cyan }
function Get-AppHost {
    if (-not (Test-Path $pidFile)) { return $null }
    $p = Get-Process -Id ([int](Get-Content $pidFile)) -ErrorAction SilentlyContinue
    if ($p -and $p.ProcessName -eq 'dotnet') { return $p }
    return $null
}
function Stop-Demo {
    $p = Get-AppHost
    if ($p) { & taskkill.exe /PID $p.Id /T /F | Out-Null; Start-Sleep -Seconds 15 }
    if (Test-Path $pidFile) { Remove-Item $pidFile }
    # Only this app host's own network (its name ends in the demo project's name) and the containers on it.
    foreach ($network in @(docker network ls --format '{{.Name}}' | Where-Object { $_ -like 'aspire-session-network-*-newsroomdemo' })) {
        $containers = @(docker ps -aq --filter "network=$network")
        if ($containers.Count) { docker rm -f $containers | Out-Null }
        docker network rm $network | Out-Null
    }
}
# Where the repositories are, and the ports the platform's web client is set up for (so that nothing in Platform has to
# be edited): the identity and API ports come from its appsettings.json, the client runs ten ports below the API.
function Set-DemoEnvironment {
    $root = $ReposRoot
    if (-not $root -and (Test-Path $rootFile)) { $root = (Get-Content $rootFile -Raw).Trim() }
    if (-not $root) { $root = Join-Path $demo '..\..\..' }
    $root = (Resolve-Path $root).Path
    $needed = @('Platform\src\WebApi\WebApi\WebApi.csproj', 'Module.NewsRoom\docs\proposal.default.json',
        'Module.Site\src\WebApi.Modules.Site.Web', 'Module.Elsa\src\WebApi.Modules.Elsa.Infrastructure', 'Module.Elsa\studio\ElsaStudio.Host')
    $needed += $modules | ForEach-Object { "Module.$_\src\WebApi.Modules.$_.Web" }
    $missing = @($needed | Where-Object { -not (Test-Path (Join-Path $root $_)) })
    if ($missing.Count) {
        throw "Not found under $root :`n  $($missing -join "`n  ")`nClone or update (git pull) those repositories, or pass -ReposRoot."
    }
    $settings = Get-Content (Join-Path $root 'Platform\src\apps\blazor\ModularBlazor.BlzWebClient\wwwroot\appsettings.json') -Raw | ConvertFrom-Json
    $env:DEMO_REPOS = $root
    $env:DEMO_IDENTITY_PORT = ([Uri]$settings.Oidc.Authority).Port
    $env:DEMO_GATEWAY_PORT = ([Uri]$settings.WebApi.BaseUrl).Port
    $env:DEMO_CLIENT_PORT = ([int]$env:DEMO_GATEWAY_PORT) - 10
    New-Item -ItemType Directory -Force $data | Out-Null
    Set-Content $rootFile $root
    # Passwords are made on this machine on the first start and are never part of the repository.
    $random = { [Guid]::NewGuid().ToString('N').Substring(0, 10) }
    $secrets = if (Test-Path $secretsFile) { Get-Content $secretsFile -Raw | ConvertFrom-Json } else { [pscustomobject]@{ password = "Demo-$(& $random)-1a" } }
    # One secret per service client. A file made by an older demo gets the ones it does not have yet.
    $added = $false
    foreach ($name in 'elsaSecret', 'organizationSecret', 'shiftsSecret', 'contentDesignerSecret', 'impersonationSecret', 'contentRenderSecret') {
        if (-not $secrets.$name) {
            $secrets | Add-Member -NotePropertyName $name -NotePropertyValue "svc-$([Guid]::NewGuid().ToString('N'))" -Force
            $added = $true
        }
    }
    if ($added) { $secrets | ConvertTo-Json | Set-Content $secretsFile }
    $env:DEMO_PASSWORD = $secrets.password
    $env:DEMO_ELSA_SECRET = $secrets.elsaSecret
    $env:DEMO_ORGANIZATION_SECRET = $secrets.organizationSecret
    $env:DEMO_SHIFTS_SECRET = $secrets.shiftsSecret
    $env:DEMO_CONTENTDESIGNER_SECRET = $secrets.contentDesignerSecret
    $env:DEMO_IMPERSONATION_SECRET = $secrets.impersonationSecret
    $env:DEMO_CONTENTRENDER_SECRET = $secrets.contentRenderSecret
    $env:DEMO_STUDIO_DIR = Join-Path $data 'studio\wwwroot'
}
# Elsa Studio is not part of the module's package: a deployment publishes it and serves it under /studio/elsa/.
function Publish-Studio {
    $settingsFile = Join-Path $env:DEMO_STUDIO_DIR 'appsettings.json'
    if (-not (Test-Path (Join-Path $env:DEMO_STUDIO_DIR 'index.html'))) {
        Write-Host 'publishing Elsa Studio'
        dotnet publish (Join-Path $env:DEMO_REPOS 'Module.Elsa\studio\ElsaStudio.Host') -c Release -o (Join-Path $data 'studio') -v q -nologo -clp:ErrorsOnly
        if ($LASTEXITCODE) { throw 'Publishing Elsa Studio failed.' }
    }
    # Studio signs in at the identity service; follow the port the platform's client is set up for.
    $studio = Get-Content $settingsFile -Raw -Encoding UTF8 | ConvertFrom-Json
    $authority = "http://localhost:$env:DEMO_IDENTITY_PORT/"
    if ($studio.Authentication.OpenIdConnect.Authority -ne $authority) {
        $studio.Authentication.OpenIdConnect.Authority = $authority
        $studio | ConvertTo-Json -Depth 10 | Set-Content $settingsFile -Encoding UTF8
        Remove-Item "$settingsFile.br", "$settingsFile.gz" -ErrorAction SilentlyContinue
    }
}
function Build-Modules {
    $projects = @()
    foreach ($m in $modules) {
        $parts = @("WebApi.Modules.$m.Web", "WebApi.Modules.$m.Client", "Module.$m")
        if ($m -eq 'Storage') { $parts += 'Module.Storage.Shares' }
        foreach ($part in $parts) { $projects += "Module.$m\src\$part" }
    }
    $projects += 'Module.Site\src\WebApi.Modules.Site.Web', 'Module.Elsa\src\WebApi.Modules.Elsa.Infrastructure'
    foreach ($project in $projects) {
        Write-Host "building $(Split-Path $project -Leaf)"
        dotnet build (Join-Path $env:DEMO_REPOS $project) -c Debug -v q -nologo -clp:ErrorsOnly
        if ($LASTEXITCODE) { throw "Building $project failed." }
    }
}
function Write-Links {
    $state = Get-Content $statePath -Raw -Encoding UTF8 | ConvertFrom-Json
    $app = "http://localhost:$env:DEMO_CLIENT_PORT"
    $site = "http://acme.localhost:$env:DEMO_GATEWAY_PORT"
    $encode = { param($v) [System.Net.WebUtility]::HtmlEncode([string]$v) }
    $rows = foreach ($s in $state.publicStories) {
        "<li><a href='$site/news/$($s.slug)'>$(& $encode $s.title)</a> &nbsp;|&nbsp; <a href='$site/news/$($s.slug)?lang=ar' dir='rtl'>$(& $encode $s.titleAr)</a></li>"
    }
    $work = foreach ($w in $state.projects) {
        "<li>$(& $encode $w.title) <small>($($w.key))</small>: <a href='$app/newsroom/projects/$($w.projectId)'>project</a>, <a href='$app/contents/posts/$($w.postId)'>post</a>, <a href='$site/story/$($w.publicId)'>public page</a> <small>(works once published)</small></li>"
    }
    $runRows = foreach ($w in $state.runs) {
        "<li><b>$(& $encode $w.key)</b>: $(& $encode $w.title): <a href='$app/newsroom/projects/$($w.projectId)'>project</a>, <a href='$app/contents/posts/$($w.postId)'>post</a></li>"
    }
    $studio = "http://localhost:$env:DEMO_GATEWAY_PORT/studio/elsa/workflows"
    $html = @"
<!doctype html><html><head><meta charset="utf-8"><title>Akhbar Al-Mahrousa demo</title>
<style>body{font:17px/1.6 system-ui,Segoe UI,sans-serif;max-width:860px;margin:40px auto;padding:0 20px}h2{margin-top:32px}</style></head><body>
<h1>Akhbar Al-Mahrousa: demo links</h1>
<h2>Newsroom application</h2><p><a href="$app/login">$app/login</a> (organisation: <b>acme</b>)</p>
<h2>Public website (no sign-in)</h2><ul>$($rows -join "`n")</ul>
<h2>Newsroom work in progress (sign in first)</h2><ul>$($work -join "`n")</ul>
<h2>Workflow runs with decisions (sign in first)</h2><ul>$($runRows -join "`n")</ul>
<h2>Every module (sign in as acme-admin, then use Act as to become anyone)</h2><ul>
<li><a href="$app/impersonation">Act as</a> a member, <a href="$app/impersonation/sessions">sessions</a> and the <a href="$app/impersonation/audit">audit log</a></li>
<li><a href="$app/newsroom/queue">NewsRoom: moderation queue</a>, <a href="$app/newsroom/projects">projects</a>, <a href="$app/my-work">My work</a></li>
<li><a href="$app/organization">Organization</a> and <a href="$app/shifts">Shifts</a></li>
<li><a href="$app/files">Files (Storage file explorer)</a></li>
<li><a href="$app/keywords">Keywords</a></li>
<li><a href="$app/contents">Contents</a></li>
<li>ContentDesigner studio: <a href="$app/contentdesigner/studio/$($state.publicStories[0].postId)">$(& $encode $state.publicStories[0].title)</a></li>
</ul>
<h2>Workflows</h2><ul>
<li><a href="$app/my-work">My work</a>: the open decision tasks of whoever is signed in</li>
<li><a href="$app/newsroom/admin/workflows">Post workflows</a>: what each press can choose at approval</li>
<li>Elsa Studio: <a href="$studio/definitions?tenant=acme&amp;culture=en">definitions</a>, <a href="$studio/instances?tenant=acme&amp;culture=en">runs</a> &nbsp;|&nbsp; in Arabic (right to left): <a href="$studio/definitions?tenant=acme&amp;culture=ar">definitions</a>, <a href="$studio/instances?tenant=acme&amp;culture=ar">runs</a></li>
</ul>
</body></html>
"@
    Set-Content -Path $linksFile -Value $html -Encoding UTF8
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

if ($Command -eq 'stop') { Stop-Demo; Write-Host 'The demo is stopped. Its data is kept.'; return }
if ($Command -eq 'reset') {
    if (-not $Force) { throw "reset deletes the demo data (Docker volume $volume). Run: demo.ps1 reset -Force" }
    Stop-Demo
    if (@(docker volume ls --format '{{.Name}}') -contains $volume) { docker volume rm $volume | Out-Null }
    $keepRoot = if (Test-Path $rootFile) { (Get-Content $rootFile -Raw).Trim() }
    foreach ($path in $data, $statePath, $linksFile) { if (Test-Path $path) { Remove-Item $path -Recurse -Force } }
    if ($keepRoot) { New-Item -ItemType Directory -Force $data | Out-Null; Set-Content $rootFile $keepRoot }
    Write-Host 'The demo data is deleted. demo.ps1 start seeds it again.'
    return
}
Set-DemoEnvironment
if ($Command -in 'shift', 'shift-scenarios', 'unlock', 'switch-on', 'switch-off') {
    if (-not (Get-AppHost)) { throw 'The demo is not running: demo.ps1 start' }
    if ($Command -eq 'shift') { & (Join-Path $demo 'shift.ps1'); return }
    if ($Command -eq 'shift-scenarios') { & (Join-Path $demo 'shift-scenarios.ps1'); return }
    . (Join-Path $demo 'common.ps1')
    if ($Command -eq 'unlock') {
        if (-not $S.locked) { throw 'The demo has no locked content: is it seeded?' }
        $r = Api POST "content/contents/$($S.locked.contentId)/lock/force" @{ reason = 'Demo: the tenant admin takes the lock off' }
    }
    else { $r = Api PUT 'content/workflow-settings' @{ commandsOnly = ($Command -eq 'switch-on') } }
    if ($r.Status -ge 300) { throw "$Command failed: $(Show $r 600)" }
    Write-Host "$Command -> $(Show $r 600)"
    return
}

Step 'Checks'
Write-Host "Repositories: $env:DEMO_REPOS"
docker info --format '{{.ServerVersion}}' | Out-Null
if ($LASTEXITCODE) { throw 'Docker is not running. Start Docker Desktop, then run this again.' }
$state = if (Test-Path $statePath) { Get-Content $statePath -Raw -Encoding UTF8 | ConvertFrom-Json } else { $null }
if (-not (Get-AppHost)) {
    foreach ($port in $env:DEMO_IDENTITY_PORT, $env:DEMO_CLIENT_PORT, $env:DEMO_GATEWAY_PORT, ([int]$env:DEMO_GATEWAY_PORT + 1)) {
        if (Get-NetTCPConnection -State Listen -LocalPort $port -ErrorAction SilentlyContinue) {
            throw "Port $port is in use. Stop whatever uses it (another playground?), then run this again."
        }
    }
    Step 'Building (several minutes the first time)'
    dotnet build (Join-Path $demo 'newsroomdemo.csproj') -c Debug -v q -nologo -clp:ErrorsOnly
    if ($LASTEXITCODE) { throw 'The build failed.' }
    if (-not $state) { Build-Modules }
    Publish-Studio
    Step 'Starting the platform'
    $p = Start-Process dotnet -ArgumentList 'run', '--project', "`"$(Join-Path $demo 'newsroomdemo.csproj')`"", '--no-build', '--launch-profile', 'dev' `
        -WorkingDirectory $demo -RedirectStandardOutput (Join-Path $demo 'apphost.log') -RedirectStandardError (Join-Path $demo 'apphost.err.log') -WindowStyle Hidden -PassThru
    Set-Content $pidFile $p.Id
}
Write-Host 'Waiting for the platform to answer...'
$deadline = (Get-Date).AddMinutes(8)
$ready = $false
while (-not $ready -and (Get-Date) -lt $deadline) {
    if (-not (Get-AppHost)) { throw "The platform stopped. See $demo\apphost.log and apphost.err.log." }
    try {
        $ready = $true
        foreach ($url in "http://localhost:$env:DEMO_IDENTITY_PORT/health", "http://localhost:$env:DEMO_GATEWAY_PORT/health", "http://localhost:$env:DEMO_CLIENT_PORT/") {
            Invoke-WebRequest $url -UseBasicParsing -TimeoutSec 5 | Out-Null
        }
    }
    catch { $ready = $false; Start-Sleep -Seconds 3 }
}
if (-not $ready) { throw "The platform did not answer in 8 minutes. See $demo\apphost.log." }

if (-not $state) {
    $marker = Join-Path $data 'setup-started'
    if (Test-Path $marker) { throw 'An earlier setup stopped half way. Run: demo.ps1 reset -Force, then demo.ps1 start' }
    Set-Content $marker (Get-Date -Format o)
    Step 'Installing the modules'
    & (Join-Path $demo 'install.ps1')
    Step 'Seeding the demo data (about five minutes)'
    & (Join-Path $demo 'seed.ps1')
}
elseif (-not $state.seeded) { throw 'An earlier seed stopped half way. Run: demo.ps1 reset -Force, then demo.ps1 start' }
else {
    Step 'The demo data is already there'
    # Data seeded before the connectors had clients of their own lacks ContentDesigner's grants.
    & (Join-Path $demo 'service-grants.ps1')
    & (Join-Path $demo 'shift.ps1')
}
Write-Links
Step 'Ready'
Write-Host "Links page : $linksFile"
Write-Host "Application: http://localhost:$env:DEMO_CLIENT_PORT/login   (organisation: acme)"
Write-Host 'Demo accounts (made for this machine; use them nowhere else):'
Show-Accounts
