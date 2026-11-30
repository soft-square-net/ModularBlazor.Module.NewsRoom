# The newsroom's shared files in Storage (DEVELOPMENT ONLY): a folder tree with pictures, press releases (one with two
# versions), a brand kit, and a folder shared with the writer and the desk. Fictional content only. Run by seed.ps1.
param([Parameter(Mandatory)] [string] $ImageDir, [Parameter(Mandatory)] $Subs)
. (Join-Path $PSScriptRoot 'common.ps1')
function Ok($r, [string] $what) { if ($r.Status -ge 300) { throw "$what failed: $(Show $r 900)" }; return $r }

$work = Join-Path $PSScriptRoot '.data\files'
New-Item -ItemType Directory -Force $work | Out-Null

function New-Folder($parentId, [string] $name) { (Ok (Api POST 'storage/folders' @{ parentId = $parentId; name = $name; numberIfTaken = $false }) "folder $name").Json }
function Send-File($folderId, [string] $file, [string] $type, [string] $conflict = 'Fail') {
    $name = Split-Path $file -Leaf
    $u = (Ok (Api POST 'storage/uploads' @{ folderId = $folderId; name = $name; size = (Get-Item $file).Length; contentType = $type; conflict = $conflict }) "upload $name").Json
    $code = & curl.exe -s -o NUL -w "%{http_code}" -X PUT -H "Authorization: Bearer $(Token admin)" -H 'X-Tenant: acme' -F "chunk=@$file;type=$type" "$($Gateway)api/storage/uploads/$($u.id)/chunks?offset=0"
    if ([int]$code -ge 300) { throw "Uploading $file failed ($code)." }
    return (Ok (Api POST "storage/uploads/$($u.id)/complete") "complete $name").Json
}
function Write-Text([string] $name, [string] $text) {
    $path = Join-Path $work $name
    [System.IO.File]::WriteAllText($path, $text, (New-Object System.Text.UTF8Encoding($false)))
    return $path
}

$roots = (Ok (Api GET 'storage/roots') 'storage roots').Json
$newsroom = New-Folder $roots.files.id 'Newsroom'
$photos = New-Folder $newsroom.id 'Photo desk'
$releases = New-Folder $newsroom.id 'Press releases'
$brand = New-Folder $newsroom.id 'Brand kit'
$archive = New-Folder $newsroom.id 'Archive'
New-Folder $archive.id '2025' | Out-Null

foreach ($art in 'festival', 'ferry', 'library', 'football') {
    Send-File $photos.id (Join-Path $ImageDir "$art.png") 'image/png' | Out-Null
}

# A press release with two versions: the timetable was corrected after it was first filed.
$timetable = Write-Text 'ferry-timetable.txt' "Corniche Ferries (fictional) - press release`r`n`r`nElectric ferries join the morning route from Monday.`r`nFirst departure: 06:30 from the Eastern Harbour.`r`n"
Send-File $releases.id $timetable 'text/plain' | Out-Null
$timetable = Write-Text 'ferry-timetable.txt' "Corniche Ferries (fictional) - press release (corrected)`r`n`r`nElectric ferries join the morning route from Monday.`r`nFirst departure: 06:15 from the Eastern Harbour (corrected from 06:30).`r`n"
Send-File $releases.id $timetable 'text/plain' 'Replace' | Out-Null
Send-File $releases.id (Write-Text 'library-opening-hours.txt' "Raml Public Library (fictional)`r`n`r`nFrom next month the library stays open until 22:00 on weekdays.`r`n") 'text/plain' | Out-Null

# The brand kit: a simple logo and the house style notes.
Add-Type -AssemblyName System.Drawing
$logo = Join-Path $work 'akhbar-al-mahrousa-logo.png'
$bitmap = New-Object System.Drawing.Bitmap(800, 300)
$g = [System.Drawing.Graphics]::FromImage($bitmap)
$g.SmoothingMode = 'AntiAlias'; $g.TextRenderingHint = 'AntiAlias'
$g.Clear([System.Drawing.ColorTranslator]::FromHtml('#14557B'))
$g.FillEllipse((New-Object System.Drawing.SolidBrush([System.Drawing.ColorTranslator]::FromHtml('#FFB703'))), 40, 60, 180, 180)
$g.DrawString('Akhbar Al-Mahrousa', (New-Object System.Drawing.Font('Segoe UI', 40, [System.Drawing.FontStyle]::Bold)), [System.Drawing.Brushes]::White, 250, 110)
$bitmap.Save($logo, [System.Drawing.Imaging.ImageFormat]::Png); $g.Dispose(); $bitmap.Dispose()
Send-File $brand.id $logo 'image/png' | Out-Null
Send-File $brand.id (Write-Text 'house-style.txt' "Akhbar Al-Mahrousa house style (demo)`r`n`r`n- Headlines: sentence case, at most 70 characters.`r`n- Arabic and English editions are written, not machine translated.`r`n- Every picture needs alternative text and a credit.`r`n") 'text/plain' | Out-Null

# The photo desk is shared with the writer (edit) and the desk (view). Storage knows a person once they have opened Files.
foreach ($who in 'writer', 'desk') { Api GET 'storage/roots' -as $who | Out-Null }
$s = Api POST "storage/items/$($photos.id)/sharing/people" @{ userIds = @($Subs.writer); access = 'Edit' }
if ($s.Status -ge 300) { Write-Warning "Sharing the photo desk with the writer: $(Show $s 400)" }
$s = Api POST "storage/items/$($photos.id)/sharing/people" @{ userIds = @($Subs.desk); access = 'View' }
if ($s.Status -ge 300) { Write-Warning "Sharing the photo desk with the desk: $(Show $s 400)" }
Write-Host '  Files > Newsroom: Photo desk (shared), Press releases (one with two versions), Brand kit, Archive'
