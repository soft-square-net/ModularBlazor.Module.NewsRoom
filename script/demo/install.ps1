# Installs the modules the way a deployment would: server parts zipped and uploaded through the host's module admin API
# (platform administrator), settings saved, activated; then the client parts through the client-modules admin API.
param([switch] $ClientsOnly)
. (Join-Path $PSScriptRoot 'common.ps1')
$token = Wait-Until { Token platform } 'the platform admin'
$data = Join-Path $PSScriptRoot '.data'
$zips = Join-Path $data 'zips'
New-Item -ItemType Directory -Force $zips, (Join-Path $data 'blobs') | Out-Null
Add-Type -AssemblyName System.IO.Compression.FileSystem
$gw = $Gateway.TrimEnd('/')
$settings = @{
    content         = @{ 'Content:ApiBaseUrl' = $gw; 'Content:Newsroom:WorkflowOwnsAssignment' = 'true'; 'Content:Newsroom:ReviewHandoverGrace' = '00:00:30'
        # A content lock ends after 30 minutes without activity by default. Longer here, so the seeded one lasts a demo.
        'Content:Locks:Timeout' = '08:00:00'
        # Public lists and renders: Content's own service client (id and secret are host settings, AppHost.cs).
        'Content:Render:ServiceAuthority' = $Identity }
    newsroom        = @{ 'NewsRoom:ApiBaseUrl' = $gw }
    storage         = @{ 'Storage:Local:Root' = (Join-Path $data 'blobs') }
    contentdesigner = @{
        'ContentDesigner:ApiBaseUrl' = $gw; 'ContentDesigner:SiteBaseUrl' = "http://{tenant}.localhost:$env:DEMO_GATEWAY_PORT"
        'ContentDesigner:AssetUrlTemplate' = '/api/storage/public/{tenant}/{id}'
        # The module's own client id and secret are host settings (AppHost.cs), not saved here.
        'ContentDesigner:ServiceAuthority' = $Identity
    }
    site            = @{ 'Site:ApiBaseUrl' = $gw }
    elsa            = @{
        'Elsa:IdentityAuthority' = $Identity; 'Elsa:PlatformApiBaseUrl' = $gw
        'Elsa:Newsroom:ContentRole' = 'writer'; 'Elsa:Newsroom:ReviewerRole' = 'editor'; 'Elsa:Newsroom:RecheckInterval' = '00:01:00'
        'Elsa:Newsroom:ManagerDelay' = '00:00:05'; 'Elsa:Newsroom:ReviewerDelay' = '00:00:05'
    }
}
function Upload([string] $url, [string] $file) {
    $answer = @(& curl.exe -s -w "`n%{http_code}" -H "Authorization: Bearer $token" -F "package=@$file" $url)
    [pscustomobject]@{ Status = $answer[-1]; Text = ($answer[0..($answer.Count - 2)] -join "`n") }
}
$server = [ordered]@{ organization = 'Organization'; shifts = 'Shifts'; dynamicfields = 'DynamicFields'; content = 'Content'; newsroom = 'NewsRoom'
    storage = 'Storage'; contentdesigner = 'ContentDesigner'; site = 'Site'; elsa = 'Elsa'; keywords = 'Keywords'; impersonation = 'Impersonation'; taxonomies = 'Taxonomies' }
if (-not $ClientsOnly) {
    foreach ($id in $server.Keys) {
        $name = $server[$id]
        $project = if ($id -eq 'elsa') { 'WebApi.Modules.Elsa.Infrastructure' } else { "WebApi.Modules.$name.Web" }
        $out = Join-Path $root "Module.$name\src\$project\bin\Debug\net10.0"
        $zip = Join-Path $zips "$id.zip"
        if (Test-Path $zip) { Remove-Item $zip }
        [System.IO.Compression.ZipFile]::CreateFromDirectory($out, $zip)
        $a = Upload "$($Gateway)api/admin/modules/" $zip
        Write-Host "$id upload -> $($a.Status) $(if ($a.Status -ne '201') { $a.Text })"
        Remove-Item $zip
        if ($settings[$id]) {
            $mine = (Send GET "$($Gateway)api/admin/modules/" -token $token).Json | Where-Object id -eq $id
            $merged = @{}
            if ($mine.settings) { $mine.settings.PSObject.Properties | ForEach-Object { $merged[$_.Name] = $_.Value } }
            foreach ($k in $settings[$id].Keys) { $merged[$k] = $settings[$id][$k] }
            $r = Send PUT "$($Gateway)api/admin/modules/$id/settings" $merged -token $token -AllowFailure
            Write-Host "$id settings -> $($r.Status) $(if ($r.Status -ge 300) { $r.Text })"
        }
        $r = Send POST "$($Gateway)api/admin/modules/$id/activate" -token $token -AllowFailure
        Write-Host "$id activate -> $($r.Status) $(if ($r.Status -ge 300) { $r.Text })"
    }
}
# Client parts, API clients before the UIs that depend on them.
$pending = @()
foreach ($m in 'Organization', 'Shifts', 'DynamicFields', 'Content', 'NewsRoom', 'Storage', 'ContentDesigner', 'Keywords', 'Impersonation', 'Taxonomies') {
    $parts = @("WebApi.Modules.$m.Client", "Module.$m"); if ($m -eq 'Storage') { $parts += 'Module.Storage.Shares' }
    foreach ($p in $parts) { $pending += "$m|$p" }
}
for ($pass = 1; $pass -le 3 -and $pending.Count; $pass++) {
    $next = @()
    foreach ($c in $pending) {
        $m, $p = $c.Split('|')
        $bin = Join-Path $root "Module.$m\src\$p\bin\Debug\net10.0"
        $file = Join-Path $bin "soft.square.net.$p.dll"
        if ($p -eq 'Module.ContentDesigner') {
            # The CD UI has a private Rendering assembly: upload both in one zip.
            $stage = Join-Path $zips 'cdui'; New-Item -ItemType Directory -Force $stage | Out-Null
            Copy-Item $file, (Join-Path $bin 'soft.square.net.ContentDesigner.Rendering.dll') $stage -Force
            $file = Join-Path $zips 'cdui.zip'; if (Test-Path $file) { Remove-Item $file }
            [System.IO.Compression.ZipFile]::CreateFromDirectory($stage, $file)
        }
        $a = Upload "$($Gateway)api/client-modules/uploads" $file
        if ($a.Status -ne '201') { Write-Host "$p upload -> $($a.Status) $($a.Text)"; continue }
        $u = $a.Text | ConvertFrom-Json
        $r = Send POST "$($Gateway)api/client-modules/uploads/$($u.token)/install" @{ activate = $true } -token $token -AllowFailure
        Write-Host "$p -> $($u.id) $($u.version) install $($r.Status) $(if ($r.Status -ge 300) { $r.Text }) $(if ($u.warnings) { 'warnings: ' + ($u.warnings -join ' | ') })"
        if ($r.Status -eq 409) { $next += $c }
    }
    $pending = $next
}
