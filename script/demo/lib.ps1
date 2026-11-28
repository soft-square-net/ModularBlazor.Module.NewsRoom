# HTTP calls and the demo accounts' sign-in. Windows PowerShell 5.1 or PowerShell 7. DEVELOPMENT ONLY.

$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
Add-Type -AssemblyName System.Net.Http

$Identity = "http://localhost:$env:DEMO_IDENTITY_PORT/"
$Gateway = "http://localhost:$env:DEMO_GATEWAY_PORT/"

# One client per identity session (its cookies); redirects are followed by hand.
function New-Client {
    $handler = New-Object System.Net.Http.HttpClientHandler
    $handler.AllowAutoRedirect = $false
    $handler.CookieContainer = New-Object System.Net.CookieContainer
    $script:http = New-Object System.Net.Http.HttpClient($handler)
    $script:http.Timeout = [TimeSpan]::FromSeconds(60)
}
New-Client

function Send([string] $method, [string] $url, $body = $null, [string] $token = $null, [string] $tenant = $null, [switch] $Form, [switch] $AllowFailure) {
    $request = New-Object System.Net.Http.HttpRequestMessage((New-Object System.Net.Http.HttpMethod($method)), $url)
    if ($token) { $request.Headers.Authorization = New-Object System.Net.Http.Headers.AuthenticationHeaderValue('Bearer', $token) }
    if ($tenant) { $request.Headers.Add('X-Tenant', $tenant) }
    if ($null -ne $body) {
        if ($Form) {
            $pairs = New-Object 'System.Collections.Generic.List[System.Collections.Generic.KeyValuePair[string,string]]'
            foreach ($k in $body.Keys) { $pairs.Add((New-Object 'System.Collections.Generic.KeyValuePair[string,string]'($k, [string]$body[$k]))) }
            $request.Content = New-Object System.Net.Http.FormUrlEncodedContent -ArgumentList (,$pairs)
        } else {
            $json = $body | ConvertTo-Json -Depth 20 -Compress
            $request.Content = New-Object System.Net.Http.StringContent($json, [System.Text.Encoding]::UTF8, 'application/json')
        }
    }
    $response = $script:http.SendAsync($request).GetAwaiter().GetResult()
    $text = $response.Content.ReadAsStringAsync().GetAwaiter().GetResult()
    $result = [pscustomobject]@{ Status = [int]$response.StatusCode; Location = $response.Headers.Location; Text = $text; Json = $null }
    if ($text -and $response.Content.Headers.ContentType -and $response.Content.Headers.ContentType.MediaType -like '*json*') {
        $result.Json = $text | ConvertFrom-Json
    }
    if (-not $AllowFailure -and $result.Status -ge 400) { throw "$method $url -> $($result.Status): $text" }
    return $result
}

function Resolve-Location([string] $base, $location) {
    if ($location.IsAbsoluteUri) { return $location.AbsoluteUri }
    return (New-Object Uri((New-Object Uri($base)), $location.OriginalString)).AbsoluteUri
}

function ConvertTo-Base64Url([byte[]] $bytes) { [Convert]::ToBase64String($bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_') }

# Authorization code + PKCE, like the Blazor client.
function Get-UserToken([string] $email, [string] $password, [string] $tenant) {
    New-Client   # a fresh identity session per account
    $redirect = "http://localhost:$env:DEMO_CLIENT_PORT/authentication/login-callback"
    $bytes = New-Object byte[] 32; [System.Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($bytes)
    $verifier = ConvertTo-Base64Url $bytes
    $challenge = ConvertTo-Base64Url ([System.Security.Cryptography.SHA256]::Create().ComputeHash([System.Text.Encoding]::ASCII.GetBytes($verifier)))
    $query = 'client_id=blazor-client&response_type=code&scope=' + [Uri]::EscapeDataString('openid profile email api') +
        '&redirect_uri=' + [Uri]::EscapeDataString($redirect) + "&code_challenge=$challenge&code_challenge_method=S256&state=playground&tenant=$tenant"
    $url = $Identity + "connect/authorize?$query"
    $code = $null
    for ($i = 0; $i -lt 10 -and -not $code; $i++) {
        $r = Send GET $url -AllowFailure
        if ($r.Status -ge 300 -and $r.Status -lt 400) {
            $next = Resolve-Location $url $r.Location
            if ($next.StartsWith($redirect)) {
                if ($next -notmatch '[?&]code=([^&]+)') { throw "Sign-in of $email refused: $next" }
                $code = [Uri]::UnescapeDataString($Matches[1])
                break
            }
            $url = $next; continue
        }
        if ($r.Status -eq 200 -and $r.Text -match 'name="Password"') {
            $antiforgery = [regex]::Match($r.Text, 'name="__RequestVerificationToken" type="hidden" value="([^"]+)"').Groups[1].Value
            $returnUrl = [System.Net.WebUtility]::HtmlDecode([regex]::Match($r.Text, 'name="ReturnUrl" value="([^"]*)"').Groups[1].Value)
            $r = Send POST $url @{ Email = $email; Password = $password; ReturnUrl = $returnUrl; __RequestVerificationToken = $antiforgery } -Form -AllowFailure
            if ($r.Status -lt 300 -or $r.Status -ge 400) { throw "Sign-in of $email failed ($($r.Status))." }
            $url = Resolve-Location $url $r.Location; continue
        }
        throw "Unexpected answer while signing in $email ($($r.Status)) at $url"
    }
    if (-not $code) { throw "No authorization code for $email." }
    $token = Send POST ($Identity + 'connect/token') @{
        grant_type = 'authorization_code'; client_id = 'blazor-client'; code = $code; redirect_uri = $redirect; code_verifier = $verifier
    } -Form
    return $token.Json.access_token
}

function Get-Claims([string] $jwt) {
    $payload = $jwt.Split('.')[1].Replace('-', '+').Replace('_', '/')
    switch ($payload.Length % 4) { 2 { $payload += '==' } 3 { $payload += '=' } }
    return [System.Text.Encoding]::UTF8.GetString([Convert]::FromBase64String($payload)) | ConvertFrom-Json
}

function Wait-Until([scriptblock] $probe, [string] $what, [int] $seconds = 180) {
    $deadline = (Get-Date).AddSeconds($seconds)
    $last = $null
    while ((Get-Date) -lt $deadline) {
        try { $value = & $probe; if ($value) { return $value } } catch { $last = "$_" }
        Start-Sleep -Seconds 2
    }
    throw "Timed out after $seconds s waiting for $what. $last"
}
