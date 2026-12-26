$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

function New-RoundPath([float]$x,[float]$y,[float]$width,[float]$height,[float]$radius) {
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $diameter = $radius * 2
    $path.AddArc($x,$y,$diameter,$diameter,180,90)
    $path.AddArc(($x+$width-$diameter),$y,$diameter,$diameter,270,90)
    $path.AddArc(($x+$width-$diameter),($y+$height-$diameter),$diameter,$diameter,0,90)
    $path.AddArc($x,($y+$height-$diameter),$diameter,$diameter,90,90)
    $path.CloseFigure()
    return $path
}

function Render-Icon([int]$size) {
    $bitmap = New-Object System.Drawing.Bitmap($size,$size,[System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
    $graphics.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $graphics.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $graphics.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $graphics.ScaleTransform([single]($size / 256.0),[single]($size / 256.0))

    $bounds = New-Object System.Drawing.RectangleF(8,8,240,240)
    $tile = New-RoundPath 8 8 240 240 46
    $background = New-Object System.Drawing.Drawing2D.LinearGradientBrush($bounds,[System.Drawing.Color]::FromArgb(255,5,16,34),[System.Drawing.Color]::FromArgb(255,19,48,77),42)
    $graphics.FillPath($background,$tile)
    $graphics.DrawPath((New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(255,58,101,132),2.2)),$tile)

    $inner = New-RoundPath 16 16 224 224 39
    $graphics.DrawPath((New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(70,138,219,246),1.4)),$inner)

    $heights = @(19,30,47,66,91,63,39,54,32,20)
    $barBrush = New-Object System.Drawing.Drawing2D.LinearGradientBrush((New-Object System.Drawing.RectangleF(0,82,1,92)),[System.Drawing.Color]::FromArgb(255,126,247,255),[System.Drawing.Color]::FromArgb(255,42,158,211),90)
    for ($i=0; $i -lt $heights.Length; $i++) {
        $x = 34 + ($i * 14)
        $height = $heights[$i]
        $y = 128 - ($height / 2)
        $bar = New-RoundPath $x $y 9 $height 4.5
        $graphics.FillPath($barBrush,$bar)
        $graphics.DrawPath((New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(90,196,255,255),0.8)),$bar)
        $bar.Dispose()
    }

    $glow = New-Object System.Drawing.Drawing2D.GraphicsPath
    $glow.AddPolygon([System.Drawing.PointF[]]@((New-Object System.Drawing.PointF(180,92)),(New-Object System.Drawing.PointF(232,128)),(New-Object System.Drawing.PointF(180,164))))
    $graphics.FillPath((New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(42,105,236,255))),$glow)
    $play = New-Object System.Drawing.Drawing2D.GraphicsPath
    $play.AddPolygon([System.Drawing.PointF[]]@((New-Object System.Drawing.PointF(187,103)),(New-Object System.Drawing.PointF(222,128)),(New-Object System.Drawing.PointF(187,153))))
    $graphics.FillPath((New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255,239,250,255))),$play)

    $memory = New-Object System.IO.MemoryStream
    $bitmap.Save($memory,[System.Drawing.Imaging.ImageFormat]::Png)
    $result = $memory.ToArray()
    $memory.Dispose();$graphics.Dispose();$bitmap.Dispose();$background.Dispose();$barBrush.Dispose();$tile.Dispose();$inner.Dispose();$glow.Dispose();$play.Dispose()
    return ,$result
}

$root = Split-Path -Parent $PSScriptRoot
$iconDirectory = Join-Path $root 'icons'
New-Item -ItemType Directory -Force $iconDirectory | Out-Null
$sizes = @(16,24,32,48,64,128,256)
$images = @()
foreach ($size in $sizes) { $images += ,(Render-Icon $size) }

$stream = New-Object System.IO.MemoryStream
$writer = New-Object System.IO.BinaryWriter($stream)
$writer.Write([UInt16]0);$writer.Write([UInt16]1);$writer.Write([UInt16]$sizes.Length)
$offset = 6 + (16 * $sizes.Length)
for ($i=0; $i -lt $sizes.Length; $i++) {
    $size = $sizes[$i];$image = $images[$i]
    $dimension = if ($size -eq 256) { 0 } else { $size }
    $writer.Write([Byte]$dimension);$writer.Write([Byte]$dimension);$writer.Write([Byte]0);$writer.Write([Byte]0)
    $writer.Write([UInt16]1);$writer.Write([UInt16]32);$writer.Write([UInt32]$image.Length);$writer.Write([UInt32]$offset)
    $offset += $image.Length
}
foreach ($image in $images) { $writer.Write([Byte[]]$image) }
$writer.Flush()
[System.IO.File]::WriteAllBytes((Join-Path $iconDirectory 'wow-player.ico'),$stream.ToArray())
[System.IO.File]::WriteAllBytes((Join-Path $iconDirectory 'wow-player.png'),$images[$images.Length-1])
$writer.Dispose();$stream.Dispose()
Write-Output "Created icons/wow-player.ico and icons/wow-player.png"
