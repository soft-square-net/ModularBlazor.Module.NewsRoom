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
# Two shifts of one unit may not overlap: drafts and published ones both hold their time until they are checked out.
function At($value) { if ($value -is [DateTime]) { [DateTimeOffset]$value } else { [DateTimeOffset]::Parse([string]$value, [cultureinfo]::InvariantCulture) } }
function Get-HeldShifts([string] $unit, [DateTimeOffset] $from, [DateTimeOffset] $to) {
    $r = Api GET "shifts/shifts?from=$([Uri]::EscapeDataString($from.ToString('o')))&to=$([Uri]::EscapeDataString($to.ToString('o')))"
    if ($r.Status -ge 300) { throw "Reading the shifts failed: $(Show $r 600)" }
    return @($r.Json | Where-Object { $_.unitId -eq $unit -and -not $_.ended })
}
# The part of [from, to) around now that no shift of the unit holds. Blocker: the shift that holds now, if any; Next: the
# one the time was cut short for. The shifts in -Except are the caller's own, which it checks out first.
function Get-FreeTime([string] $unit, [DateTimeOffset] $from, [DateTimeOffset] $now, [DateTimeOffset] $to, [int[]] $except = @()) {
    $free = [pscustomobject]@{ From = $from; To = $to; Blocker = $null; Next = $null }
    foreach ($s in Get-HeldShifts $unit $from $to) {
        if ($s.id -in $except) { continue }
        $starts = At $s.startsAt; $ends = At $s.endsAt
        if ($starts -le $now -and $ends -gt $now) { $free.Blocker = $s }
        elseif ($ends -le $now) { if ($ends -gt $free.From) { $free.From = $ends } }
        elseif ($starts -lt $free.To) { $free.To = $starts; $free.Next = $s }
    }
    return $free
}
function Show-Shift($s) {
    "shift #$($s.id) ($(if ($s.published) { 'published' } else { 'draft' }), $((At $s.startsAt).UtcDateTime.ToString('yyyy-MM-dd HH:mm')) to $((At $s.endsAt).UtcDateTime.ToString('yyyy-MM-dd HH:mm')) UTC)"
}
