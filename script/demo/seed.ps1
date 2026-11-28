# Seeds the sponsor demo through the platform's APIs (DEVELOPMENT ONLY): the newsroom, its people and rights, public
# stories in English and Arabic, and newsroom work at every stage. Run once, on an empty database, after install.ps1.
. (Join-Path $PSScriptRoot 'common.ps1')
$Data = Get-Content (Join-Path $PSScriptRoot 'stories.json') -Raw -Encoding UTF8 | ConvertFrom-Json
function Step([string] $text) { Write-Host "`n== $text" -ForegroundColor Cyan }
function Ok($r, [string] $what) { if ($r.Status -ge 300) { throw "$what failed: $(Show $r 900)" }; return $r }

$Central = $Gateway + 'api/organization/'
$Cats = @{ local = '7b0f3f6e-0c1a-4a52-9d8e-1f0000000001'; econ = '7b0f3f6e-0c1a-4a52-9d8e-1f0000000002'; sport = '7b0f3f6e-0c1a-4a52-9d8e-1f0000000003' }
$PressId = '7b0f3f6e-0c1a-4a52-9d8e-1f00000000a0'
$PostKind = 'post.story'

Step 'Waiting for the modules'
$who = [ordered]@{ admin = 'Acme Admin'; editor = 'Erin Edwards'; moderator = 'Mona Haddad'; reporter = 'Rami Saleh'; writer = 'Wafa Karim'; manager = 'Magdi Nasser'; desk = 'Dina Farouk'; member = 'Maged Adel' }
$subs = [ordered]@{}
foreach ($k in $who.Keys) {
    $t = Wait-Until { Token $k } "$k to sign in"
    $subs[$k] = (Get-Claims $t).sub
    if ($k -eq 'admin') { $issuer = (Get-Claims $t).iss }
    Api GET 'identity/me' -as $k | Out-Null
}
Wait-Until { (Api GET 'newsroom/projects').Status -eq 200 } 'NewsRoom' 600 | Out-Null
Wait-Until { (Api GET 'elsa/elsa/api/workflow-instances?page=0&pageSize=1').Status -eq 200 } 'the workflow engine' 600 | Out-Null

Step 'Newsroom, units and people'
$platformAdmin = Token platform
function Org([string] $method, [string] $path, $body = $null) { Send $method ($Central + $path) $body -token $platformAdmin }
$orgs = Wait-Until { [pscustomobject]@{ List = (Org GET 'orgs').Json } } 'Organization'
$org = $orgs.List | Where-Object key -eq $Data.organization.key
if (-not $org) { $org = (Org POST 'orgs' @{ key = $Data.organization.key; nameEn = $Data.organization.en; nameAr = $Data.organization.ar }).Json }
$orgPath = "orgs/$($org.id)"
function Unit($parentId, [string] $type, $names, $category = $null) {
    $body = @{ parentId = $parentId; typeKey = $type; nameEn = $names.en; nameAr = $names.ar }
    if ($category) { $body.categories = @($category) }
    return (Org POST "$orgPath/units" $body).Json
}
$sector = Unit $org.rootUnitId 'sector' $Data.units.sector
$department = Unit $sector.id 'department' $Data.units.department
$local = Unit $department.id 'section' $Data.units.local $Cats.local
$econ = Unit $department.id 'section' $Data.units.econ $Cats.econ
$planning = (Org POST "$orgPath/positions" @{ key = 'planning-moderator'; nameEn = $Data.planningPosition.en; nameAr = $Data.planningPosition.ar; permissions = @('org.read', 'newsroom.moderate', 'newsroom.projects') }).Json
$managerPosition = @((Org GET "$orgPath/positions").Json) | Where-Object key -eq 'manager'
$places = [ordered]@{
    admin = @(, @($local, $null)); editor = @(@($local, $null), @($econ, $null)); moderator = @(, @($department, $planning))
    reporter = @(@($local, $null), @($econ, $null)); writer = @(@($local, $null), @($econ, $null)); manager = @(, @($local, $managerPosition))
    desk = @(@($local, $null), @($econ, $null)); member = @(, @($local, $null))
}
foreach ($k in $places.Keys) {
    $person = (Org POST "$orgPath/persons" @{ issuer = $issuer; subject = $subs[$k]; displayName = $who[$k] }).Json
    $primary = $true
    foreach ($pair in $places[$k]) {
        $body = @{ personId = $person.id; unitId = $pair[0].id; primary = $primary; from = [DateTimeOffset]::UtcNow.AddDays(-1).ToString('o') }
        if ($pair[1]) { $body.positionId = $pair[1].id; $body.positionKey = $pair[1].key }
        Org POST "$orgPath/memberships" $body | Out-Null
        $primary = $false
    }
}
Org POST "$orgPath/seeds" @{ rootUnitId = $department.id; deploymentId = 'newsroomdemo'; tenantId = 'acme'; name = $Data.organization.en; hosts = @('acme.localhost'); databaseServer = 'tenant-data'; databaseName = 'tenant-acme' } | Out-Null
Wait-Until { $r = Api GET 'organization/local/units'; $r.Status -eq 200 -and @($r.Json | Where-Object id -eq $econ.id).Count -gt 0 } 'the units to reach the tenant' 240 | Out-Null

Step 'Press, categories and content types'
Ok (Api POST 'content/presses' @{ id = $PressId; name = $Data.press }) 'press' | Out-Null
foreach ($key in 'local', 'econ', 'sport') {
    $c = $Data.categories.$key
    Ok (Api POST 'content/categories' @{ id = $Cats[$key]; pressId = $PressId; name = $c.en; nameEn = $c.en; nameAr = $c.ar }) "category $key" | Out-Null
}
Ok (Api POST 'dynamicfields/catalog/starter-fields/install' @{ keys = @('post.news') }) 'starter fields' | Out-Null
$proposal = Get-Content (Join-Path $root 'Module.NewsRoom\docs\proposal.default.json') -Raw -Encoding UTF8 | ConvertFrom-Json
$created = Ok (Api POST 'dynamicfields/fields' $proposal) 'proposal form'
Ok (Api POST 'dynamicfields/fields/proposal.default/publish' @{ version = $created.Json.version }) 'proposal form publish' | Out-Null
$kind = @{ key = $PostKind; draft = @{ title = $Data.postKindTitle; schemaType = 'NewsArticle'; canBeRoot = $true; style = @(); children = @(@{ fieldKey = 'block.text'; version = 1; min = 0 }); urlPrefix = 'story'
        properties = @(@{ key = 'headline'; label = 'Headline'; kind = 'Text'; required = $true; schemaProperty = 'headline'; maxLength = 300 }) } }
$created = Ok (Api POST 'dynamicfields/fields' $kind) 'story type'
Ok (Api POST "dynamicfields/fields/$PostKind/publish" @{ version = $created.Json.version }) 'story type publish' | Out-Null
Wait-Until { (Api GET 'content/kinds').Text -like "*$PostKind*" } 'Content to list the story type' 240 | Out-Null

Step 'Rights (the last two groups work around open bugs)'
foreach ($p in 'content.unit.assign', 'content.publish', 'shifts.view', 'newsroom.workflow', 'org.read', 'dynamicfields.read', 'newsroom.projects') {
    Ok (Api POST 'identity/grants' @{ userId = 'elsa-workflows'; permission = $p; scope = 'tenant' }) "workflow grant $p" | Out-Null
}
Ok (Api POST 'shifts/roles' @{ key = 'writer'; nameEn = 'Writer'; nameAr = ([string]::Join('', [char[]](0x643, 0x627, 0x62A, 0x628))); permissions = @('content.author'); isLead = $false }) 'writer role' | Out-Null
# Open bug: the Manager position alone cannot plan shifts.
Ok (Api POST 'identity/grants' @{ userId = $subs.manager; permission = 'org.read'; scope = 'tenant' }) 'manager grant' | Out-Null
# Open bug: "My shifts" needs shifts.view before anyone can check in from the screen.
foreach ($k in 'writer', 'editor', 'desk') { Ok (Api POST 'identity/grants' @{ userId = $subs[$k]; permission = 'shifts.view'; scope = 'tenant' }) "shifts.view for $k" | Out-Null }
Ok (Api POST 'newsroom/routing-rules' @{ contentKind = 'block.text'; unitId = $local.id }) 'routing rule' | Out-Null
Ok (Api POST 'newsroom/bindings' @{ kindType = 'post'; kind = $PostKind; unitId = $local.id; definitionId = 'newsroom-post' }) 'workflow binding' | Out-Null

$state = [pscustomobject]@{ org = $org.id; local = $local.id; econ = $econ.id; postKind = $PostKind; subs = $subs; seeded = $false }
$state | ConvertTo-Json -Depth 6 | Set-Content $statePath -Encoding UTF8
Step 'The team goes on shift'
& (Join-Path $PSScriptRoot 'shift.ps1')

Step 'Public stories with pictures, in English and Arabic'
$imageDir = Join-Path $PSScriptRoot '.data\img'
& (Join-Path $PSScriptRoot 'images.ps1') -OutDir $imageDir
$roots = (Ok (Api GET 'storage/roots') 'storage').Json
$folder = (Ok (Api POST 'storage/folders' @{ parentId = $roots.files.id; name = 'Published pictures' }) 'picture folder').Json
Ok (Api PUT "storage/items/$($folder.id)/sharing/public" @{ public = $true }) 'public folder' | Out-Null
function Add-Picture([string] $file) {
    $u = (Ok (Api POST 'storage/uploads' @{ folderId = $folder.id; name = (Split-Path $file -Leaf); size = (Get-Item $file).Length; contentType = 'image/png' }) 'upload').Json
    $code = & curl.exe -s -o NUL -w "%{http_code}" -X PUT -H "Authorization: Bearer $(Token admin)" -H 'X-Tenant: acme' -F "chunk=@$file;type=image/png" "$($Gateway)api/storage/uploads/$($u.id)/chunks?offset=0"
    if ([int]$code -ge 300) { throw "Uploading $file failed ($code)." }
    return (Ok (Api POST "storage/uploads/$($u.id)/complete") 'upload complete').Json.id
}
function Get-Post($id, $as = 'admin') { (Ok (Api GET "content/posts/$id" -as $as) "read post $id").Json }
function Invoke-Post($id, [string] $action, [string] $as = 'admin', $extra = @{}) {
    $body = @{ version = (Get-Post $id).version }
    foreach ($key in $extra.Keys) { $body[$key] = $extra[$key] }
    Ok (Api POST "content/posts/$id/$action" $body -as $as) "$action post $id" | Out-Null
}
$publicStories = @()
foreach ($story in $Data.public) {
    $image = Add-Picture (Join-Path $imageDir "$($story.art).png")
    $document = @{ schemaId = 'post.news'; schemaVersion = 1; style = @{}
        content = @{ headline = $story.en.title; description = $story.en.summary; image = $image; author = @($story.author); datePublished = [DateTimeOffset]::UtcNow.AddDays(-$story.daysAgo).ToString('o') }
        children = @(@{ nodeId = 'text1'; postKind = 'block.text'; schemaId = 'block.text'; schemaVersion = 1; content = @{ text = $story.en.text }; style = @{}; children = @() }) }
    $post = (Ok (Api POST 'content/posts' @{ categoryId = $Cats[$story.category]; title = $story.en.title; postKind = 'post.news'; body = $story.en.summary; document = $document }) "story $($story.slug)").Json
    Ok (Api PUT "content/posts/$($post.id)/slugs" @{ version = (Get-Post $post.id).version; slugs = @{ en = $story.slug } }) 'address' | Out-Null
    $nodes = @{
        '$root' = @{ headline = @{ value = $story.ar.title; sourceHash = 'demo' }; description = @{ value = $story.ar.summary; sourceHash = 'demo' } }
        'text1' = @{ text = @{ value = $story.ar.text; sourceHash = 'demo' } }
    }
    $tr = Api PUT "content/posts/$($post.id)/translations/ar" @{ version = (Get-Post $post.id).version; nodes = $nodes }
    if ($tr.Status -ge 300) { Write-Warning "Arabic translation of $($story.slug): $(Show $tr 500)" }
    foreach ($step in 'submit', 'accept', 'assign', 'approve', 'publish') {
        $now = Get-Post $post.id
        if ($now.state -eq 'Published') { break }
        if ($now.actions.$step) {
            $extra = @{}
            if ($step -eq 'assign') { $extra.assigneeId = $subs.admin }
            Invoke-Post $post.id $step 'admin' $extra
        }
    }
    if ((Get-Post $post.id).state -ne 'Published') { throw "Story $($story.slug) did not reach Published." }
    # A designed page: picture, summary, author, date and text, in that order.
    $design = Api GET "contentdesigner/posts/$($post.id)/design"
    if ($design.Status -eq 404) { $design = Ok (Api POST "contentdesigner/posts/$($post.id)/design" @{}) 'open design' }
    $mobile = $design.Json.draft.mobile
    $list = @($mobile.placements | Where-Object { $_.part -notin 'items', 'prop:image', 'prop:description', 'prop:author', 'prop:datePublished' })
    $n = $list.Count
    foreach ($part in 'prop:image', 'prop:description', 'prop:author', 'prop:datePublished', 'items') {
        $list += @{ part = $part; regionId = 'main'; order = $n; hidden = $false; tokens = @{} }; $n++
    }
    $mobile.placements = $list
    $design = Ok (Api PUT "contentdesigner/posts/$($post.id)/design/views/mobile" @{ version = $design.Json.version; design = $mobile }) 'arrange design'
    $design = Ok (Api GET "contentdesigner/posts/$($post.id)/design") 'read design'
    Ok (Api POST "contentdesigner/posts/$($post.id)/design/publish" @{ version = $design.Json.version }) 'publish design' | Out-Null
    $publicStories += [pscustomobject]@{ title = $story.en.title; titleAr = $story.ar.title; slug = $story.slug; postId = $post.id }
    Write-Host "  published: $($story.en.title)"
}

Step 'Newsroom work at every stage'
function New-Proposal($item) {
    $unit = if ($item.category -eq 'econ') { $econ.id } else { $local.id }
    $r = Ok (Api POST 'newsroom/proposals' @{ unitId = $unit; values = @{ title = $item.title; body = $item.body }; suggestedCategories = @($Cats[$item.category]) } -as reporter) "proposal $($item.title)"
    return (Ok (Api POST "newsroom/proposals/$($r.Json.id)/submit" @{ version = $r.Json.version } -as reporter) 'submit proposal').Json
}
function Get-Project([string] $title) { @((Ok (Api GET 'newsroom/projects?pageSize=50') 'projects').Json.items) | Where-Object title -eq $title | Select-Object -First 1 }
function Wait-Project([string] $title, [string] $wanted) {
    Wait-Until { $p = Get-Project $title; if ($p -and $p.state -eq $wanted) { $p } } "'$title' to become $wanted" 240
}
function Get-Item2($id, $as = 'writer') { (Api GET "content/contents/$id" -as $as).Json }
function Invoke-Item($id, [string] $action, [string] $as) {
    $now = Get-Item2 $id 'desk'
    Ok (Api POST "content/contents/$id/act" @{ action = $action; version = $now.version } -as $as) "$action content" | Out-Null
}
$projects = @()
foreach ($item in $Data.newsroom) {
    Write-Host "  $($item.title) -> $($item.key)"
    $p = New-Proposal $item
    $fresh = (Ok (Api GET "newsroom/proposals/$($p.id)" -as moderator) 'read proposal').Json
    Ok (Api POST "newsroom/proposals/$($p.id)/approve" @{ version = $fresh.version; projects = @(@{ postKind = $PostKind; sectionId = $local.id; categories = @($Cats[$item.category]) }) } -as moderator) 'approve proposal' | Out-Null
    $project = Wait-Project $item.title 'InProduction'
    $postId = (Wait-Until { $x = Get-Project $item.title; if ($x.postId) { $x } } 'the draft post').postId
    $text = @{ nodeId = 'text1'; postKind = 'block.text'; schemaId = 'block.text'; schemaVersion = 1; content = @{ text = $item.text }; style = @{}; children = @() }
    $content = (Ok (Api POST 'content/contents' @{ categoryId = $Cats[$item.category]; values = $text; postId = $postId; postVersion = (Get-Post $postId).version } -as moderator) 'content item').Json
    Wait-Until { $c = Get-Item2 $content.id; $c.stage -eq 'assigned' -and $c.assigneeId -eq $subs.writer } 'the workflow to assign the writer' 240 | Out-Null
    $projects += [pscustomobject]@{ key = $item.key; title = $item.title; projectId = $project.id; postId = $postId; contentId = $content.id; publicId = (Get-Post $postId).publicId }
    if ($item.key -eq 'writing') { continue }

    Invoke-Item $content.id 'start' 'writer'
    Invoke-Item $content.id 'submit' 'writer'
    if ($item.key -eq 'review') { continue }

    Invoke-Item $content.id 'review' 'desk'
    Invoke-Item $content.id 'accept' 'desk'
    Wait-Project $item.title 'ReadyForDesk' | Out-Null
    Invoke-Post $postId 'submit' 'moderator'
    Wait-Until { $x = Get-Post $postId; $x.state -eq 'InReview' -and $x.assigneeId -eq $subs.editor } 'the workflow to assign the reviewer' 240 | Out-Null
    Invoke-Post $postId 'approve' 'editor'
    Start-Sleep -Seconds 5
    if ($item.key -eq 'scheduled') {
        Invoke-Post $postId 'schedule' 'desk' @{ publishAt = [DateTimeOffset]::UtcNow.AddDays(5).ToString('o') }
        Wait-Project $item.title 'Scheduled' | Out-Null
    }
    elseif ($item.key -eq 'published') {
        Invoke-Post $postId 'publish' 'desk'
        Wait-Project $item.title 'Published' | Out-Null
    }
    else { Wait-Project $item.title 'ReadyForDesk' | Out-Null }
}
foreach ($item in $Data.queue) { New-Proposal $item | Out-Null; Write-Host "  $($item.title) -> waiting for moderation" }

Step 'Done'
$state = Get-Content $statePath -Raw -Encoding UTF8 | ConvertFrom-Json
$state | Add-Member -NotePropertyName publicStories -NotePropertyValue $publicStories -Force
$state | Add-Member -NotePropertyName projects -NotePropertyValue $projects -Force
$state.seeded = $true
$state | ConvertTo-Json -Depth 6 | Set-Content $statePath -Encoding UTF8
