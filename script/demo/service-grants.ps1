# The grants of the demo's service clients in tenant acme (DEVELOPMENT ONLY): each gets what its own work needs, and
# nothing else. It only adds what is missing, so it is safe to run again. Run through demo.ps1.
. (Join-Path $PSScriptRoot 'common.ps1')

# organization-connector (trusted through Organization:ServiceClients) and shifts-organization need no grant.
$grants = [ordered]@{
    'elsa-workflows'          = @('content.unit.assign', 'content.publish', 'shifts.view', 'newsroom.workflow', 'org.read', 'dynamicfields.read')
    # newsroom.projects: the publish gate. dynamicfields.read: public pages are rendered for visitors without a sign-in.
    'contentdesigner-service' = @('newsroom.projects', 'dynamicfields.read')
    # Content's public section and tag pages, rendered for visitors without a sign-in.
    'content-render'          = @('dynamicfields.read', 'taxonomies.read', 'keywords.read')
}
foreach ($client in $grants.Keys) {
    # Right after a start the platform may still be loading its modules.
    $answer = Wait-Until { $r = Api GET "identity/grants?userId=$client"; if ($r.Status -eq 200) { [pscustomobject]@{ Held = @($r.Json) } } } "the grants of $client" 600
    foreach ($permission in $grants[$client]) {
        if ($answer.Held | Where-Object { $_.permission -eq $permission -and $_.scope -eq 'tenant' -and -not $_.validTo }) { continue }
        $r = Api POST 'identity/grants' @{ userId = $client; permission = $permission; scope = 'tenant' }
        if ($r.Status -ge 300) { throw "Granting $permission to $client failed: $(Show $r 900)" }
        Write-Host "  $client + $permission"
    }
}
