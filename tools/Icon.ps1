Add-Type -AssemblyName System.Drawing
$stream = [IO.File]::Create((Join-Path $PSScriptRoot '..\app\Murmur.ico'))
$ico = [IO.BinaryWriter]::new($stream)
$sizes = @(16,24,32,48,64,128,256)
$ico.Write([uint16]0)
$ico.Write([uint16]1)
$ico.Write([uint16]$sizes.Count)
$images = @()
$offset = 6+16*$sizes.Count
foreach($s in $sizes) {
    $bmp = [Drawing.Bitmap]::new(512,512)
    $g = [Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'
    $g.ScaleTransform(2,2)
    $path = [Drawing.Drawing2D.GraphicsPath]::new()
    $path.AddArc(2,2,124,124,180,90)
    $path.AddArc(130,2,124,124,270,90)
    $path.AddArc(130,130,124,124,0,90)
    $path.AddArc(2,130,124,124,90,90)
    $path.CloseFigure()
    $gradient = [Drawing.Drawing2D.LinearGradientBrush]::new([Drawing.Rectangle]::new(0,0,256,256),
        [Drawing.Color]::FromArgb(151,116,255),[Drawing.Color]::FromArgb(67,60,228),70.0)
    $g.FillPath($gradient,$path)
    $pen = [Drawing.Pen]::new([Drawing.Color]::White,22)
    $pen.StartCap = 'Round'
    $pen.EndCap = 'Round'
    $tops = @(115,81,57,90,112)
    $ends = @(145,164,199,175,141)
    for($i=0;$i -lt 5;$i++) {
        $x=56+$i*36
        $g.DrawLine($pen,$x+($ends[$i]-$tops[$i])*0.05,$tops[$i],$x-($ends[$i]-$tops[$i])*0.05,$ends[$i])
    }
    $small = [Drawing.Bitmap]::new($s,$s)
    $sg = [Drawing.Graphics]::FromImage($small)
    $sg.InterpolationMode = 'HighQualityBicubic'
    $sg.PixelOffsetMode = 'HighQuality'
    $sg.DrawImage($bmp,0,0,$s,$s)
    $png=[IO.MemoryStream]::new()
    $small.Save($png,[Drawing.Imaging.ImageFormat]::Png)
    $images += ,$png.ToArray()
    $ico.Write([byte]($s%256))
    $ico.Write([byte]($s%256))
    $ico.Write([uint16]0)
    $ico.Write([uint16]1)
    $ico.Write([uint16]32)
    $ico.Write([int]$png.Length)
    $ico.Write([int]$offset)
    $offset += $png.Length
    foreach($obj in @($sg,$small,$g,$bmp,$path,$gradient,$pen,$png)) { $obj.Dispose() }
}
foreach($bytes in $images) { $ico.Write([byte[]]$bytes) }
$ico.Dispose()
