# Renders assets\lumen.ico (multi-size PNG-compressed icon) for Lumen Debloat.
param(
    [string]$Out = (Join-Path $PSScriptRoot "..\assets\lumen.ico")
)
$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Drawing

function New-LogoBitmap([int]$size) {
    $bmp = New-Object System.Drawing.Bitmap $size, $size, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.Clear([System.Drawing.Color]::Transparent)
    $s = [float]$size
    $pad = $s * 0.04
    $x = $pad; $y = $pad; $w = $s - 2 * $pad; $h = $w

    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $r = $w * 0.28
    $d = $r * 2
    $path.AddArc($x, $y, $d, $d, 180, 90)
    $path.AddArc($x + $w - $d, $y, $d, $d, 270, 90)
    $path.AddArc($x + $w - $d, $y + $h - $d, $d, $d, 0, 90)
    $path.AddArc($x, $y + $h - $d, $d, $d, 90, 90)
    $path.CloseFigure()

    $rect = New-Object System.Drawing.RectangleF $x, $y, $w, $h
    $c1 = [System.Drawing.Color]::FromArgb(255, 108, 240, 206)
    $c2 = [System.Drawing.Color]::FromArgb(255, 74, 134, 255)
    $brush = New-Object System.Drawing.Drawing2D.LinearGradientBrush $rect, $c1, $c2, 55.0
    $g.FillPath($brush, $path)

    $state = $g.Save()
    $g.SetClip($path, [System.Drawing.Drawing2D.CombineMode]::Intersect)
    $glow = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(46, 255, 255, 255))
    $g.FillEllipse($glow, $x - $w * 0.25, $y - $h * 0.35, $w * 0.9, $h * 0.9)
    $g.Restore($state)

    $cx = $x + $w / 2.0; $cy = $y + $h / 2.0
    $o = $w * 0.29; $c = $w * 0.085
    $star = New-Object System.Drawing.Drawing2D.GraphicsPath
    $star.AddBezier([float]$cx, [float]($cy - $o), [float]($cx + $c), [float]($cy - $c), [float]($cx + $c), [float]($cy - $c), [float]($cx + $o), [float]$cy)
    $star.AddBezier([float]($cx + $o), [float]$cy, [float]($cx + $c), [float]($cy + $c), [float]($cx + $c), [float]($cy + $c), [float]$cx, [float]($cy + $o))
    $star.AddBezier([float]$cx, [float]($cy + $o), [float]($cx - $c), [float]($cy + $c), [float]($cx - $c), [float]($cy + $c), [float]($cx - $o), [float]$cy)
    $star.AddBezier([float]($cx - $o), [float]$cy, [float]($cx - $c), [float]($cy - $c), [float]($cx - $c), [float]($cy - $c), [float]$cx, [float]($cy - $o))
    $star.CloseFigure()
    $white = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(250, 255, 255, 255))
    $g.FillPath($white, $star)

    $white.Dispose(); $star.Dispose(); $glow.Dispose(); $brush.Dispose(); $path.Dispose(); $g.Dispose()
    return $bmp
}

$sizes = @(16, 20, 24, 32, 40, 48, 64, 128, 256)
$pngs = @()
foreach ($sz in $sizes) {
    $bmp = New-LogoBitmap $sz
    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $pngs += ,($ms.ToArray())
    $bmp.Dispose(); $ms.Dispose()
}

$dir = Split-Path -Parent $Out
if (-not (Test-Path $dir)) { New-Item -ItemType Directory -Path $dir | Out-Null }
$fs = [System.IO.File]::Create($Out)
$bw = New-Object System.IO.BinaryWriter $fs
$bw.Write([uint16]0)          # reserved
$bw.Write([uint16]1)          # type: icon
$bw.Write([uint16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $sz = $sizes[$i]
    $b = if ($sz -ge 256) { 0 } else { $sz }
    $bw.Write([byte]$b)
    $bw.Write([byte]$b)
    $bw.Write([byte]0)
    $bw.Write([byte]0)
    $bw.Write([uint16]1)
    $bw.Write([uint16]32)
    $bw.Write([uint32]$pngs[$i].Length)
    $bw.Write([uint32]$offset)
    $offset += $pngs[$i].Length
}
for ($i = 0; $i -lt $sizes.Count; $i++) { $bw.Write($pngs[$i]) }
$bw.Flush(); $bw.Dispose(); $fs.Dispose()
Write-Output ("Wrote " + (Resolve-Path $Out).Path + " (" + $sizes.Count + " sizes)")
