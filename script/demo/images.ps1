# Draws the demo's story pictures (simple illustrations, 1600x900) with System.Drawing. No downloads, no real photos.
param([Parameter(Mandatory)] [string] $OutDir)
Add-Type -AssemblyName System.Drawing
New-Item -ItemType Directory -Force $OutDir | Out-Null
function Color([string] $hex) { [System.Drawing.ColorTranslator]::FromHtml($hex) }
function Brush([string] $hex) { New-Object System.Drawing.SolidBrush((Color $hex)) }
function Box($g, $hex, $x, $y, $w, $h) { $g.FillRectangle((Brush $hex), [single]$x, [single]$y, [single]$w, [single]$h) }
function Dot($g, $hex, $x, $y, $d) { $g.FillEllipse((Brush $hex), [single]$x, [single]$y, [single]$d, [single]$d) }
function Shape($g, $hex, [int[]] $xy) {
    $points = for ($i = 0; $i -lt $xy.Count; $i += 2) { New-Object System.Drawing.Point($xy[$i], $xy[$i + 1]) }
    $g.FillPolygon((Brush $hex), [System.Drawing.Point[]]$points)
}
function Picture([string] $name, [string] $top, [string] $bottom, [scriptblock] $draw) {
    $bitmap = New-Object System.Drawing.Bitmap(1600, 900)
    $g = [System.Drawing.Graphics]::FromImage($bitmap)
    $g.SmoothingMode = 'AntiAlias'
    $area = New-Object System.Drawing.Rectangle(0, 0, 1600, 900)
    $sky = New-Object System.Drawing.Drawing2D.LinearGradientBrush($area, (Color $top), (Color $bottom), [single]90)
    $g.FillRectangle($sky, $area)
    & $draw $g
    $bitmap.Save((Join-Path $OutDir "$name.png"), [System.Drawing.Imaging.ImageFormat]::Png)
    $g.Dispose(); $bitmap.Dispose()
}
function Water($g, $y) {
    Box $g '#14557B' 0 $y 1600 (900 - $y)
    foreach ($row in 0..4) { foreach ($i in 0..9) { Box $g '#2B7CA8' ($i * 180 + ($row % 2) * 80) ($y + 40 + $row * 45) 90 8 } }
}
function Skyline($g, $hex, $base) {
    $x = 0
    foreach ($h in 190, 260, 150, 320, 210, 280, 170, 240, 200, 300) { Box $g $hex $x ($base - $h) 150 $h; $x += 165 }
}

Picture 'festival' '#1B1F4B' '#E4725B' {
    param($g)
    Skyline $g '#2A2D5E' 640
    foreach ($i in 0..15) { Dot $g (@('#FFD166', '#EF476F', '#06D6A0')[$i % 3]) (60 + $i * 100) (170 + 60 * [Math]::Sin($i / 1.7)) 44 }
    Water $g 640
    Shape $g '#F4F1DE' @(560, 660, 1040, 660, 970, 740, 630, 740)
    Box $g '#F4F1DE' 790 440 16 220
    Shape $g '#EF476F' @(806, 450, 1000, 640, 806, 640)
}
Picture 'ferry' '#BDE0FE' '#FDF0D5' {
    param($g)
    Dot $g '#FFB703' 1240 110 170
    Skyline $g '#8EAFC2' 560
    Water $g 560
    Shape $g '#FFFFFF' @(350, 600, 1250, 600, 1140, 730, 440, 730)
    Box $g '#0A9396' 480 500 640 100
    foreach ($i in 0..6) { Box $g '#E9F5F5' (510 + $i * 85) 522 55 48 }
    Box $g '#005F73' 640 430 260 70
}
Picture 'library' '#264653' '#2A9D8F' {
    param($g)
    Shape $g '#E9C46A' @(380, 290, 800, 120, 1220, 290)
    Box $g '#F4F1DE' 420 290 760 450
    foreach ($i in 0..4) { Box $g '#F4A261' (480 + $i * 140) 360 80 300; Box $g '#FFE8A3' (495 + $i * 140) 380 50 260 }
    Box $g '#E9C46A' 360 740 880 40
    Box $g '#1D3557' 0 780 1600 120
    Dot $g '#F4F1DE' 160 110 110
}
Picture 'football' '#8ECAE6' '#D9F0A3' {
    param($g)
    Box $g '#2D6A4F' 0 520 1600 380
    foreach ($i in 0..7) { Box $g '#40916C' ($i * 220) 520 110 380 }
    Box $g '#FFFFFF' 430 250 740 18
    Box $g '#FFFFFF' 430 250 18 380
    Box $g '#FFFFFF' 1152 250 18 380
    foreach ($i in 1..11) { Box $g '#E5E5E5' (448 + $i * 60) 268 4 362 }
    foreach ($i in 1..5) { Box $g '#E5E5E5' 448 (268 + $i * 60) 704 4 }
    Dot $g '#FFFFFF' 720 600 160
    Shape $g '#1D1D1D' @(800, 645, 835, 672, 822, 715, 778, 715, 765, 672)
}
