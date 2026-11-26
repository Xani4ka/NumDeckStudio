# Regenerate the multi-resolution Windows icon from the brand's vector primitives.
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Drawing
$dir=Join-Path $PSScriptRoot '..\assets\brand'; $frames=@(); $sizes=@(16,20,24,32,40,48,64,128,256)
function Shape($g,$brush,$x,$y,$w,$h,$r){
 $p=New-Object Drawing.Drawing2D.GraphicsPath; $d=2*$r
 try{$p.AddArc($x,$y,$d,$d,180,90);$p.AddArc(($x+$w-$d),$y,$d,$d,270,90);$p.AddArc(($x+$w-$d),($y+$h-$d),$d,$d,0,90);$p.AddArc($x,($y+$h-$d),$d,$d,90,90);$p.CloseFigure();$g.FillPath($brush,$p)}finally{$p.Dispose()}
}
$shell=[Drawing.Drawing2D.LinearGradientBrush]::new([Drawing.Point]::new(0,0),[Drawing.Point]::new(32,32),[Drawing.ColorTranslator]::FromHtml('#596675'),[Drawing.ColorTranslator]::FromHtml('#353B42'))
$face=[Drawing.SolidBrush]::new([Drawing.ColorTranslator]::FromHtml('#22262C'));$key=[Drawing.SolidBrush]::new([Drawing.ColorTranslator]::FromHtml('#E4EAF2'));$blue=[Drawing.SolidBrush]::new([Drawing.ColorTranslator]::FromHtml('#69A9FF'))
$master=[Drawing.Bitmap]::new(512,512);$g=[Drawing.Graphics]::FromImage($master);$g.SmoothingMode='AntiAlias';$g.ScaleTransform(16,16)
# Strong silhouette and generous gaps: the mark must read even at 16 px.
Shape $g $shell 0 0 32 32 8; Shape $g $face 2 2 28 28 6
Shape $g $key 6 6 8 8 2; Shape $g $key 18 6 8 8 2
Shape $g $key 6 18 8 8 2; Shape $g $blue 18 18 8 8 2
$g.Dispose();$shell.Dispose();$face.Dispose();$key.Dispose();$blue.Dispose()
foreach($n in $sizes){$img=[Drawing.Bitmap]::new($n,$n);$g=[Drawing.Graphics]::FromImage($img);$g.InterpolationMode='HighQualityBicubic';$g.PixelOffsetMode='Half';$g.DrawImage($master,[Drawing.Rectangle]::new(0,0,$n,$n));$g.Dispose();$mem=[IO.MemoryStream]::new();$img.Save($mem,[Drawing.Imaging.ImageFormat]::Png);$frames+=,($mem.ToArray());$mem.Dispose();$img.Dispose()};$master.Dispose()
$w=[IO.BinaryWriter]::new([IO.File]::Create((Join-Path $dir 'numdeck.ico')));try{$w.Write([uint16]0);$w.Write([uint16]1);$w.Write([uint16]$sizes.Count);$off=6+16*$sizes.Count;for($i=0;$i -lt $sizes.Count;$i++){$n=$sizes[$i]%256;$w.Write([byte]$n);$w.Write([byte]$n);$w.Write([uint16]0);$w.Write([uint16]1);$w.Write([uint16]32);$w.Write([uint32]$frames[$i].Length);$w.Write([uint32]$off);$off+=$frames[$i].Length};foreach($frame in $frames){$w.Write([byte[]]$frame)}}finally{$w.Dispose()}
