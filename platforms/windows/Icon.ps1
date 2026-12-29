# Only the build process needs WPF. Render C1 from the brand paths at each size.
param([Parameter(Mandatory=$true)][string]$Destination)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName WindowsBase,PresentationCore
[xml]$svg=Get-Content -LiteralPath (Join-Path $PSScriptRoot '..\..\docs\cunmou.svg') -Raw -Encoding UTF8
$tile=$svg.svg.g
$colors=[Windows.Media.BrushConverter]::new()
function New-RoundPen($color,$width){
    $p=[Windows.Media.Pen]::new($colors.ConvertFromString($color),$width)
    $p.StartLineCap=$p.EndLineCap='Round'
    $p.LineJoin='Round'
    return $p
}
function Render-Cunmou([int]$size,[string]$state){
    $small=$size -lt 32
    $visual=[Windows.Media.DrawingVisual]::new()
    $d=$visual.RenderOpen()
    $d.PushTransform([Windows.Media.ScaleTransform]::new($size/128,$size/128))
    $box=[Windows.Rect]::new(0,0,128,128)
    $r=[double]$svg.svg.clipPath.rect.rx
    $d.PushClip([Windows.Media.RectangleGeometry]::new($box,$r,$r))
    $d.DrawRectangle($colors.ConvertFromString($tile.rect.fill),$null,$box)
    foreach($path in $tile.path){
        if($path.stroke){
            if(!$small){
                $pen=New-RoundPen $path.stroke ([double]$path.'stroke-width')
                $d.DrawGeometry($null,$pen,[Windows.Media.Geometry]::Parse($path.d))
            }
        }else{
            $d.DrawGeometry($colors.ConvertFromString($path.fill),$null,[Windows.Media.Geometry]::Parse($path.d))
        }
    }
    $gold=$tile.circle.fill
    if($small){$d.PushTransform([Windows.Media.MatrixTransform]::new(1.72,0,0,1.72,64-31*1.72,36-39*1.72))}
    $center=[Windows.Point]::new(31,39)
    if($state -eq 'paused'){
        $d.DrawGeometry($null,(New-RoundPen $gold 8),[Windows.Media.Geometry]::Parse('M24 31V47M38 31V47'))
    }elseif($state -eq 'idle' -and $small){
        $d.DrawEllipse($null,(New-RoundPen $gold 5),$center,9,9)
    }else{
        $color=if($state -eq 'recording'){'#FF5743'}else{$gold}
        $d.DrawEllipse($colors.ConvertFromString($color),$null,$center,11.5,11.5)
    }
    if($small){$d.Pop()}
    $d.Pop()
    $d.Pop()
    $d.Close()
    return ,(ConvertTo-IconPng $visual $size)
}
function ConvertTo-IconPng($visual,[int]$size){
    $bitmap=[Windows.Media.Imaging.RenderTargetBitmap]::new($size,$size,96,96,[Windows.Media.PixelFormats]::Pbgra32)
    $bitmap.Render($visual)
    $encoder=[Windows.Media.Imaging.PngBitmapEncoder]::new()
    $encoder.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($bitmap))
    $buffer=[IO.MemoryStream]::new()
    try{$encoder.Save($buffer);return ,$buffer.ToArray()}finally{$buffer.Dispose()}
}
# Render only the four approved notification-area assets. Keep the blurred
# landscape in its own layer so the foreground always snaps to the tile centre.
function New-TrayMist($art){
    $mountains=[Windows.Media.DrawingVisual]::new()
    $g=$mountains.RenderOpen()
    $g.PushTransform([Windows.Media.ScaleTransform]::new(2,2))
    foreach($p in $art.g.g[0].path){
        $g.DrawGeometry($colors.ConvertFromString($p.fill),$null,[Windows.Media.Geometry]::Parse($p.d))
    }
    $g.Pop()
    $g.Close()
    $blur=[Windows.Media.Effects.BlurEffect]::new()
    $blur.KernelType='Gaussian'
    $blur.RenderingBias='Quality'
    # WPF blur radius spans roughly three sigma. Render the mist at 2x.
    $blur.Radius=6*[double]$art.defs.filter.feGaussianBlur.stdDeviation
    $mountains.Effect=$blur
    $image=[Windows.Media.Imaging.RenderTargetBitmap]::new(256,256,96,96,[Windows.Media.PixelFormats]::Pbgra32)
    $image.Render($mountains)
    $image.Freeze()
    return $image
}
function Render-TrayIcon([int]$size,$art,$mist){
    $v=[Windows.Media.DrawingVisual]::new()
    [Windows.Media.RenderOptions]::SetBitmapScalingMode($v,'HighQuality')
    $g=$v.RenderOpen()
    $g.PushTransform([Windows.Media.ScaleTransform]::new($size/128,$size/128))
    $box=[Windows.Rect]::new(0,0,128,128)
    $rx=[double]$art.defs.clipPath.rect.rx
    $g.PushClip([Windows.Media.RectangleGeometry]::new($box,$rx,$rx))
    $g.DrawRectangle($colors.ConvertFromString($art.g.rect.fill),$null,$box)
    $g.DrawImage($mist,$box)
    $symbol=$art.g.g[1].FirstChild
    $brush=$pen=$null
    if($symbol.fill -and $symbol.fill -ne 'none'){$brush=$colors.ConvertFromString($symbol.fill)}
    if($symbol.stroke){$pen=New-RoundPen $symbol.stroke ([double]$symbol.'stroke-width')}
    switch($symbol.LocalName){
        'circle' {
            $center=[Windows.Point]::new([double]$symbol.cx,[double]$symbol.cy)
            $g.DrawEllipse($brush,$pen,$center,[double]$symbol.r,[double]$symbol.r)
        }
        'path' {$g.DrawGeometry($brush,$pen,[Windows.Media.Geometry]::Parse($symbol.d))}
        'rect' {
            $bounds=[Windows.Rect]::new([double]$symbol.x,[double]$symbol.y,[double]$symbol.width,[double]$symbol.height)
            $g.DrawRoundedRectangle($brush,$pen,$bounds,[double]$symbol.rx,[double]$symbol.rx)
        }
        default {throw 'Unexpected notification symbol'}
    }
    $g.Pop()
    $g.Pop()
    $g.Close()
    return ,(ConvertTo-IconPng $v $size)
}
function Write-CunmouIco($path,$sizes,$layers){
    $writer=[IO.BinaryWriter]::new([IO.File]::Create($path))
    try{
        $writer.Write([uint16]0)
        $writer.Write([uint16]1)
        $writer.Write([uint16]$sizes.Count)
        $offset=6+16*$sizes.Count
        foreach($n in $sizes){
            $writer.Write([byte]($n%256))
            $writer.Write([byte]($n%256))
            $writer.Write([uint16]0)
            $writer.Write([uint16]1)
            $writer.Write([uint16]32)
            $writer.Write([int]$layers[$n].Length)
            $writer.Write([int]$offset)
            $offset+=$layers[$n].Length
        }
        foreach($n in $sizes){$writer.Write([byte[]]$layers[$n])}
    }finally{$writer.Dispose()}
}
$dir=Split-Path -Parent $Destination
$displaySizes=@(16,20,24,28,32,40,48,64)
foreach($state in 'idle','recording','paused'){
    $layers=@{}
    foreach($n in $displaySizes){$layers[$n]=Render-Cunmou $n $state}
    Write-CunmouIco (Join-Path $dir "$state.ico") $displaySizes $layers
    if($state -eq 'idle'){
        foreach($n in 128,256){$layers[$n]=Render-Cunmou $n $state}
        Write-CunmouIco $Destination ($displaySizes+@(128,256)) $layers
    }
}

# The tray uses only 16 logical pixels, even on high-DPI displays.
$traySizes=@(16,20,24,28,32,36,40,48)
foreach($state in 'idle','recording','paused','stopped'){
    $asset=if($state -eq 'stopped'){'saving'}else{$state}
    [xml]$document=Get-Content -LiteralPath (Join-Path $PSScriptRoot "tray\A-$asset.svg") -Encoding UTF8 -Raw
    $mist=New-TrayMist $document.svg
    $trayLayers=@{}
    foreach($n in $traySizes){$trayLayers[$n]=Render-TrayIcon $n $document.svg $mist}
    Write-CunmouIco (Join-Path $dir "tray-$state.ico") $traySizes $trayLayers
}
