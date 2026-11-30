# Writes the demo's links page from state.json (seed.ps1). demo.ps1 and the on-site bundle (onsite/) use it.
param([Parameter(Mandatory)] [string] $StatePath, [Parameter(Mandatory)] [string] $LinksFile)
$state = Get-Content $StatePath -Raw -Encoding UTF8 | ConvertFrom-Json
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
Set-Content -Path $LinksFile -Value $html -Encoding UTF8
