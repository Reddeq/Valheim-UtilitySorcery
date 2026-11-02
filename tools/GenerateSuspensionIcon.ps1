param([string]$Output = (Join-Path $PSScriptRoot '../assets/ui/trance/modifiers/telekinesis/suspension.png'))
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
# Match the existing 128px white modifier glyphs. Supersampling preserves rounded
# caps and symmetry without adding texture or a painted background.
$scale = 4
$bitmap = [System.Drawing.Bitmap]::new(128 * $scale, 128 * $scale)
$graphics = [System.Drawing.Graphics]::FromImage($bitmap)
$pen = [System.Drawing.Pen]::new([System.Drawing.Color]::White, 6 * $scale)
$path = [System.Drawing.Drawing2D.GraphicsPath]::new()
$outputBitmap = [System.Drawing.Bitmap]::new(128, 128)
$outputGraphics = [System.Drawing.Graphics]::FromImage($outputBitmap)
try {
    $graphics.Clear([System.Drawing.Color]::Transparent)
    $graphics.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $pen.StartCap = $pen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
    $pen.LineJoin = [System.Drawing.Drawing2D.LineJoin]::Round
    $points = [System.Drawing.PointF[]]@(
        [System.Drawing.PointF]::new(42 * $scale, 23 * $scale),
        [System.Drawing.PointF]::new(86 * $scale, 23 * $scale),
        [System.Drawing.PointF]::new(114 * $scale, 69 * $scale),
        [System.Drawing.PointF]::new(14 * $scale, 69 * $scale))
    $path.AddPolygon($points)
    $graphics.DrawPath($pen, $path)
    foreach ($x in @(24, 64, 104)) { $graphics.DrawLine($pen, $x * $scale, 85 * $scale, $x * $scale, 109 * $scale) }
    $outputGraphics.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $outputGraphics.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $outputGraphics.DrawImage($bitmap, 0, 0, 128, 128)
    $outputBitmap.Save([System.IO.Path]::GetFullPath($Output), [System.Drawing.Imaging.ImageFormat]::Png)
}
finally {
    $outputGraphics.Dispose(); $outputBitmap.Dispose(); $path.Dispose()
    $pen.Dispose(); $graphics.Dispose(); $bitmap.Dispose()
}
