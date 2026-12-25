# Shift testing scenarios on the Economy and Sport desks (DEVELOPMENT ONLY): one shift per attendance case, made relative
# to now, so that the Shifts pages, "My shifts" and NewsRoom's workload have something to show for each. Run through
# demo.ps1 shift-scenarios, after demo.ps1 start. Running it again adds a fresh set; the older ones stay as history.
# The shifts of one unit may not overlap, so the closing shift is on the Sport desk, and the night shift is cloned into the
# next free night. An older set's shifts that have started are checked out first; other people's are never changed.
. (Join-Path $PSScriptRoot 'common.ps1')
if (-not $S -or -not $S.seeded) { throw 'The demo is not seeded yet: run demo.ps1 start first.' }
function Ok($r, [string] $what) { if ($r.Status -ge 300) { throw "$what failed: $(Show $r 900)" }; return $r }
function Plan([string] $what, [string] $unit, [DateTimeOffset] $from, [DateTimeOffset] $to, $rota) {
    $body = @{ unitId = $unit; startsAt = $from.ToString('o'); endsAt = $to.ToString('o')
        rota = @(foreach ($pair in $rota) { @{ userId = $S.subs.($pair[0]); roleKey = $pair[1] } }) }
    $id = (Ok (Api POST 'shifts/shifts' $body) "planning $what").Json.id
    Remember $id
    Ok (Api POST "shifts/shifts/$id/publish") "publishing $what" | Out-Null
    return $id
}
# The shifts this script made, so that a later run knows them (saved at once: a run may stop half way).
$mine = @(@($S.shiftScenarios.handed, $S.shiftScenarios.running, $S.shiftScenarios.closing, $S.shiftScenarios.planned) + @($S.shiftScenarioIds) | Where-Object { $_ } | Sort-Object -Unique)
function Remember([int] $id) {
    $script:mine += $id
    $S | Add-Member -NotePropertyName shiftScenarioIds -NotePropertyValue $script:mine -Force
    $S | ConvertTo-Json -Depth 6 | Set-Content $statePath -Encoding UTF8
}
function CheckIn([int] $id, [string] $who, [string] $by = $null) {
    if ($by) { return Ok (Api POST "shifts/shifts/$id/members/$($S.subs.$who)/check-in" -as $by) "$by checking $who in" }
    return Ok (Api POST "shifts/shifts/$id/check-in" -as $who) "check-in of $who"
}
function Statuses([int] $id) {
    $shift = (Ok (Api GET "shifts/shifts/$id") "reading shift $id").Json
    $names = @{}; foreach ($k in $S.subs.PSObject.Properties) { $names[$k.Value] = $k.Name }
    return (@($shift.rota | ForEach-Object { "$($names[$_.userId]) $($_.status)" }) -join ', ')
}
$now = [DateTimeOffset]::UtcNow

# Room on both desks, before anything is made or changed. A member is absent an hour after the start, so the handed-over
# shift needs more than that behind it; the running one needs some time ahead.
$older = @(foreach ($unit in $S.econ, $S.sport) { Get-HeldShifts $unit $now.AddDays(-14) $now | Where-Object id -in $mine })
$room = @{
    Economy = Get-FreeTime $S.econ $now.AddHours(-6) $now $now.AddHours(8) @($older | ForEach-Object id)
    Sport = Get-FreeTime $S.sport $now.AddMinutes(-2) $now $now.AddMinutes(8) @($older | ForEach-Object id)
}
foreach ($desk in 'Economy', 'Sport') {
    $free = $room[$desk]
    if ($free.Blocker) {
        Write-Warning "Nothing was made: $(Show-Shift $free.Blocker) holds the $desk desk's time now, and this script did not make it. Check it out, then run this again."
        return
    }
}
if ($room.Economy.From -gt $now.AddMinutes(-65)) {
    Write-Warning "Nothing was made: another shift of the Economy desk held its time until $($room.Economy.From.UtcDateTime.ToString('HH:mm')) UTC. The handed-over case needs 65 free minutes: run this again later."
    return
}
if ($room.Economy.To -lt $now.AddMinutes(30) -or $room.Sport.Next) {
    $next = if ($room.Sport.Next) { $room.Sport.Next } else { $room.Economy.Next }
    Write-Warning "Nothing was made: $(Show-Shift $next) starts too soon to put a shift before it. Run this again once it is checked out or deleted."
    return
}
foreach ($shift in $older) {
    Ok (Api POST "shifts/shifts/$($shift.id)/check-out") "checking out the older scenario shift $($shift.id)" | Out-Null
    Write-Host "Checked out the older scenario's $(Show-Shift $shift)."
}

Write-Host '== Economy''s and Sport''s own attendance rules: check-out grace 5 minutes; Economy also counts late after 5 minutes'
Ok (Api PUT "shifts/units/$($S.econ)/attendance" @{ earlyCheckInMinutes = $null; lateMinutes = 5; absentMinutes = $null; overtimeMinutes = $null; checkoutGraceMinutes = 5 }) 'Economy attendance' | Out-Null
Ok (Api PUT "shifts/units/$($S.sport)/attendance" @{ earlyCheckInMinutes = $null; lateMinutes = $null; absentMinutes = $null; overtimeMinutes = $null; checkoutGraceMinutes = 5 }) 'Sport attendance' | Out-Null

Write-Host '== 1. Handed over: a morning shift whose lead wrote the handover and checked everyone out'
$handed = Plan 'the handed-over shift' $S.econ $room.Economy.From $(if ($room.Economy.To -lt $now.AddHours(2)) { $room.Economy.To } else { $now.AddHours(2) }) @(@('editor', 'manager'), @('desk', 'desk'), @('writer', 'writer'))
CheckIn $handed 'desk' | Out-Null
CheckIn $handed 'editor' | Out-Null
# The writer never comes: the shift clock (every minute) marks them absent, since the start was more than an hour ago.
Wait-Until { (Statuses $handed) -like '*writer absent*' } 'the clock to mark the writer absent' 150 | Out-Null
$note = 'Economy desk: the budget story waits for the minister''s quote; the bank figures are due at 18:00. The writer did not come.'
Ok (Api PUT "shifts/shifts/$handed/handover" @{ note = $note } -as editor) 'handover note' | Out-Null
Ok (Api POST "shifts/shifts/$handed/check-out" -as editor) 'the lead checking the shift out' | Out-Null

# Checked out, it no longer holds the desk's time: the next shift may start before its planned end.
Write-Host '== 2. Running: the evening desk: late, checked in by the lead, one who left early, one still expected'
$running = Plan 'the running shift' $S.econ $now.AddMinutes(-8) $room.Economy.To @(@('reporter', 'manager'), @('desk', 'desk'), @('writer', 'writer'), @('editor', 'editor'))
CheckIn $running 'reporter' | Out-Null                    # 8 minutes after the start: late on Economy (5 minutes)
CheckIn $running 'desk' 'reporter' | Out-Null             # the lead checks the desk in
CheckIn $running 'writer' | Out-Null
Ok (Api POST "shifts/shifts/$running/members/$($S.subs.writer)/check-out" -as writer) 'the writer leaving early' | Out-Null
# The editor is expected: not in yet, and the clock marks them absent an hour after the start unless they check in.

Write-Host '== 3. Closing: a short shift on the Sport desk the clock ends by itself about ten minutes from now'
# On the Sport desk, since Economy's time is taken. The planning moderator sits on the Newsdesk, above Sport, so they may
# be on its rota too. Planned from now: the handed-over shift above took up to two minutes.
$closingAt = [DateTimeOffset]::UtcNow
$closingFrom = if ($room.Sport.From -gt $closingAt.AddMinutes(-2)) { $room.Sport.From } else { $closingAt.AddMinutes(-2) }
$closingEnds = $closingAt.AddMinutes(5)
$closing = Plan 'the closing shift' $S.sport $closingFrom $closingEnds @(@('sportlead', 'manager'), @('moderator', 'desk'))
CheckIn $closing 'sportlead' | Out-Null
CheckIn $closing 'moderator' | Out-Null

Write-Host '== 4. Planned: the next free night, cloned from the Night desk template as a draft'
$templates = @((Ok (Api GET "shifts/templates?unitId=$($S.econ)") 'templates').Json)
function Template([string] $name, [string] $start, $members) {
    $found = $templates | Where-Object name -eq $name | Select-Object -First 1
    if ($found) { return $found.id }
    $body = @{ unitId = $S.econ; name = $name; startLocal = $start; duration = '08:00:00'
        slots = @(@{ roleKey = 'manager'; count = 1 }, @{ roleKey = 'desk'; count = 2 }, @{ roleKey = 'writer'; count = 1 })
        defaultMembers = @(foreach ($pair in $members) { @{ userId = $S.subs.($pair[0]); roleKey = $pair[1] } }) }
    return (Ok (Api POST 'shifts/templates' $body) "template $name").Json.id
}
Template 'Morning desk' '06:00:00' @(@('editor', 'manager'), @('desk', 'desk'), @('writer', 'writer')) | Out-Null
Template 'Evening desk' '14:00:00' @(@('reporter', 'manager'), @('desk', 'desk'), @('writer', 'writer')) | Out-Null
$night = Template 'Night desk' '22:00:00' @(@('editor', 'manager'), @('desk', 'desk'))
# Tonight's may cross the running shift or an earlier run's draft: the API refuses it (409), and the next night is tried.
for ($days = 0; $days -lt 14; $days++) {
    $r = Api POST "shifts/templates/$night/clone" @{ date = $now.UtcDateTime.AddDays($days).ToString('yyyy-MM-dd') }
    if ($r.Status -ne 409 -or $r.Text -notlike '*The time crosses shift #*') { break }
}
$clone = (Ok $r 'cloning the night').Json
$planned = $clone.shift.id
Remember $planned

$S | Add-Member -NotePropertyName shiftScenarios -NotePropertyValue ([pscustomobject]@{ handed = $handed; running = $running; closing = $closing; planned = $planned; made = $now.ToString('o') }) -Force
$S | ConvertTo-Json -Depth 6 | Set-Content $statePath -Encoding UTF8

$app = "http://localhost:$env:DEMO_CLIENT_PORT"
Write-Host ''
Write-Host 'Shift scenarios on the Economy and Sport desks (times in UTC):' -ForegroundColor Green
[pscustomobject]@{ Case = '1 Handed over'; Shift = $handed; Page = "$app/shifts/$handed"; Rota = (Statuses $handed) },
[pscustomobject]@{ Case = '2 Running'; Shift = $running; Page = "$app/shifts/$running"; Rota = (Statuses $running) },
[pscustomobject]@{ Case = '3 Closing'; Shift = $closing; Page = "$app/shifts/$closing"; Rota = "$(Statuses $closing); ends $($closingEnds.ToString('HH:mm')), the clock checks out at $($closingEnds.AddMinutes(5).ToString('HH:mm'))" },
[pscustomobject]@{ Case = '4 Planned (draft)'; Shift = $planned; Page = "$app/shifts/$planned"; Rota = "$(Statuses $planned); starts $((At $clone.shift.startsAt).UtcDateTime.ToString('yyyy-MM-dd HH:mm'))" } | Format-List | Out-Host
if ($clone.warnings.Count -gt 0) { Write-Host 'The night clone''s warnings:'; $clone.warnings | ForEach-Object { Write-Host "  - $_" } }
