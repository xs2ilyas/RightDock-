param(
    [string]$Output = (Join-Path (Split-Path $PSScriptRoot -Parent) "Resources\RightDock.ico")
)

# Draws the green Right Dock mark (mint rounded square, dark ring and centre dot) and writes
# the multi-size icon used everywhere: the program file, Start menu, installer and the
# notification area (the tray loads the same file as an embedded resource). Every size is
# drawn on its own rather than scaled down, so the ring stays crisp at 16 px.

Add-Type -AssemblyName System.Drawing

$sizes = 16, 20, 24, 32, 40, 48, 64, 96, 128, 256

function New-RoundedPath([float]$x, [float]$y, [float]$width, [float]$height, [float]$radius) {
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $diameter = $radius * 2
    $path.AddArc($x, $y, $diameter, $diameter, 180, 90)
    $path.AddArc($x + $width - $diameter, $y, $diameter, $diameter, 270, 90)
    $path.AddArc($x + $width - $diameter, $y + $height - $diameter, $diameter, $diameter, 0, 90)
    $path.AddArc($x, $y + $height - $diameter, $diameter, $diameter, 90, 90)
    $path.CloseFigure()
    return $path
}

function New-MarkBitmap([int]$size) {
    $bitmap = New-Object System.Drawing.Bitmap $size, $size
    $g = [System.Drawing.Graphics]::FromImage($bitmap)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $g.Clear([System.Drawing.Color]::Transparent)

    # Small sizes fill more of the square and use a bolder ring so they read in the tray.
    $inset = if ($size -le 24) { 0.0 } else { $size * 0.04 }
    $tile = $size - 2 * $inset
    $radius = $tile * 0.30

    $body = New-RoundedPath $inset $inset $tile $tile $radius
    $start = New-Object System.Drawing.PointF $inset, $inset
    $end = New-Object System.Drawing.PointF ($inset + $tile), ($inset + $tile)
    $gradient = New-Object System.Drawing.Drawing2D.LinearGradientBrush $start, $end,
        ([System.Drawing.Color]::FromArgb(255, 0x2B, 0xE3, 0xAE)),
        ([System.Drawing.Color]::FromArgb(255, 0x14, 0xB3, 0x86))
    $g.FillPath($gradient, $body)

    $dark = [System.Drawing.Color]::FromArgb(255, 0x05, 0x23, 0x1A)
    $center = $size / 2.0
    $ringScale = if ($size -le 24) { 0.58 } else { 0.53 }
    $strokeScale = if ($size -le 24) { 0.115 } else { 0.08 }
    $dotScale = if ($size -le 24) { 0.20 } else { 0.17 }

    $ring = $tile * $ringScale
    $stroke = [Math]::Max(1.4, $tile * $strokeScale)
    $pen = New-Object System.Drawing.Pen $dark, $stroke
    $g.DrawEllipse($pen, [float]($center - $ring / 2), [float]($center - $ring / 2), [float]$ring, [float]$ring)

    $dot = $tile * $dotScale
    $brush = New-Object System.Drawing.SolidBrush $dark
    $g.FillEllipse($brush, [float]($center - $dot / 2), [float]($center - $dot / 2), [float]$dot, [float]$dot)

    $pen.Dispose(); $brush.Dispose(); $gradient.Dispose(); $body.Dispose(); $g.Dispose()
    return $bitmap
}

# Frames below 256 px are stored as classic 32-bit DIBs (BGRA plus an AND mask): every icon
# loader reads them, including System.Drawing.Icon, which the tray uses. 256 px is PNG.
function ConvertTo-DibBytes([System.Drawing.Bitmap]$bitmap) {
    $size = $bitmap.Width
    $stream = New-Object System.IO.MemoryStream
    $w = New-Object System.IO.BinaryWriter $stream

    $maskStride = [int]([Math]::Ceiling($size / 32.0) * 4)
    $w.Write([UInt32]40)
    $w.Write([Int32]$size)
    $w.Write([Int32]($size * 2))
    $w.Write([UInt16]1)
    $w.Write([UInt16]32)
    $w.Write([UInt32]0)
    $w.Write([UInt32]($size * $size * 4 + $maskStride * $size))
    $w.Write([Int32]0); $w.Write([Int32]0); $w.Write([UInt32]0); $w.Write([UInt32]0)

    for ($y = $size - 1; $y -ge 0; $y--) {
        for ($x = 0; $x -lt $size; $x++) {
            $c = $bitmap.GetPixel($x, $y)
            $w.Write([Byte]$c.B); $w.Write([Byte]$c.G); $w.Write([Byte]$c.R); $w.Write([Byte]$c.A)
        }
    }

    for ($y = $size - 1; $y -ge 0; $y--) {
        $row = New-Object byte[] $maskStride
        for ($x = 0; $x -lt $size; $x++) {
            if ($bitmap.GetPixel($x, $y).A -eq 0) { $row[[int][Math]::Floor($x / 8)] = $row[[int][Math]::Floor($x / 8)] -bor (0x80 -shr ($x % 8)) }
        }
        $w.Write($row)
    }

    $w.Flush()
    $bytes = $stream.ToArray()
    $w.Dispose()
    return ,$bytes
}

$images = @()
foreach ($size in $sizes) {
    $bitmap = New-MarkBitmap $size
    if ($size -ge 256) {
        $stream = New-Object System.IO.MemoryStream
        $bitmap.Save($stream, [System.Drawing.Imaging.ImageFormat]::Png)
        $bytes = $stream.ToArray()
        $stream.Dispose()
    } else {
        $bytes = ConvertTo-DibBytes $bitmap
    }
    $bitmap.Dispose()
    $images += [pscustomobject]@{ Size = $size; Bytes = $bytes }
}

$folder = Split-Path $Output -Parent
if (-not (Test-Path $folder)) { New-Item -ItemType Directory -Path $folder | Out-Null }
if (Test-Path $Output) { Remove-Item $Output -Force }

$file = [System.IO.File]::Create($Output)
$writer = New-Object System.IO.BinaryWriter $file

$writer.Write([UInt16]0)
$writer.Write([UInt16]1)
$writer.Write([UInt16]$images.Count)

$offset = 6 + (16 * $images.Count)
foreach ($image in $images) {
    $dimension = if ($image.Size -ge 256) { 0 } else { $image.Size }
    $writer.Write([Byte]$dimension)
    $writer.Write([Byte]$dimension)
    $writer.Write([Byte]0)
    $writer.Write([Byte]0)
    $writer.Write([UInt16]1)
    $writer.Write([UInt16]32)
    $writer.Write([UInt32]$image.Bytes.Length)
    $writer.Write([UInt32]$offset)
    $offset += $image.Bytes.Length
}

foreach ($image in $images) {
    $writer.Write($image.Bytes)
}

$writer.Dispose()
$file.Dispose()

Write-Output "Wrote $Output ($($images.Count) sizes)"
