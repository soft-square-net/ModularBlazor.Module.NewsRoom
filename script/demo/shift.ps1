# Makes sure the demo team is on duty now: a shift lasts at most 24 hours, so run this again on the day of the demo.
# The shifts of one unit may not overlap: the new shift ends where the desk's next planned one starts, and the demo shift
# before it is checked out first. Shifts this script did not make are never changed.
. (Join-Path $PSScriptRoot 'common.ps1')
if (-not $S) { throw 'The demo is not seeded yet: run demo.ps1 start first.' }
$now = [DateTimeOffset]::UtcNow
$team = 'manager', 'writer', 'editor', 'desk', 'reviewer'
# The writer's lock on the "locked" story ends when their shift ends, when they check out, or after the lock timeout.
function Lock-DemoContent {
    if (-not $S.locked) { return }
    $r = Api POST "content/contents/$($S.locked.contentId)/lock" @{ postId = $S.locked.postId } -as writer
    if ($r.Status -ge 300) { Write-Warning "The demo lock was not taken (the story may have moved on): $(Show $r 300)" }
    elseif ($r.Json.applies -eq $false) { Write-Warning 'No lock applies: no live run uses that content, or the workflow switch is off.' }
    else { Write-Host 'The writer holds the lock on the demo content.' }
}
function Save-Shift($shift) {
    $S | Add-Member -NotePropertyName shiftId -NotePropertyValue $shift.id -Force
    $S | Add-Member -NotePropertyName shiftEnds -NotePropertyValue ((At $shift.endsAt).ToString('o')) -Force
    $S | ConvertTo-Json -Depth 6 | Set-Content $statePath -Encoding UTF8
}
# Publishes the shift and checks the team in, as far as an earlier run has not done so.
function Start-Duty($shift) {
    if (-not $shift.published) {
        $p = Api POST "shifts/shifts/$($shift.id)/publish"
        if ($p.Status -ge 300) { throw "Publishing the shift failed: $(Show $p 600)" }
    }
    foreach ($who in $team) {
        if (-not ($shift.rota | Where-Object { $_.userId -eq $S.subs.$who -and -not $_.checkedInAt })) { continue }
        $c = Api POST "shifts/shifts/$($shift.id)/check-in" -as $who
        if ($c.Status -ge 300) { throw "Check-in of $who failed: $(Show $c 600)" }
    }
}

# The demo's own shift: the one an earlier run remembered, if nobody has checked it out since.
$own = if ($S.shiftId) { Get-HeldShifts $S.local $now.AddDays(-2) $now | Where-Object id -eq $S.shiftId }
$free = Get-FreeTime $S.local $now.AddMinutes(-1) $now $now.AddHours(22) @($own | ForEach-Object id)
$ownEnds = if ($own) { At $own.endsAt }
if ($ownEnds -gt $now -and ($ownEnds -gt $now.AddHours(6) -or $ownEnds -ge $free.To)) {
    Start-Duty $own
    Save-Shift $own
    Write-Host "The demo's $(Show-Shift $own) is still running."
    if ($ownEnds -le $now.AddHours(6)) { Write-Host "It cannot be made longer: $(Show-Shift $free.Next) of the same desk comes next." }
    Lock-DemoContent
    return
}
if ($free.Blocker) {
    Write-Warning "Nothing was planned: $(Show-Shift $free.Blocker) holds this desk's time now, and the demo did not make it. Put the team on that shift, or check it out, then run this again."
    return
}
if ($free.To -lt $now.AddMinutes(15)) {
    Write-Warning "Nothing was planned: $(Show-Shift $free.Next) of the same desk starts in less than 15 minutes, and the demo did not make it."
    return
}
if ($own) {
    $r = Api POST "shifts/shifts/$($own.id)/check-out"
    if ($r.Status -ge 300) { throw "Checking out the demo's shift #$($own.id) failed: $(Show $r 600)" }
    Write-Host "Checked out the demo's $(Show-Shift $own)."
}
$rota = @($team | ForEach-Object { @{ userId = $S.subs.$_; roleKey = $_ } })
$r = Api POST 'shifts/shifts' @{ unitId = $S.local; startsAt = $free.From.ToString('o'); endsAt = $free.To.ToString('o'); rota = $rota }
if ($r.Status -ge 300) { throw "Planning the shift failed: $(Show $r 600)" }
Save-Shift $r.Json
Start-Duty $r.Json
Lock-DemoContent
Write-Host "Shift $($r.Json.id) is running and the team is checked in, until $($free.To.UtcDateTime.ToString('yyyy-MM-dd HH:mm')) UTC."
if ($free.Next) { Write-Host "It ends there because $(Show-Shift $free.Next) of the same desk comes next." }
