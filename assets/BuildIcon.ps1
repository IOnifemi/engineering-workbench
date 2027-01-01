# Render the polygon mark in icon.svg to PNG frames for Windows.
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Drawing
[xml]$svg=Get-Content "$PSScriptRoot/icon.svg" -Raw
$sizes=16,20,24,32,40,48,64,128,256
$buffer=[IO.MemoryStream]::new()
$writer=[IO.BinaryWriter]::new($buffer)
$writer.Write([int16]0)
$writer.Write([int16]1)
$writer.Write([int16]$sizes.Count)
$data=[IO.MemoryStream]::new()
foreach($size in $sizes){
    $image=[Drawing.Bitmap]::new($size,$size)
    $g=[Drawing.Graphics]::FromImage($image)
    $g.SmoothingMode='AntiAlias'
    $g.PixelOffsetMode='Half'
    $g.ScaleTransform(($size/64),($size/64))
    $outline=[Drawing.Drawing2D.GraphicsPath]::new()
    $outline.AddArc(0,0,26,26,180,90)
    $outline.AddArc(38,0,26,26,270,90)
    $outline.AddArc(38,38,26,26,0,90)
    $outline.AddArc(0,38,26,26,90,90)
    $outline.CloseFigure()
    $brush=[Drawing.SolidBrush]::new([Drawing.ColorTranslator]::FromHtml($svg.svg.rect.fill))
    $g.FillPath($brush,$outline)
    foreach($p in $svg.svg.polygon){
        $brush.Color=[Drawing.ColorTranslator]::FromHtml($p.fill)
        [Drawing.Point[]]$points=foreach($pair in $p.points.Split(' ')){
            $x,$y=$pair.Split(',')
            [Drawing.Point]::new($x,$y)
        }
        $g.FillPolygon($brush,$points)
    }
    $png=[IO.MemoryStream]::new()
    $image.Save($png,[Drawing.Imaging.ImageFormat]::Png)
    $writer.Write([byte]($size%256))
    $writer.Write([byte]($size%256))
    $writer.Write([int16]0)
    $writer.Write([int16]1)
    $writer.Write([int16]32)
    $writer.Write([int]$png.Length)
    $writer.Write([int](6+16*$sizes.Count+$data.Length))
    if($size -eq 128){[IO.File]::WriteAllBytes("$PSScriptRoot/mark.png",$png.ToArray())}
    $png.WriteTo($data)
    $png.Dispose();$brush.Dispose();$outline.Dispose();$g.Dispose();$image.Dispose()
}
$data.WriteTo($buffer)
[IO.File]::WriteAllBytes("$PSScriptRoot/workbench.ico",$buffer.ToArray())
$writer.Dispose();$data.Dispose();$buffer.Dispose()
