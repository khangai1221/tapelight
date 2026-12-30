# Draws the icon: a dark tile lit by a strip of three lights.
Add-Type -AssemblyName System.Drawing
$sizes = 16,24,32,48,64,256; $pngs = @()
foreach ($s in $sizes) {
  $b = New-Object Drawing.Bitmap $s,$s; $g = [Drawing.Graphics]::FromImage($b); $g.SmoothingMode = 'AntiAlias'; $r = [single]($s*0.22); $d = 2*$r; $m = [single]($s-0.5)
  $p = New-Object Drawing.Drawing2D.GraphicsPath; $p.AddArc(0,0,$d,$d,180,90); $p.AddArc($m-$d,0,$d,$d,270,90); $p.AddArc($m-$d,$m-$d,$d,$d,0,90); $p.AddArc(0,$m-$d,$d,$d,90,90); $p.CloseFigure()
  $g.FillPath((New-Object Drawing.SolidBrush ([Drawing.ColorTranslator]::FromHtml('#161B2E'))), $p); $g.SetClip($p)
  $cols = '#52E0B4','#FFC95C','#FF7D6E'; $x0 = $s*0.17; $w = $s*0.66/3
  for ($i=0; $i -lt 3; $i++) { $c = [Drawing.ColorTranslator]::FromHtml($cols[$i]); $x = [single]($x0+$i*$w); $bw=[single]($w-[Math]::Max(1,$s*0.03))
    $top=[single]($s*0.26); $bar=[single]($s*0.15); $rect = New-Object Drawing.RectangleF $x,([single]($top+$bar-1)),$bw,([single]($s*0.44))
    $lg = New-Object Drawing.Drawing2D.LinearGradientBrush $rect,([Drawing.Color]::FromArgb(150,$c)),([Drawing.Color]::FromArgb(0,$c)),([single]90)
    $g.FillRectangle($lg,$x,$top+$bar,$bw,[single]($s*0.42)); $g.FillRectangle((New-Object Drawing.SolidBrush $c),$x,$top,$bw,$bar) }
  $g.Dispose(); $ms = New-Object IO.MemoryStream; $b.Save($ms,[Drawing.Imaging.ImageFormat]::Png); $pngs += ,$ms.ToArray(); if ($s -eq 256) { $b.Save("$PSScriptRoot\src\icon-256.png") } }
$o = New-Object IO.MemoryStream; $w = New-Object IO.BinaryWriter $o; $w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$sizes.Count); $off = 6+16*$sizes.Count
for ($i=0;$i -lt $sizes.Count;$i++) { $z=$sizes[$i]%256; $w.Write([byte]$z); $w.Write([byte]$z); $w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]32); $w.Write([uint32]$pngs[$i].Length); $w.Write([uint32]$off); $off += $pngs[$i].Length }
foreach ($p in $pngs) { $w.Write($p) }; [IO.File]::WriteAllBytes("$PSScriptRoot\src\app.ico", $o.ToArray())
