$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Drawing
$sizes=16,20,24,32,40,48,64,96,128,256
$frames=foreach($n in $sizes){
    $scale=4
    $surface=[Drawing.Bitmap]::new($n*$scale,$n*$scale)
    $g=[Drawing.Graphics]::FromImage($surface)
    $g.SmoothingMode='AntiAlias'
    $g.ScaleTransform($n*$scale/256.0,$n*$scale/256.0)
    $ink=[Drawing.SolidBrush]::new([Drawing.ColorTranslator]::FromHtml('#083E37'))
    $mint=[Drawing.SolidBrush]::new([Drawing.ColorTranslator]::FromHtml('#65F5B3'))
    $white=[Drawing.SolidBrush]::new([Drawing.ColorTranslator]::FromHtml('#F0FFF9'))
    $g.FillEllipse($mint,4,4,248,248)
    $g.FillEllipse($ink,14,14,228,228)
    $pen=[Drawing.Pen]::new($mint,17)
    $pen.StartCap='Round';$pen.EndCap='Round'
    $g.DrawArc($pen,41,41,174,174,43,285)
    if($n -ge 24){$pen.Width=10;$g.DrawArc($pen,65,65,126,126,55,245)}
    $g.FillEllipse($white,88,88,80,80)
    $g.FillEllipse($ink,108,108,40,40)
    $pen.Width=18
    $g.DrawLine($pen,191,188,240,239)
    $g.FillEllipse($white,186,100,50,50)
    $g.Dispose();$ink.Dispose();$mint.Dispose();$white.Dispose();$pen.Dispose()
    $bmp=[Drawing.Bitmap]::new($n,$n)
    $g=[Drawing.Graphics]::FromImage($bmp)
    $g.InterpolationMode='HighQualityBicubic';$g.PixelOffsetMode='HighQuality'
    $g.DrawImage($surface,0,0,$n,$n)
    $stream=[IO.MemoryStream]::new()
    $bmp.Save($stream,[Drawing.Imaging.ImageFormat]::Png)
    if($n -eq 128){[IO.File]::WriteAllBytes("$PWD\out\icon.png",$stream.ToArray())}
    [pscustomobject]@{Size=$n;Data=$stream.ToArray()}
    $stream.Dispose();$g.Dispose();$bmp.Dispose();$surface.Dispose()
}
$w=[IO.BinaryWriter]::new([IO.File]::Create("$PWD\spool.ico"))
try{
    $w.Write([uint16]0);$w.Write([uint16]1);$w.Write([uint16]$frames.Count)
    $offset=6+16*$frames.Count
    foreach($f in $frames){
        $w.Write([byte]($f.Size%256));$w.Write([byte]($f.Size%256));$w.Write([uint16]0)
        $w.Write([uint16]1);$w.Write([uint16]32);$w.Write([int]$f.Data.Length);$w.Write([int]$offset)
        $offset+=$f.Data.Length
    }
    foreach($f in $frames){$w.Write([byte[]]$f.Data)}
}finally{$w.Dispose()}
