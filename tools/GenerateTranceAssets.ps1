# Reproducible, independent temporary UI assets; no downloaded art or text baked into textures.
param([string]$Output = (Join-Path $PSScriptRoot '../assets/ui/trance'))
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
function Asset([string]$Name, [int]$Width, [int]$Height, [scriptblock]$Draw) {
    $bitmap = [Drawing.Bitmap]::new($Width, $Height)
    $g = [Drawing.Graphics]::FromImage($bitmap)
    $g.SmoothingMode = [Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.ScaleTransform($Width / 1024.0, $Height / 1024.0)
    try { & $Draw $g; $path = Join-Path $Output $Name; [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($path)) | Out-Null; $bitmap.Save($path, [Drawing.Imaging.ImageFormat]::Png) }
    finally { $g.Dispose(); $bitmap.Dispose() }
}
function Pen([int]$A,[int]$R,[int]$G,[int]$B,[float]$Width) { [Drawing.Pen]::new([Drawing.Color]::FromArgb($A,$R,$G,$B),$Width) }
function Ring($g,[float]$r,$pen) { $g.DrawEllipse($pen,512-$r,512-$r,$r*2,$r*2) }
function Points($values) { ,([Drawing.PointF[]]@($values | ForEach-Object { [Drawing.PointF]::new($_[0],$_[1]) })) }
function Stone($g,[bool]$Circle) {
 $brush=[Drawing.SolidBrush]::new([Drawing.Color]::FromArgb(250,20,23,26));
 if($Circle){$g.FillEllipse($brush,20,20,984,984)}else{$g.FillRectangle($brush,0,0,1024,1024)}; $brush.Dispose()
 $random=[Random]::new(47); $pen=Pen 30 120 112 94 1
 for($i=0;$i -lt 16000;$i++){ $x=$random.Next(1024);$y=$random.Next(1024); if(!$Circle -or (($x-512)*($x-512)+($y-512)*($y-512) -lt 242064)){$g.DrawLine($pen,$x,$y,$x+$random.Next(2,8),$y+$random.Next(1,3))} };$pen.Dispose()
 $pen=Pen 95 4 6 9 2
 for($i=0;$i -lt 52;$i++){ $x=$random.Next(80,940);$y=$random.Next(80,940); if(!$Circle -or (($x-512)*($x-512)+($y-512)*($y-512) -lt 180000)){$g.DrawLines($pen,(Points @(@($x,$y),@(($x+14),($y+24)),@(($x+9),($y+50)))))} };$pen.Dispose()
}
Asset 'backgrounds/stone-circle.png' 2048 2048 {
 param($g) Stone $g $true
 $pen=Pen 220 73 62 46 7; foreach($r in @(491,478,445,430,354,341,251,239,157,145)){ Ring $g $r $pen };$pen.Dispose()
 $pen=Pen 130 153 128 89 1.5; foreach($r in @(487,474,449,426,358,337,255,235,161,141)){ Ring $g $r $pen };$pen.Dispose()
 $pen=Pen 120 6 8 10 3
 for($i=0;$i -lt 24;$i++){ $a=$i*[Math]::PI/12;$g.DrawLine($pen,[float](512+162*[Math]::Cos($a)),[float](512+162*[Math]::Sin($a)),[float](512+475*[Math]::Cos($a)),[float](512+475*[Math]::Sin($a))) };$pen.Dispose()
}
Asset 'rings/runes.png' 2048 2048 {
 param($g) $pen=Pen 240 255 255 255 2.4
 for($i=0;$i -lt 64;$i++){
  $g.ResetTransform();$g.ScaleTransform(2,2);$g.TranslateTransform(512,512);$g.RotateTransform($i*360/64);$g.TranslateTransform(0,-461)
  $g.DrawLine($pen,0,-9,0,9)
  if($i%3 -eq 0){$g.DrawLines($pen,(Points @(@(-6,-7),@(0,-1),@(7,-7))))}
  elseif($i%3 -eq 1){$g.DrawLines($pen,(Points @(@(0,-8),@(7,-1),@(0,4))))}
  else{$g.DrawLines($pen,(Points @(@(-6,7),@(0,-2),@(6,7))))}
 };$pen.Dispose()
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
 $pen=Pen 220 111 91 63 5
 foreach($x in @(62,962)){foreach($y in @(42,982)){$g.DrawPolygon($pen,(Points @(@($x,($y-17)),@(($x+17),$y),@($x,($y+17)),@(($x-17),$y))))}};$pen.Dispose()
}
Asset 'buttons/action.png' 800 88 {
 param($g) $brush=[Drawing.SolidBrush]::new([Drawing.Color]::FromArgb(245,26,24,20));$g.FillRectangle($brush,0,0,1024,1024);$brush.Dispose();$pen=Pen 255 191 165 115 17;$g.DrawRectangle($pen,8,20,1008,984);$pen.Dispose();$pen=Pen 180 109 90 60 9;$g.DrawRectangle($pen,20,80,984,864);$pen.Dispose()
}
Asset 'runes/empty.png' 256 256 {
 param($g) $pen=Pen 200 255 255 255 11;Ring $g 360 $pen;$g.DrawPolygon($pen,(Points @(@(512,150),@(825,692),@(199,692))));Ring $g 190 $pen;$pen.Dispose()
}
Asset 'runes/current.png' 128 128 { param($g) $brush=[Drawing.SolidBrush]::new([Drawing.Color]::White);$g.FillPolygon($brush,(Points @(@(512,40),@(850,512),@(512,984),@(174,512))));$brush.Dispose() }
Asset 'runes/lock.png' 128 128 {
 param($g) $pen=Pen 255 255 255 255 60;$g.DrawArc($pen,280,120,464,560,180,180);$g.DrawRectangle($pen,230,410,564,470);$g.DrawLine($pen,512,560,512,720);$pen.Dispose()
}
Asset 'runes/unknown.png' 256 256 { param($g) $pen=Pen 255 255 255 255 24;$g.DrawLines($pen,(Points @(@(280,760),@(512,180),@(744,760),@(280,760),@(635,440),@(389,440))));$pen.Dispose() }
Asset 'modifiers/unknown.png' 256 256 { param($g) $pen=Pen 255 255 255 255 22;Ring $g 230 $pen;$g.DrawLine($pen,512,120,512,904);$g.DrawLine($pen,120,512,904,512);$pen.Dispose() }
Asset 'modifiers/blink/allowAirBlink.png' 256 256 {
 param($g) $pen=Pen 255 255 255 255 30;$g.DrawLines($pen,(Points @(@(250,790),@(730,230),@(680,520),@(250,790),@(560,290),@(730,230))));$g.DrawLine($pen,340,680,640,350);$g.DrawLine($pen,480,520,710,460);$pen.Dispose()
}
foreach($name in @('activeDefensiveShift','passiveDefensiveShift')) {
 Asset "modifiers/blink/$name.png" 256 256 {
 param($g) $pen=Pen 255 255 255 255 28;$g.DrawPolygon($pen,(Points @(@(512,160),@(790,280),@(760,640),@(512,860),@(264,640),@(234,280))));$g.DrawLine($pen,512,240,512,730)
 if($name -eq 'activeDefensiveShift'){$g.DrawLines($pen,(Points @(@(340,540),@(490,670),@(690,370))))}else{$g.DrawArc($pen,360,340,300,330,30,300)};$pen.Dispose()
 }
}
Asset 'modifiers/blink/offensiveShift.png' 256 256 {
 param($g) $pen=Pen 255 255 255 255 32;$g.DrawLine($pen,230,800,770,200);$g.DrawLine($pen,770,800,230,200);$g.DrawLine($pen,230,200,260,400);$g.DrawLine($pen,770,200,740,400);$g.DrawLine($pen,230,200,410,230);$g.DrawLine($pen,770,200,590,230);$pen.Dispose()
}
Write-Output 'Generated independent trance PNG assets.'
