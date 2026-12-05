# Seeds the sponsor demo through the platform's APIs (DEVELOPMENT ONLY): the newsroom, its people and rights, public
# stories in English and Arabic, and newsroom work at every stage. Run once, on an empty database, after install.ps1.
. (Join-Path $PSScriptRoot 'common.ps1')
$Data = Get-Content (Join-Path $PSScriptRoot 'stories.json') -Raw -Encoding UTF8 | ConvertFrom-Json
function Step([string] $text) { Write-Host "`n== $text" -ForegroundColor Cyan }
function Ok($r, [string] $what) { if ($r.Status -ge 300) { throw "$what failed: $(Show $r 900)" }; return $r }

$Central = $Gateway + 'api/organization/'
$Cats = @{ local = '7b0f3f6e-0c1a-4a52-9d8e-1f0000000001'; econ = '7b0f3f6e-0c1a-4a52-9d8e-1f0000000002'; sport = '7b0f3f6e-0c1a-4a52-9d8e-1f0000000003' }
$PressId = '7b0f3f6e-0c1a-4a52-9d8e-1f00000000a0'
$SportPressId = '7b0f3f6e-0c1a-4a52-9d8e-1f00000000a1'
$CatPress = @{ local = $PressId; econ = $PressId; sport = $SportPressId }
$PostKind = 'post.story'

Step 'Waiting for the modules'
$who = [ordered]@{ admin = 'Acme Admin'; editor = 'Erin Edwards'; moderator = 'Mona Haddad'; reporter = 'Rami Saleh'; writer = 'Wafa Karim'; manager = 'Magdi Nasser'; desk = 'Dina Farouk'; member = 'Maged Adel'; reviewer = 'Rana Aziz'; sportlead = 'Samir Nabil' }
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
$sport = Unit $department.id 'section' $Data.sportUnit $Cats.sport
$planning = (Org POST "$orgPath/positions" @{ key = 'planning-moderator'; nameEn = $Data.planningPosition.en; nameAr = $Data.planningPosition.ar; permissions = @('org.read', 'newsroom.moderate', 'newsroom.projects') }).Json
$managerPosition = @((Org GET "$orgPath/positions").Json) | Where-Object key -eq 'manager'
$places = [ordered]@{
    admin = @(, @($local, $null)); editor = @(@($local, $null), @($econ, $null)); moderator = @(, @($department, $planning))
    reporter = @(@($local, $null), @($econ, $null), @($sport, $null)); writer = @(@($local, $null), @($econ, $null)); manager = @(, @($local, $managerPosition))
    desk = @(@($local, $null), @($econ, $null)); member = @(, @($local, $null))
    reviewer = @(, @($local, $null)); sportlead = @(, @($sport, $managerPosition))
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
Wait-Until { $r = Api GET 'organization/local/units'; $r.Status -eq 200 -and @($r.Json | Where-Object { $_.id -in $econ.id, $sport.id }).Count -eq 2 } 'the units to reach the tenant' 240 | Out-Null

Step 'Presses, categories and content types'
Ok (Api POST 'content/presses' @{ id = $PressId; name = $Data.press }) 'press' | Out-Null
Ok (Api POST 'content/presses' @{ id = $SportPressId; name = $Data.sportPress }) 'sport press' | Out-Null
# Each category stands for a Taxonomies term: that term is the category's section page on the site (/en/local).
Wait-Until { (Api GET 'taxonomies/schemes').Status -eq 200 } 'Taxonomies' 600 | Out-Null
$scheme = (Ok (Api POST 'taxonomies/schemes' @{ key = 'sections'; values = @{ name = 'Sections'; language = 'en' } }) 'sections scheme').Json
foreach ($key in 'local', 'econ', 'sport') {
    $c = $Data.categories.$key
    $scheme = (Ok (Api POST 'taxonomies/schemes/sections/terms' @{ version = $scheme.version; values = @{ name = $c.en } }) "term $key").Json
    $term = @($scheme.terms) | Where-Object name -eq $c.en
    Ok (Api POST 'content/categories' @{ id = $Cats[$key]; pressId = $CatPress[$key]; name = $c.en; nameEn = $c.en; nameAr = $c.ar; termId = $term.id }) "category $key" | Out-Null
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
& (Join-Path $PSScriptRoot 'service-grants.ps1')
Ok (Api POST 'shifts/roles' @{ key = 'writer'; nameEn = 'Writer'; nameAr = ([string]::Join('', [char[]](0x643, 0x627, 0x62A, 0x628))); permissions = @('content.author'); isLead = $false }) 'writer role' | Out-Null
# The role that reviews in the run workflows: their "Assign a reviewer" step asks for a shift role "reviewer".
Ok (Api POST 'shifts/roles' @{ key = 'reviewer'; nameEn = $Data.reviewerRole.en; nameAr = $Data.reviewerRole.ar; permissions = @('content.review', 'content.richtext.full'); isLead = $false }) 'reviewer role' | Out-Null
# The sport desk's head: workflow and NewsRoom rights for the sport press only.
foreach ($p in 'workflow.view', 'workflow.design', 'workflow.run', 'newsroom.manage') {
    Ok (Api POST 'identity/grants' @{ userId = $subs.sportlead; permission = $p; scope = "press:$SportPressId" }) "sport press grant $p" | Out-Null
}
# Content shows a post's run timeline and diagram only to someone who may see the post, and a workflow grant is no
# Content right. content.return is the smallest seeing right step 4c was checked with; for the sport press only.
Ok (Api POST 'identity/grants' @{ userId = $subs.sportlead; permission = 'content.return'; scope = "press:$SportPressId" }) 'sport press post right' | Out-Null
# Open bug: the Manager position alone cannot plan shifts.
Ok (Api POST 'identity/grants' @{ userId = $subs.manager; permission = 'org.read'; scope = 'tenant' }) 'manager grant' | Out-Null
# Open bug: "My shifts" needs shifts.view before anyone can check in from the screen.
foreach ($k in 'writer', 'editor', 'desk', 'reviewer') { Ok (Api POST 'identity/grants' @{ userId = $subs[$k]; permission = 'shifts.view'; scope = 'tenant' }) "shifts.view for $k" | Out-Null }
Ok (Api POST 'newsroom/routing-rules' @{ contentKind = 'block.text'; unitId = $local.id }) 'routing rule' | Out-Null

Step 'Processing times (a section''s own time wins over its press''s)'
Ok (Api PUT "content/presses/$PressId/processing-time" @{ minutes = 2880 }) 'press processing time' | Out-Null
Ok (Api PUT "content/presses/$SportPressId/processing-time" @{ minutes = 720 }) 'sport press processing time' | Out-Null
# Each section's time is set by that section's manager. The sport desk's one minute makes an overdue task to look at.
Ok (Api PUT "content/presses/$PressId/sections/$($local.id)/processing-time" @{ minutes = 4320 } -as manager) 'local section processing time' | Out-Null
Ok (Api PUT "content/presses/$SportPressId/sections/$($sport.id)/processing-time" @{ minutes = 1 } -as sportlead) 'sport section processing time' | Out-Null

Step 'Workflows each press can choose at approval'
# The sport press's own workflow: a copy of the shipped one, labelled for that press.
$shippedFile = Join-Path $root 'Module.Elsa\src\WebApi.Modules.Elsa.Infrastructure\Shipped\Workflows\newsroom-run-post-v1.json'
$shipped = Get-Content $shippedFile -Raw -Encoding UTF8 | ConvertFrom-Json
$copy = @{ definitionId = 'sport-run-post'; name = 'Sport post (decisions)'; root = $shipped.root; customProperties = @{ 'softsquare.press' = $SportPressId } }
Ok (Api POST 'elsa/elsa/api/workflow-definitions' @{ model = $copy; publish = $true }) 'sport press workflow' | Out-Null
function Add-PostWorkflow($key, $definition, [int] $version, $pressId, [bool] $isDefault) {
    $name = $Data.workflows.$key
    $body = @{ postKind = $PostKind; pressId = $pressId; definitionId = $definition; definitionVersion = $version; name = $name.en; nameAr = $name.ar; isDefault = $isDefault }
    return (Ok (Api POST 'newsroom/post-workflows' $body) "post workflow $key").Json.id
}
$workflows = @{
    classic   = Add-PostWorkflow 'classic' 'newsroom-post' 2 $null $true                 # for every press
    decisions = Add-PostWorkflow 'decisions' 'newsroom-run-post' 1 $PressId $true        # Akhbar Al-Mahrousa only
    sport     = Add-PostWorkflow 'sport' 'sport-run-post' 1 $SportPressId $true          # Mahrousa Sport only
}

$state = [pscustomobject]@{ org = $org.id; local = $local.id; econ = $econ.id; sport = $sport.id; press = $PressId; sportPress = $SportPressId; postKind = $PostKind; subs = $subs; seeded = $false }
$state | ConvertTo-Json -Depth 6 | Set-Content $statePath -Encoding UTF8
Step 'The team goes on shift'
& (Join-Path $PSScriptRoot 'shift.ps1')

Step 'Keyword vocabulary (Keywords)'
$Vocabulary = Get-Content (Join-Path $PSScriptRoot 'keywords.json') -Raw -Encoding UTF8 | ConvertFrom-Json
Wait-Until { (Api GET 'keywords/concepts?pageSize=1').Status -eq 200 } 'Keywords' 300 | Out-Null
$conceptIds = @{}
foreach ($c in $Vocabulary.concepts) {
    $labels = @(@{ language = 'en'; text = $c.en; kind = 'Preferred' }, @{ language = 'ar'; text = $c.ar; kind = 'Preferred' })
    foreach ($a in $c.alt) { $labels += @{ language = 'en'; text = $a; kind = 'Alternate' } }
    foreach ($h in $c.hidden) { $labels += @{ language = 'en'; text = $h; kind = 'Hidden' } }
    $body = @{ type = $c.type; slug = $c.slug; labels = $labels }
    if ($c.description) { $body.description = $c.description }
    $conceptIds[$c.slug] = [string](Ok (Api POST 'keywords/concepts' $body) "concept $($c.slug)").Json.id
}
Write-Host "  $($conceptIds.Count) concepts"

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
        content = @{ headline = $story.en.title; description = $story.en.summary; image = $image; author = @($story.author); datePublished = [DateTimeOffset]::UtcNow.AddDays(-$story.daysAgo).ToString('o')
            keywords = @($Vocabulary.stories.($story.slug) | ForEach-Object { $conceptIds[$_] }) }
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
    $order = if ($story.slug -eq 'library-late-hours') { 'prop:description', 'items', 'prop:image', 'prop:author', 'prop:datePublished' } else { 'prop:image', 'prop:description', 'prop:author', 'prop:datePublished', 'items' }
    foreach ($part in $order) {
        $list += @{ part = $part; regionId = 'main'; order = $n; hidden = $false; tokens = @{} }; $n++
    }
    $mobile.placements = $list
    $design = Ok (Api PUT "contentdesigner/posts/$($post.id)/design/views/mobile" @{ version = $design.Json.version; design = $mobile }) 'arrange design'
    $design = Ok (Api GET "contentdesigner/posts/$($post.id)/design") 'read design'
    Ok (Api POST "contentdesigner/posts/$($post.id)/design/publish" @{ version = $design.Json.version }) 'publish design' | Out-Null
    # Two of the layouts become document templates that new designs of the kind can start from.
    $template = @{ 'corniche-festival' = @('Picture-led story', 'Big picture first, then summary, byline, date and text.', $true)
        'library-late-hours' = @('Text-first brief', 'Summary and text first; the picture follows.', $false) }[$story.slug]
    if ($template) {
        $t = Api POST "contentdesigner/posts/$($post.id)/design/save-as-template" @{ name = $template[0]; description = $template[1]; makeDefault = $template[2] }
        if ($t.Status -ge 300) { Write-Warning "Template $($template[0]): $(Show $t 500)" }
    }
    $publicStories += [pscustomobject]@{ title = $story.en.title; titleAr = $story.ar.title; slug = $story.slug; postId = $post.id }
    Write-Host "  published: $($story.en.title)"
}

Step 'Shared files (Storage)'
& (Join-Path $PSScriptRoot 'seed-files.ps1') -ImageDir $imageDir -Subs $subs

Step 'Newsroom work at every stage'
function New-Proposal($item) {
    $category = if ($item.category) { $item.category } else { 'local' }
    $unit = @{ local = $local.id; econ = $econ.id; sport = $sport.id }[$category]
    $r = Ok (Api POST 'newsroom/proposals' @{ unitId = $unit; values = @{ title = $item.title; body = $item.body }; suggestedCategories = @($Cats[$category]) } -as reporter) "proposal $($item.title)"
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
function Approve-Proposal($proposal, [string] $category, $sectionId, [int] $workflowId) {
    $fresh = (Ok (Api GET "newsroom/proposals/$($proposal.id)" -as moderator) 'read proposal').Json
    $line = @{ postKind = $PostKind; sectionId = $sectionId; categories = @($Cats[$category]); workflowId = $workflowId }
    Ok (Api POST "newsroom/proposals/$($proposal.id)/approve" @{ version = $fresh.version; projects = @($line) } -as moderator) 'approve proposal' | Out-Null
}
function Wait-DraftPost([string] $title) { (Wait-Until { $x = Get-Project $title; if ($x.postId) { $x } } 'the draft post') }
function Add-Content2([int] $postId, [string] $category, [string] $body) {
    $text = @{ nodeId = 'text1'; postKind = 'block.text'; schemaId = 'block.text'; schemaVersion = 1; content = @{ text = $body }; style = @{}; children = @() }
    return (Ok (Api POST 'content/contents' @{ categoryId = $Cats[$category]; values = $text; postId = $postId; postVersion = (Get-Post $postId).version } -as moderator) 'content item').Json
}
$projects = @()
foreach ($item in $Data.newsroom) {
    Write-Host "  $($item.title) -> $($item.key)"
    $p = New-Proposal $item
    Approve-Proposal $p $item.category $local.id $workflows.classic
    $project = Wait-Project $item.title 'InProduction'
    $postId = (Wait-DraftPost $item.title).postId
    $content = Add-Content2 $postId $item.category $item.text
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
$sportQueued = [pscustomobject]@{ category = 'sport'; title = $Data.sportQueue.title; body = $Data.sportQueue.body }
New-Proposal $sportQueued | Out-Null; Write-Host "  $($sportQueued.title) -> waiting for moderation (Mahrousa Sport)"

Step 'Workflow runs with decisions'
# Approved and given their contents while the switch is still off: the runs wait at "File the post", so every content
# is there before "Produce the contents" looks for them.
$runs = [ordered]@{}
foreach ($item in $Data.flows) {
    Approve-Proposal (New-Proposal $item) 'local' $local.id $workflows.decisions
    $project = Wait-DraftPost $item.title
    $content = Add-Content2 $project.postId 'local' $item.text
    $runs[$item.key] = [pscustomobject]@{ key = $item.key; title = $item.title; projectId = $project.id; postId = $project.postId; contentId = $content.id; publicId = (Get-Post $project.postId).publicId }
}
$late = [pscustomobject]@{ category = 'sport'; title = $Data.overdue.title; body = $Data.overdue.body }
Approve-Proposal (New-Proposal $late) 'sport' $sport.id $workflows.sport
$project = Wait-DraftPost $late.title
$runs['overdue'] = [pscustomobject]@{ key = 'overdue'; title = $late.title; projectId = $project.id; postId = $project.postId; contentId = $null; publicId = (Get-Post $project.postId).publicId }

# Content's per-tenant workflow switch is OFF by default, and stays off for every other tenant. This demo turns it on for
# acme only, because a run workflow waits at its first step while it is off. demo.ps1 switch-off turns it off again.
Write-Host '  turning the workflow switch ON for acme (development demo only)'
Ok (Api PUT 'content/workflow-settings' @{ commandsOnly = $true }) 'workflow switch' | Out-Null

function Get-Decision([string] $as, [string] $title) {
    $r = Api GET 'my-work?take=200' -as $as
    @($r.Json.items) | Where-Object { $_.item.type -eq 'decision' -and $_.title -like "*$title*" } | Select-Object -First 1
}
function Wait-Decision([string] $as, [string] $title) { Wait-Until { Get-Decision $as $title } "a decision task for $as on '$title'" 300 }

foreach ($key in 'locked', 'decision', 'approve') {
    $run = $runs[$key]
    Write-Host "  $($run.title) -> $key"
    Wait-Until { $c = Get-Item2 $run.contentId; $c.stage -eq 'assigned' -and $c.assigneeId -eq $subs.writer } 'the run to give the content to the writer' 300 | Out-Null
    Invoke-Item $run.contentId 'start' 'writer'
    if ($key -eq 'locked') {
        $l = Ok (Api POST "content/contents/$($run.contentId)/lock" @{ postId = $run.postId } -as writer) 'content lock'
        if (-not $l.Json.applies) { throw "The lock does not apply: $($l.Text)" }
        $state = Get-Content $statePath -Raw -Encoding UTF8 | ConvertFrom-Json
        $state | Add-Member -NotePropertyName locked -NotePropertyValue ([pscustomobject]@{ contentId = $run.contentId; postId = $run.postId }) -Force
        $state | ConvertTo-Json -Depth 6 | Set-Content $statePath -Encoding UTF8
        continue
    }
    Invoke-Item $run.contentId 'submit' 'writer'
    Invoke-Item $run.contentId 'review' 'desk'
    Invoke-Item $run.contentId 'accept' 'desk'
    $handIn = Wait-Decision 'moderator' $run.title
    if ($key -eq 'approve') {
        Ok (Api POST "elsa/decisions/$($handIn.item.id)/answer" @{ choice = 'hand-in' } -as moderator) 'hand in' | Out-Null
        Wait-Until { $x = Get-Post $run.postId; $x.state -eq 'InReview' -and $x.assigneeId -eq $subs.reviewer } 'the run to assign the reviewer' 300 | Out-Null
        Wait-Decision 'reviewer' $run.title | Out-Null
    }
}
Write-Host "  $($runs['overdue'].title) -> overdue"
Wait-Decision 'moderator' $runs['overdue'].title | Out-Null

Step 'Done'
$state = Get-Content $statePath -Raw -Encoding UTF8 | ConvertFrom-Json
$state | Add-Member -NotePropertyName publicStories -NotePropertyValue $publicStories -Force
$state | Add-Member -NotePropertyName projects -NotePropertyValue $projects -Force
$state | Add-Member -NotePropertyName runs -NotePropertyValue @($runs.Values) -Force
$state.seeded = $true
$state | ConvertTo-Json -Depth 6 | Set-Content $statePath -Encoding UTF8
