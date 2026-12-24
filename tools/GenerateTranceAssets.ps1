# Reproducible, independent temporary UI assets; no downloaded art or text baked into textures.
param([string]$Output = (Join-Path $PSScriptRoot '../assets/ui/trance'), [string]$Only)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
function Asset([string]$Name, [int]$Width, [int]$Height, [scriptblock]$Draw, [switch]$WhiteSymbol) {
    if ($Only -and $Name -ne $Only) { return }
    $bitmap = [Drawing.Bitmap]::new($Width, $Height)
    $g = [Drawing.Graphics]::FromImage($bitmap)
    $g.SmoothingMode = [Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.ScaleTransform($Width / 1024.0, $Height / 1024.0)
    try {
        & $Draw $g
        if ($WhiteSymbol) {
            $g.Flush()
            # GDI antialiasing may round RGB on translucent edges. Keep straight-alpha
            # white RGB so the UI tint does not pick up dark baked edge colours.
            for ($y = 0; $y -lt $Height; $y++) {
                for ($x = 0; $x -lt $Width; $x++) {
                    $alpha = $bitmap.GetPixel($x, $y).A
                    if ($alpha -gt 0) { $bitmap.SetPixel($x, $y, [Drawing.Color]::FromArgb($alpha, 255, 255, 255)) }
                }
            }
        }
        $path = Join-Path $Output $Name
        [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($path)) | Out-Null
        $bitmap.Save($path, [Drawing.Imaging.ImageFormat]::Png)
    }
    finally { $g.Dispose(); $bitmap.Dispose() }
}
function Pen([int]$A,[int]$R,[int]$G,[int]$B,[float]$Width) { [Drawing.Pen]::new([Drawing.Color]::FromArgb($A,$R,$G,$B),$Width) }
function Ring($g,[float]$r,$pen) { $g.DrawEllipse($pen,512-$r,512-$r,$r*2,$r*2) }
function Points($values) { ,([Drawing.PointF[]]@($values | ForEach-Object { [Drawing.PointF]::new($_[0],$_[1]) })) }
# Closed almond (vesica) centreline in the 1024 design space: two quadratic lids
# converted to cubic Beziers so the canthi stay sharp under a miter join.
function Almond([float]$cx,[float]$cy,[float]$a,[float]$b) {
    $p=[Drawing.Drawing2D.GraphicsPath]::new(); $k=2.0/3.0; $lx=$cx-$a; $rx=$cx+$a
    $p.AddBezier($lx,$cy,($lx+$k*$a),($cy-$k*2*$b),($rx-$k*$a),($cy-$k*2*$b),$rx,$cy)
    $p.AddBezier($rx,$cy,($rx-$k*$a),($cy+$k*2*$b),($lx+$k*$a),($cy+$k*2*$b),$lx,$cy)
    $p.CloseFigure(); return $p
}
# Filled vertical slit pupil (marquise) in the 1024 design space.
function Slit([float]$cx,[float]$cy,[float]$hw,[float]$hh) {
    $p=[Drawing.Drawing2D.GraphicsPath]::new(); $k=2.0/3.0
    $p.AddBezier($cx,($cy-$hh),($cx+$k*2*$hw),($cy-$hh+$k*$hh),($cx+$k*2*$hw),($cy+$hh-$k*$hh),$cx,($cy+$hh))
    $p.AddBezier($cx,($cy+$hh),($cx-$k*2*$hw),($cy+$hh-$k*$hh),($cx-$k*2*$hw),($cy-$hh+$k*$hh),$cx,($cy-$hh))
    $p.CloseFigure(); return $p
}
# Open trailing arc: the right lids (apex -> canthus -> apex) of an almond, using
# the exact same lid curvature as Almond so a fading echo reads as a copy, not a
# stray fragment. Left lids are omitted so echoes never bleed into the lead eye.
function TrailArc([float]$cx,[float]$cy,[float]$a,[float]$b) {
    $p=[Drawing.Drawing2D.GraphicsPath]::new()
    $p.AddBezier($cx,($cy-$b),($cx+$a/3),($cy-$b),($cx+2*$a/3),($cy-2*$b/3),($cx+$a),$cy)
    $p.AddBezier(($cx+$a),$cy,($cx+2*$a/3),($cy+2*$b/3),($cx+$a/3),($cy+$b),$cx,($cy+$b))
    return $p
}
function Stone($g,[bool]$Circle) {
 $brush=[Drawing.SolidBrush]::new([Drawing.Color]::FromArgb(250,20,23,26));
 if($Circle){$g.FillEllipse($brush,20,20,984,984)}else{$g.FillRectangle($brush,0,0,1024,1024)}; $brush.Dispose()
 $random=[Random]::new(47); $pen=Pen 30 120 112 94 1
 for($i=0;$i -lt 16000;$i++){ $x=$random.Next(1024);$y=$random.Next(1024); if(!$Circle -or (($x-512)*($x-512)+($y-512)*($y-512) -lt 242064)){$g.DrawLine($pen,$x,$y,$x+$random.Next(2,8),$y+$random.Next(1,3))} };$pen.Dispose()
 $pen=Pen 95 4 6 9 2
 for($i=0;$i -lt 52;$i++){ $x=$random.Next(80,940);$y=$random.Next(80,940); if(!$Circle -or (($x-512)*($x-512)+($y-512)*($y-512) -lt 180000)){$g.DrawLines($pen,(Points @(@($x,$y),@(($x+14),($y+24)),@(($x+9),($y+50)))))} };$pen.Dispose()
}
Asset 'rings/carved.png' 512 512 {
 param($g) $pen=Pen 255 230 212 175 8;foreach($r in @(485,458,425,392)){Ring $g $r $pen};$pen.Dispose()
 $pen=Pen 190 230 212 175 5
 for($i=0;$i -lt 24;$i++){$g.ResetTransform();$g.ScaleTransform(0.5,0.5);$g.TranslateTransform(512,512);$g.RotateTransform($i*15);$g.DrawLines($pen,(Points @(@(-30,-450),@(0,-415),@(30,-450))))};$pen.Dispose()
}
Asset 'frames/socket.png' 256 256 {
 param($g) $brush=[Drawing.Drawing2D.LinearGradientBrush]::new([Drawing.Point]::new(0,0),[Drawing.Point]::new(1024,1024),[Drawing.Color]::FromArgb(255,66,65,61),[Drawing.Color]::FromArgb(255,11,14,19));$g.FillEllipse($brush,14,14,996,996);$brush.Dispose()
 $brush=[Drawing.SolidBrush]::new([Drawing.Color]::FromArgb(255,10,12,18));$g.FillEllipse($brush,70,70,884,884);$brush.Dispose()
 $pen=Pen 255 117 103 79 16; Ring $g 491 $pen;$pen.Dispose();$pen=Pen 170 60 58 53 6;Ring $g 451 $pen;$pen.Dispose()
}
Asset 'rings/rim.png' 256 256 { param($g) $pen=Pen 240 255 255 255 11;Ring $g 480 $pen;$pen.Dispose();$pen=Pen 80 255 255 255 5;Ring $g 453 $pen;$pen.Dispose() }
Asset 'rings/selection.png' 256 256 { param($g) $pen=Pen 245 255 246 218 7;for($i=0;$i -lt 4;$i++){$g.DrawArc($pen,27,27,970,970,$i*90+9,61)};$pen.Dispose() }
Asset 'effects/glow.png' 256 256 {
 param($g) for($r=500;$r -gt 15;$r-=5){$a=[int](3*[Math]::Pow(1-$r/520,1.8));$brush=[Drawing.SolidBrush]::new([Drawing.Color]::FromArgb([Math]::Max(1,$a),255,255,255));$g.FillEllipse($brush,512-$r,512-$r,2*$r,2*$r);$brush.Dispose()}
}
Asset 'backgrounds/panel.png' 768 1536 { param($g) Stone $g $false }
Asset 'frames/panel.png' 768 1536 {
 param($g) $pen=Pen 255 97 80 55 9;$g.DrawRectangle($pen,13,8,998,1008);$pen.Dispose();$pen=Pen 220 158 133 92 2;$g.DrawRectangle($pen,27,17,970,990);$g.DrawRectangle($pen,41,25,942,974);$pen.Dispose()
}
Asset 'buttons/action.png' 800 88 {
 param($g) $brush=[Drawing.SolidBrush]::new([Drawing.Color]::FromArgb(245,26,24,20));$g.FillRectangle($brush,0,0,1024,1024);$brush.Dispose();$pen=Pen 255 191 165 115 17;$g.DrawRectangle($pen,8,20,1008,984);$pen.Dispose();$pen=Pen 180 109 90 60 9;$g.DrawRectangle($pen,20,80,984,864);$pen.Dispose()
}
Asset 'runes/current.png' 128 128 { param($g) $brush=[Drawing.SolidBrush]::new([Drawing.Color]::White);$g.FillPolygon($brush,(Points @(@(512,40),@(850,512),@(512,984),@(174,512))));$brush.Dispose() }
Asset 'runes/lock.png' 128 128 {
 param($g) $pen=Pen 255 255 255 255 60;$g.DrawArc($pen,280,120,464,560,180,180);$g.DrawRectangle($pen,230,410,564,470);$g.DrawLine($pen,512,560,512,720);$pen.Dispose()
}
Asset 'modifiers/unknown.png' 256 256 { param($g) $pen=Pen 255 255 255 255 22;Ring $g 230 $pen;$g.DrawLine($pen,512,120,512,904);$g.DrawLine($pen,120,512,904,512);$pen.Dispose() }
# Monochrome symbols are tinted by the existing ability colour in the UI.
Asset 'modifiers/telekinesis/impulse.png' 128 128 -WhiteSymbol {
 param($g)
 $pen=Pen 255 255 255 255 36
 $pen.LineJoin=[Drawing.Drawing2D.LineJoin]::Round
 $pen.StartCap=[Drawing.Drawing2D.LineCap]::Round
 $pen.EndCap=[Drawing.Drawing2D.LineCap]::Round
 $g.DrawPolygon($pen,(Points @(@(610,280),@(900,512),@(610,744),@(670,558),@(440,558),@(440,466),@(670,466))))
 $g.DrawLine($pen,150,360,490,360)
 $g.DrawLine($pen,110,512,330,512)
 $g.DrawLine($pen,150,664,490,664)
 $pen.Dispose()
}
# A single returning arc with an open arrowhead, matching the minimal UI symbol.
Asset 'modifiers/telekinesis/recall.png' 128 128 -WhiteSymbol {
 param($g)
 $pen=Pen 255 255 255 255 48
 $pen.LineJoin=[Drawing.Drawing2D.LineJoin]::Round
 $pen.StartCap=[Drawing.Drawing2D.LineCap]::Round
 $pen.EndCap=[Drawing.Drawing2D.LineCap]::Round
 $arc=[Drawing.Drawing2D.GraphicsPath]::new()
 $arc.AddBezier(220,840,185,510,340,180,555,180)
 $arc.AddBezier(555,180,770,180,770,415,770,820)
 $g.DrawPath($pen,$arc)
 $g.DrawLines($pen,(Points @(@(665,625),@(770,840),@(875,625))))
 $arc.Dispose()
 $pen.Dispose()
}
Asset 'modifiers/telekinesis/water_ward.png' 128 128 -WhiteSymbol {
    param($g)
    foreach ($dot in @(
        @(192,360,26,202), @(140,430,14,132), @(229,281,13,150),
        @(338,192,18,168), @(456,152,24,190), @(518,101,12,120),
        @(894,327,16,148), @(868,449,25,206), @(913,516,12,116),
        @(800,664,26,210), @(737,727,14,144), @(644,796,12,130),
        @(568,840,23,186), @(462,871,13,128), @(142,614,17,158)
    )) {
        $x,$y,$r,$a = $dot
        foreach ($scale in @(2,1)) {
            $radius = $r * $scale
            $alpha = if ($scale -eq 2) { 38 } else { $a }
            $brush = [Drawing.SolidBrush]::new([Drawing.Color]::FromArgb($alpha,255,255,255))
            try { $g.FillEllipse($brush,($x-$radius),($y-$radius),(2*$radius),(2*$radius)) }
            finally { $brush.Dispose() }
        }
    }
    $p = Pen 255 255 255 255 40
    try {
        $p.StartCap = $p.EndCap = [Drawing.Drawing2D.LineCap]::Round
        $g.DrawBezier($p,192,864,343,692,533,438,716,240)
        $g.DrawBezier($p,319,705,268,623,286,522,354,422)
        $g.DrawBezier($p,344,586,361,634,390,671,422,678)
        $g.DrawBezier($p,357,486,399,532,445,563,489,575)
        $g.DrawBezier($p,379,446,427,466,477,489,530,501)
        $g.DrawBezier($p,419,364,458,400,506,424,555,436)
        $g.DrawLine($p,354,422,359,493)
        $g.DrawBezier($p,359,493,415,285,618,187,800,128)
        $g.DrawBezier($p,800,128,795,255,760,373,682,453)
        $g.DrawLine($p,682,453,586,483)
        $g.DrawLine($p,586,483,652,498)
        $g.DrawBezier($p,652,498,578,626,466,692,319,705)
    } finally { $p.Dispose() }
}
Asset 'modifiers/telekinesis/quick_throw.png' 128 128 -WhiteSymbol {
 param($g)
 $pen=Pen 255 255 255 255 40
 $pen.StartCap=[Drawing.Drawing2D.LineCap]::Round
 $pen.EndCap=[Drawing.Drawing2D.LineCap]::Round
 $g.DrawEllipse($pen,610,350,320,320)
 $g.DrawLine($pen,170,370,500,370)
 $g.DrawLine($pen,95,510,440,510)
 $g.DrawLine($pen,170,650,500,650)
 $pen.Dispose()
}
Asset 'modifiers/shift/air_shift.png' 512 512 {
 param($g)
 foreach($layer in @(@(82,28),@(36,255))) {
  $pen=Pen $layer[1] 255 255 255 $layer[0]
  $pen.LineJoin=[Drawing.Drawing2D.LineJoin]::Round
  $g.DrawPolygon($pen,(Points @(@(512,120),@(790,500),@(566,500),@(566,710),@(458,710),@(458,500),@(234,500))))
  $g.DrawLine($pen,512,805,512,955)
  $pen.Dispose()
 }
}
Asset 'modifiers/shift/active_defensive_shift.png' 512 512 {
 param($g)
 foreach($layer in @(@(82,28),@(36,255))) {
  $pen=Pen $layer[1] 255 255 255 $layer[0]
  $pen.LineJoin=[Drawing.Drawing2D.LineJoin]::Round
  $g.DrawLine($pen,110,512,390,512)
  $g.DrawPolygon($pen,(Points @(@(670,290),@(950,512),@(670,734),@(738,558),@(500,558),@(500,466),@(738,466))))
  $pen.Dispose()
 }
}
Asset 'modifiers/shift/passive_defensive_shift.png' 512 512 {
 param($g)
 foreach($layer in @(@(76,28),@(30,255))) {
  $pen=Pen $layer[1] 255 255 255 $layer[0]
  $pen.LineJoin=[Drawing.Drawing2D.LineJoin]::Round
  $path=[Drawing.Drawing2D.GraphicsPath]::new()
  $path.AddBezier(512,140,430,210,340,250,220,270)
  $path.AddBezier(220,270,220,600,265,760,512,900)
  $path.AddBezier(512,900,759,760,804,600,804,270)
  $path.AddBezier(804,270,684,250,594,210,512,140)
  $g.DrawPath($pen,$path);$path.Dispose()
  $g.DrawLine($pen,320,500,450,500)
  $g.DrawPolygon($pen,(Points @(@(580,390),@(750,500),@(580,610),@(618,526),@(500,526),@(500,474),@(618,474))))
  $pen.Dispose()
 }
}
Asset 'modifiers/shift/offensive_shift.png' 512 512 {
 param($g)
 foreach($layer in @(@(80,28),@(34,255))) {
  $pen=Pen $layer[1] 255 255 255 $layer[0]
  $g.DrawArc($pen,152,152,720,720,50,135)
  $g.DrawArc($pen,152,152,720,720,197,18)
  $g.DrawArc($pen,152,152,720,720,227,133)
  $g.DrawEllipse($pen,340,340,344,344)
  $brush=[Drawing.SolidBrush]::new([Drawing.Color]::FromArgb($layer[1],255,255,255))
  $g.FillEllipse($brush,478,478,68,68)
  $g.FillPolygon($brush,(Points @(@(860,580),@(760,430),@(960,450))))
  $brush.Dispose();$pen.Dispose()
 }
}
# Clairvoyance modifiers: white glyphs tinted at runtime, stroke matched to the
# other modifier lines (~5px at the 128 reference => pen 40 in the 1024 space).
# cats_eye keeps its sharp almond + filled vertical slit; only the outline pen
# is reduced from the old heavy weight. Geometry is the original centreline.
Asset 'modifiers/clairvoyance/cats_eye.png' 256 256 -WhiteSymbol {
 param($g)
 $pen=Pen 255 255 255 255 40
 $pen.LineJoin=[Drawing.Drawing2D.LineJoin]::Miter
 $path=Almond 512 512 390 220
 $g.DrawPath($pen,$path); $path.Dispose(); $pen.Dispose()
 $brush=[Drawing.SolidBrush]::new([Drawing.Color]::FromArgb(255,255,255,255))
 $slit=Slit 512 512 72 150
 $g.FillPath($brush,$slit); $slit.Dispose(); $brush.Dispose()
}
# afterimage keeps the leading almond + ring iris + pupil and two rightward
# fading echoes (alpha 89 / 43) drawn as trailing lid arcs so they never bleed
# into the lead eye, plus two faint motion sparks. Stroke matches the line family.
Asset 'modifiers/clairvoyance/afterimage.png' 128 128 -WhiteSymbol {
 param($g)
 $pen=Pen 255 255 255 255 40
 $pen.LineJoin=[Drawing.Drawing2D.LineJoin]::Miter
 $pen.StartCap=[Drawing.Drawing2D.LineCap]::Round
 $pen.EndCap=[Drawing.Drawing2D.LineCap]::Round
 foreach($layer in @(@(608,43),@(504,89))) {
  $ep=Pen $layer[1] 255 255 255 40
  $ep.LineJoin=[Drawing.Drawing2D.LineJoin]::Miter
  $ep.StartCap=[Drawing.Drawing2D.LineCap]::Round; $ep.EndCap=[Drawing.Drawing2D.LineCap]::Round
  $echo=TrailArc $layer[0] 508 328 192
  $g.DrawPath($ep,$echo); $echo.Dispose(); $ep.Dispose()
 }
 $spark=Pen 150 255 255 255 40
 $spark.StartCap=[Drawing.Drawing2D.LineCap]::Round; $spark.EndCap=[Drawing.Drawing2D.LineCap]::Round
 $g.DrawLine($spark,800,216,896,144)
 $g.DrawLine($spark,800,800,896,872); $spark.Dispose()
 $lead=Almond 404 508 328 192
 $g.DrawPath($pen,$lead); $lead.Dispose()
 $g.DrawEllipse($pen,264,368,280,280)
 $brush=[Drawing.SolidBrush]::new([Drawing.Color]::FromArgb(255,255,255,255))
 $g.FillEllipse($brush,356,460,96,96); $brush.Dispose(); $pen.Dispose()
}
Write-Output 'Generated independent trance PNG assets.'
