# Draws DropTune's icon (purple rounded square with a white down-arrow "drop" and tuning bars)
# and writes a multi-size .ico (PNG frames: 16, 24, 32, 48, 64, 256).
param([string]$Out = (Join-Path $PSScriptRoot '..\DropTune\Assets\DropTune.ico'))

Add-Type -AssemblyName System.Drawing

function New-Frame([int]$size) {
    $bmp = New-Object System.Drawing.Bitmap $size, $size
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'
    $g.Clear([System.Drawing.Color]::Transparent)

    $s = $size / 256.0
    # Rounded square background
    $r = 56 * $s; $pad = 8 * $s; $w = $size - 2 * $pad
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $path.AddArc($pad, $pad, 2 * $r, 2 * $r, 180, 90)
    $path.AddArc($pad + $w - 2 * $r, $pad, 2 * $r, 2 * $r, 270, 90)
    $path.AddArc($pad + $w - 2 * $r, $pad + $w - 2 * $r, 2 * $r, 2 * $r, 0, 90)
    $path.AddArc($pad, $pad + $w - 2 * $r, 2 * $r, 2 * $r, 90, 90)
    $path.CloseFigure()
    $rect = New-Object System.Drawing.RectangleF 0, 0, $size, $size
    $bg = New-Object System.Drawing.Drawing2D.LinearGradientBrush $rect, ([System.Drawing.Color]::FromArgb(124, 108, 255)), ([System.Drawing.Color]::FromArgb(70, 50, 220)), 45
    $g.FillPath($bg, $path)

    $white = [System.Drawing.Brushes]::White
    # Three tuning bars of different heights (left side)
    foreach ($bar in @(@(52, 150), @(88, 110), @(124, 130))) {
        $g.FillRectangle($white, [float]($bar[0] * $s), [float]($bar[1] * $s), [float](24 * $s), [float]((200 - $bar[1]) * $s))
    }
    # Down arrow "drop" (right side)
    $coords = @(172, 56), @(200, 56), @(200, 140), @(222, 140), @(186, 200), @(150, 140), @(172, 140)
    $pts = foreach ($c in $coords) { [System.Drawing.PointF]::new([float]($c[0] * $s), [float]($c[1] * $s)) }
    $g.FillPolygon($white, [System.Drawing.PointF[]]$pts)
    $g.Dispose()

    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
    return , $ms.ToArray()
}

$sizes = 16, 24, 32, 48, 64, 256
$frames = foreach ($sz in $sizes) { , (New-Frame $sz) }

New-Item -ItemType Directory -Force (Split-Path $Out) | Out-Null
$fs = [System.IO.File]::Create($Out)
$bw = New-Object System.IO.BinaryWriter $fs
$bw.Write([UInt16]0); $bw.Write([UInt16]1); $bw.Write([UInt16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $dim = if ($sizes[$i] -ge 256) { 0 } else { $sizes[$i] }
    $bw.Write([byte]$dim); $bw.Write([byte]$dim); $bw.Write([byte]0); $bw.Write([byte]0)
    $bw.Write([UInt16]1); $bw.Write([UInt16]32)
    $bw.Write([UInt32]$frames[$i].Length); $bw.Write([UInt32]$offset)
    $offset += $frames[$i].Length
}
foreach ($f in $frames) { $bw.Write($f) }
$bw.Close()
"Wrote $Out"
