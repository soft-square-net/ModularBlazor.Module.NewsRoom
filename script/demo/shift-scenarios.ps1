# Shift testing scenarios on the Economy desk (DEVELOPMENT ONLY): one shift per attendance case, made relative to now,
# so that the Shifts pages, "My shifts" and NewsRoom's workload have something to show for each. Run through
# demo.ps1 shift-scenarios, after demo.ps1 start. Running it again adds a fresh set; the older ones stay as history.
. (Join-Path $PSScriptRoot 'common.ps1')
if (-not $S -or -not $S.seeded) { throw 'The demo is not seeded yet: run demo.ps1 start first.' }
function Ok($r, [string] $what) { if ($r.Status -ge 300) { throw "$what failed: $(Show $r 900)" }; return $r }
function Plan([string] $what, [DateTimeOffset] $from, [DateTimeOffset] $to, $rota) {
    $body = @{ unitId = $S.econ; startsAt = $from.ToString('o'); endsAt = $to.ToString('o')
        rota = @(foreach ($pair in $rota) { @{ userId = $S.subs.($pair[0]); roleKey = $pair[1] } }) }
    $id = (Ok (Api POST 'shifts/shifts' $body) "planning $what").Json.id
    Ok (Api POST "shifts/shifts/$id/publish") "publishing $what" | Out-Null
    return $id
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
$day = $now.UtcDateTime.ToString('yyyy-MM-dd')

Write-Host '== Economy''s own attendance rules: late after 5 minutes, check-out grace 5 minutes'
Ok (Api PUT "shifts/units/$($S.econ)/attendance" @{ earlyCheckInMinutes = $null; lateMinutes = 5; absentMinutes = $null; overtimeMinutes = $null; checkoutGraceMinutes = 5 }) 'Economy attendance' | Out-Null

Write-Host '== 1. Handed over: a morning shift whose lead wrote the handover and checked everyone out'
$handed = Plan 'the handed-over shift' $now.AddHours(-6) $now.AddHours(2) @(@('editor', 'manager'), @('desk', 'desk'), @('writer', 'writer'))
CheckIn $handed 'desk' | Out-Null
CheckIn $handed 'editor' | Out-Null
# The writer never comes: the shift clock (every minute) marks them absent, since the start was more than an hour ago.
Wait-Until { (Statuses $handed) -like '*writer absent*' } 'the clock to mark the writer absent' 150 | Out-Null
$note = 'Economy desk: the budget story waits for the minister''s quote; the bank figures are due at 18:00. The writer did not come.'
Ok (Api PUT "shifts/shifts/$handed/handover" @{ note = $note } -as editor) 'handover note' | Out-Null
Ok (Api POST "shifts/shifts/$handed/check-out" -as editor) 'the lead checking the shift out' | Out-Null

Write-Host '== 2. Running: the evening desk: late, checked in by the lead, one who left early, one still expected'
$running = Plan 'the running shift' $now.AddMinutes(-8) $now.AddHours(8) @(@('reporter', 'manager'), @('desk', 'desk'), @('writer', 'writer'), @('editor', 'editor'))
CheckIn $running 'reporter' | Out-Null                    # 8 minutes after the start: late on Economy (5 minutes)
CheckIn $running 'desk' 'reporter' | Out-Null             # the lead checks the desk in
CheckIn $running 'writer' | Out-Null
Ok (Api POST "shifts/shifts/$running/members/$($S.subs.writer)/check-out" -as writer) 'the writer leaving early' | Out-Null
# The editor is expected: not in yet, and the clock marks them absent an hour after the start unless they check in.

Write-Host '== 3. Closing: a short shift the clock ends by itself about ten minutes from now'
# The planning moderator sits on the Newsdesk, above Economy, so they may be on its rota too.
$closing = Plan 'the closing shift' $now.AddMinutes(-2) $now.AddMinutes(5) @(@('moderator', 'manager'), @('editor', 'desk'))
CheckIn $closing 'moderator' | Out-Null
CheckIn $closing 'editor' | Out-Null

Write-Host '== 4. Planned: tonight''s shift, cloned from the Night desk template as a draft'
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
$clone = (Ok (Api POST "shifts/templates/$night/clone" @{ date = $day }) 'cloning the night').Json
$planned = $clone.shift.id

$S | Add-Member -NotePropertyName shiftScenarios -NotePropertyValue ([pscustomobject]@{ handed = $handed; running = $running; closing = $closing; planned = $planned; made = $now.ToString('o') }) -Force
$S | ConvertTo-Json -Depth 6 | Set-Content $statePath -Encoding UTF8

$app = "http://localhost:$env:DEMO_CLIENT_PORT"
Write-Host ''
Write-Host 'Shift scenarios on the Economy desk (times in UTC):' -ForegroundColor Green
[pscustomobject]@{ Case = '1 Handed over'; Shift = $handed; Page = "$app/shifts/$handed"; Rota = (Statuses $handed) },
[pscustomobject]@{ Case = '2 Running'; Shift = $running; Page = "$app/shifts/$running"; Rota = (Statuses $running) },
[pscustomobject]@{ Case = '3 Closing'; Shift = $closing; Page = "$app/shifts/$closing"; Rota = "$(Statuses $closing); ends $($now.AddMinutes(5).ToString('HH:mm')), the clock checks out at $($now.AddMinutes(10).ToString('HH:mm'))" },
[pscustomobject]@{ Case = '4 Planned (draft)'; Shift = $planned; Page = "$app/shifts/$planned"; Rota = (Statuses $planned) } | Format-List | Out-Host
if ($clone.warnings.Count -gt 0) { Write-Host 'The night clone''s warnings:'; $clone.warnings | ForEach-Object { Write-Host "  - $_" } }
