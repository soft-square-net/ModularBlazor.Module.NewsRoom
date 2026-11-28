# Makes sure the demo team is on duty now: a shift lasts at most 24 hours, so run this again on the day of the demo.
. (Join-Path $PSScriptRoot 'common.ps1')
if (-not $S) { throw 'The demo is not seeded yet: run demo.ps1 start first.' }
$now = [DateTimeOffset]::UtcNow
if ($S.shiftId -and $S.shiftEnds -and ([DateTimeOffset]::Parse($S.shiftEnds)) -gt $now.AddHours(6)) {
    Write-Host "The demo shift is still running until $($S.shiftEnds) (UTC)."
    return
}
$rota = foreach ($pair in @(@('manager', 'manager'), @('writer', 'writer'), @('editor', 'editor'), @('desk', 'desk'))) {
    @{ userId = $S.subs.($pair[0]); roleKey = $pair[1] }
}
$ends = $now.AddHours(22)
$r = Api POST 'shifts/shifts' @{ unitId = $S.local; startsAt = $now.AddMinutes(-1).ToString('o'); endsAt = $ends.ToString('o'); rota = @($rota) }
if ($r.Status -ge 300) { throw "Planning the shift failed: $(Show $r 600)" }
$id = $r.Json.id
$p = Api POST "shifts/shifts/$id/publish"
if ($p.Status -ge 300) { throw "Publishing the shift failed: $(Show $p 600)" }
foreach ($who in 'manager', 'writer', 'editor', 'desk') {
    $c = Api POST "shifts/shifts/$id/check-in" -as $who
    if ($c.Status -ge 300) { throw "Check-in of $who failed: $(Show $c 600)" }
}
$S | Add-Member -NotePropertyName shiftId -NotePropertyValue $id -Force
$S | Add-Member -NotePropertyName shiftEnds -NotePropertyValue ($ends.ToString('o')) -Force
$S | ConvertTo-Json -Depth 6 | Set-Content $statePath -Encoding UTF8
Write-Host "Shift $id is running and the team is checked in, until $($ends.ToString('yyyy-MM-dd HH:mm')) UTC."
