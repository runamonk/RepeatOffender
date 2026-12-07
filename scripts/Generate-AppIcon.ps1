$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$assetDirectory = Join-Path $PSScriptRoot '../src/RepeatOffender/Assets'

# The suspect: a clipboard with angry eyes and red dripping off the paper. Made to read in the tray at
# 16 pixels: it fills the square, has few shapes and thick lines, and is drawn at each size instead of
# shrunk from a big one. Coordinates are on a 32 by 32 grid.

function New-Color($hex) { [Drawing.ColorTranslator]::FromHtml($hex) }

function New-RoundedRect([single]$x, [single]$y, [single]$width, [single]$height, [single]$radius) {
    $path = [Drawing.Drawing2D.GraphicsPath]::new()
    $diameter = 2 * $radius
    $path.AddArc($x, $y, $diameter, $diameter, 180, 90)
    $path.AddArc(($x + $width - $diameter), $y, $diameter, $diameter, 270, 90)
    $path.AddArc(($x + $width - $diameter), ($y + $height - $diameter), $diameter, $diameter, 0, 90)
    $path.AddArc($x, ($y + $height - $diameter), $diameter, $diameter, 90, 90)
    $path.CloseFigure()
    $path
}

function Draw-Shape($graphics, $path, $fill, $line, [single]$width) {
    $brush = [Drawing.SolidBrush]::new((New-Color $fill))
    $graphics.FillPath($brush, $path)
    $brush.Dispose()
    if ($line) {
        $pen = [Drawing.Pen]::new((New-Color $line), $width)
        $pen.LineJoin = [Drawing.Drawing2D.LineJoin]::Round
        $graphics.DrawPath($pen, $path)
        $pen.Dispose()
    }
    $path.Dispose()
}

function New-Polygon([single[]]$xy) {
    $points = for ($i = 0; $i -lt $xy.Count; $i += 2) { [Drawing.PointF]::new($xy[$i], $xy[$i + 1]) }
    $path = [Drawing.Drawing2D.GraphicsPath]::new()
    $path.AddPolygon([Drawing.PointF[]]$points)
    $path
}

$ink = '#282A36'
$red = '#FF5555'

function Draw-Icon($size) {
    $bitmap = [Drawing.Bitmap]::new($size, $size)
    $g = [Drawing.Graphics]::FromImage($bitmap)
    $g.SmoothingMode = [Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.PixelOffsetMode = [Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $g.ScaleTransform($size / 32, $size / 32)

    # Board, paper and clip, as big as the square allows.
    Draw-Shape $g (New-RoundedRect 3 4 26 26 4) '#D19A66' $ink 2.5
    Draw-Shape $g (New-RoundedRect 7 9 18 17 1) '#F8F8F2' $null 0
    Draw-Shape $g (New-RoundedRect 10 1.5 12 6.5 2) '#6272A4' $ink 2.5

    # Angry eyes, slanting down toward the middle. Big enough to survive 16 pixels.
    Draw-Shape $g (New-Polygon 8,12,15,15.5,15,19.5,8,17) $ink $null 0
    Draw-Shape $g (New-Polygon 24,12,17,15.5,17,19.5,24,17) $ink $null 0

    # Red dripping off the bottom of the paper, horror-poster style. It's only paste. Probably.
    $drips = @(@(8, 4, 28.5), @(14, 4.5, 31), @(20.5, 3.5, 27.5))
    foreach ($d in $drips) { Draw-Shape $g (New-RoundedRect $d[0] 22 $d[1] ($d[2] - 22) ($d[1] / 2)) $red $ink 1.5 }
    $cover = [Drawing.SolidBrush]::new((New-Color $red))
    $g.FillRectangle($cover, 7, 21, 18, 5)
    foreach ($d in $drips) { $g.FillRectangle($cover, ($d[0] + 0.75), 21, ($d[1] - 1.5), 6) }
    $cover.Dispose()

    $g.Dispose()
    $bitmap
}

# 16-48 covers the tray at every scaling; the rest are for Explorer, Alt+Tab and the like.
$sizes = @(16, 20, 24, 28, 30, 32, 36, 40, 48, 60, 64, 72, 80, 96, 128, 256)
$frames = @()
foreach ($size in $sizes) {
    $bitmap = Draw-Icon $size
    if ($size -eq 256) { $bitmap.Save((Join-Path $assetDirectory 'RepeatOffender.png'), [Drawing.Imaging.ImageFormat]::Png) }
    $stream = [IO.MemoryStream]::new()
    $bitmap.Save($stream, [Drawing.Imaging.ImageFormat]::Png)
    $frames += ,$stream.ToArray()
    $stream.Dispose(); $bitmap.Dispose()
}

$file = [IO.File]::Create((Join-Path $assetDirectory 'RepeatOffender.ico'))
$writer = [IO.BinaryWriter]::new($file)
$writer.Write([uint16]0); $writer.Write([uint16]1); $writer.Write([uint16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $dimension = if ($sizes[$i] -eq 256) { 0 } else { $sizes[$i] }
    $writer.Write([byte]$dimension); $writer.Write([byte]$dimension)
    $writer.Write([byte]0); $writer.Write([byte]0)
    $writer.Write([uint16]1); $writer.Write([uint16]32)
    $writer.Write([uint32]$frames[$i].Length); $writer.Write([uint32]$offset)
    $offset += $frames[$i].Length
}
foreach ($frame in $frames) { $writer.Write([byte[]]$frame) }
$writer.Dispose()
Write-Output 'Generated RepeatOffender.png and RepeatOffender.ico (16-256px).'
