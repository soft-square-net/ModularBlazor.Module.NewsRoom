# Helpers of the walkthrough demo: API calls as any demo account (DEVELOPMENT ONLY). Run through demo.ps1.
if (-not $env:DEMO_REPOS) { throw 'Run this through demo.ps1.' }
. (Join-Path $PSScriptRoot 'lib.ps1')
$root = $env:DEMO_REPOS
$dev = Get-Content (Join-Path $root 'Platform\src\WebApi\Identity\WebApi.Identity.Server\appsettings.Development.json') -Raw | ConvertFrom-Json
$extraPw = $env:DEMO_PASSWORD
$statePath = Join-Path $PSScriptRoot 'state.json'
$S = if (Test-Path $statePath) { Get-Content $statePath -Raw -Encoding UTF8 | ConvertFrom-Json } else { $null }
$script:tokens = @{}
function Token([string] $who, [string] $tenant = 'acme') {
    $k = "$who/$tenant"
    if (-not $script:tokens[$k]) {
        if ($who -eq 'platform') {
            $u = $dev.Identity.Seed.Users | Where-Object Email -eq 'admin@modular.local'
            $script:tokens[$k] = Get-UserToken $u.Email $u.Password $null
        }
        else {
            $email = if ($who -eq 'admin') { 'acme-admin@modular.local' } else { "$who@modular.local" }
            $u = $dev.Identity.Seed.Users | Where-Object Email -eq $email
            $pw = if ($u) { $u.Password } else { $extraPw }
            $script:tokens[$k] = Get-UserToken $email $pw $tenant
        }
    }
    $script:tokens[$k]
}
function Api([string] $method, [string] $path, $body = $null, [string] $as = 'admin', [string] $tenant = 'acme') {
    $t = Token $as $tenant
    Send $method ($Gateway + "api/$path") $body -token $t -tenant $tenant -AllowFailure
}
function Show($r, [int] $max = 300) { $x = "$($r.Status) $($r.Text)"; if ($x.Length -gt $max) { $x.Substring(0, $max) } else { $x } }
function J($r, [int] $depth = 12) { $r.Json | ConvertTo-Json -Depth $depth }
