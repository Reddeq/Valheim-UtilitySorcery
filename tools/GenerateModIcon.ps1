# Reproduce the Mark illustration from SorceryUI.RenderMark / TranceInfoPanelView.Illustration.
# Reuse the existing UI artwork and tint; no new rune or logo geometry is introduced.
param([string]$Output = (Join-Path $PSScriptRoot '../icon.png'))
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$root = Split-Path -Parent $PSScriptRoot
$canvas = [Drawing.Bitmap]::new(1024, 1024, [Drawing.Imaging.PixelFormat]::Format32bppArgb)
$graphics = [Drawing.Graphics]::FromImage($canvas)
$graphics.SmoothingMode = [Drawing.Drawing2D.SmoothingMode]::AntiAlias
$graphics.InterpolationMode = [Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
$graphics.PixelOffsetMode = [Drawing.Drawing2D.PixelOffsetMode]::HighQuality
function Layer([string]$Path, [float]$Width, [float]$Height, [float]$Alpha = 1) {
    $image = [Drawing.Image]::FromFile((Join-Path $root $Path))
    $attributes = [Drawing.Imaging.ImageAttributes]::new()
    try {
        $matrix = [Drawing.Imaging.ColorMatrix]::new()
        $matrix.Matrix00 = 0.45; $matrix.Matrix11 = 0.36; $matrix.Matrix22 = 0.23
        $matrix.Matrix33 = $Alpha
        $attributes.SetColorMatrix($matrix)
        $destination = [Drawing.Rectangle]::new([int]((1024-$Width)/2), [int]((1024-$Height)/2), [int]$Width, [int]$Height)
        $graphics.DrawImage($image, $destination, 0, 0, $image.Width, $image.Height, [Drawing.GraphicsUnit]::Pixel, $attributes)
    } finally { $attributes.Dispose(); $image.Dispose() }
}
try {
    $graphics.Clear([Drawing.Color]::FromArgb(255,20,23,26))
    $panel = [Drawing.Image]::FromFile((Join-Path $root 'assets/ui/trance/backgrounds/panel.png'))
    try {
        # A square crop retains the existing stone grain instead of stretching the tall panel.
        $graphics.DrawImage($panel, [Drawing.Rectangle]::new(0,0,1024,1024), 0, 384, 768, 768, [Drawing.GraphicsUnit]::Pixel)
    } finally { $panel.Dispose() }
    $scale = 860.0 / 156.0
    Layer 'assets/ui/trance/rings/carved.png' 860 860
    Layer 'assets/ui/trance/effects/glow.png' (245*$scale) (170*$scale) 0.4
    Layer 'assets/textures/sorcerers_mark_t1.png' (100*$scale) (100*$scale)
    $graphics.Flush()
    $icon = [Drawing.Bitmap]::new(256,256,[Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $resizer = [Drawing.Graphics]::FromImage($icon)
    try {
        $resizer.InterpolationMode = [Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
        $resizer.PixelOffsetMode = [Drawing.Drawing2D.PixelOffsetMode]::HighQuality
        $resizer.DrawImage($canvas, [Drawing.Rectangle]::new(0,0,256,256))
        $icon.Save([IO.Path]::GetFullPath($Output), [Drawing.Imaging.ImageFormat]::Png)
    } finally { $resizer.Dispose(); $icon.Dispose() }
} finally { $graphics.Dispose(); $canvas.Dispose() }
Write-Output "Generated 256x256 RGBA mod icon: $Output"
