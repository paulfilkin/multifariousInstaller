# Draws the icon from one list of shapes, as an SVG, PNGs at icon sizes, an .ico and a preview sheet.
param(
    [Parameter(Mandatory)] [string] $OutFolder,
    [Parameter(Mandatory)] [string] $PreviewFile,
    [string] $Name = 'multifariousInstaller'
)

Add-Type -AssemblyName PresentationCore, PresentationFramework, WindowsBase
$ErrorActionPreference = 'Stop'

# One 256 x 256 drawing: a cube of blocks in a roundel, a ribbon going round it and an arrow coming out of the ribbon.
# A fill or a stroke is one colour, or two colours with the line the gradient runs along (x1,y1,x2,y2).
# Sizes: small is up to 24 pixels, middle up to 48.
# detail: left out at the small sizes.  fine: left out at the small and the middle sizes.  small: drawn only at the
# small sizes.  body: drawn larger at the small sizes.  mid: the stroke's width at the middle sizes.
$ribbon = @('#2AB3E8', '#35E2BF', 36, 130, 214, 100)
$shapes = @(
    @{ d = 'M128,4 A124,124 0 1 1 127.9,4 Z';                       fill = @('#0C4B8A', '#052245', 128, 4, 128, 252) }                     # roundel
    @{ d = 'M128,6 A122,122 0 1 1 127.9,6 Z';                       stroke = '#1E64AA'; width = 4; mid = 8; detail = $true }               # rim
    @{ d = 'M128,11 A117,117 0 1 1 127.9,11 Z';                     stroke = '#2A84D0'; width = 14; small = $true }                        # rim at small sizes
    @{ d = 'M128,18 A110,110 0 1 1 127.9,18 Z';                     stroke = '#17BFA8'; width = 4; fine = $true }                          # ring

    # The ribbon, all of it: the cube is drawn over the two ends, which go behind it.
    @{ d = 'M108,70 C88,60 62,62 48,82 C36,100 34,140 44,160 C54,180 84,180 110,168 C150,150 190,125 207,100 C220,80 210,64 190,62 C176,60 164,63 152,68'; stroke = $ribbon; width = 10; mid = 15; cap = $true; detail = $true }

    # The top of the cube: four blocks.
    @{ d = 'M128,54 L160,71.5 L128,89 L96,71.5 Z';                  fill = @('#1D66AC', '#134C8E', 128, 54, 128, 89); body = $true }       # back
    @{ d = 'M96,71.5 L128,89 L96,106.5 L64,89 Z';                   fill = @('#19CBA6', '#12B191', 64, 89, 128, 89); body = $true }        # left, green
    @{ d = 'M160,71.5 L192,89 L160,106.5 L128,89 Z';                fill = @('#F6F9FA', '#C3CFDB', 128, 89, 192, 89); body = $true }       # right, white
    @{ d = 'M128,89 L160,106.5 L128,124 L96,106.5 Z';               fill = @('#25CEE8', '#189FD0', 96, 106, 160, 106); body = $true }      # front, cyan

    # The left side.
    @{ d = 'M64,89 L96,106.5 L96,145.5 L64,128 Z';                  fill = @('#1D76B8', '#175E9F', 64, 89, 96, 145); body = $true }
    @{ d = 'M96,106.5 L128,124 L128,163 L96,145.5 Z';               fill = @('#14508F', '#0F4079', 96, 106, 128, 163); body = $true }
    @{ d = 'M64,128 L96,145.5 L96,184.5 L64,167 Z';                 fill = @('#12BBA2', '#0D9A8E', 64, 128, 96, 184); body = $true }       # green
    @{ d = 'M96,145.5 L128,163 L128,202 L96,184.5 Z';               fill = @('#1A6FB2', '#1B8AC6', 96, 145, 128, 202); body = $true }

    # The right side.
    @{ d = 'M128,124 L160,106.5 L160,145.5 L128,163 Z';             fill = @('#0F3E76', '#0B3162', 128, 124, 160, 145); body = $true }
    @{ d = 'M160,106.5 L192,89 L192,128 L160,145.5 Z';              fill = @('#1E95CC', '#1A7DB8', 160, 106, 192, 128); body = $true }
    @{ d = 'M160,145.5 L192,128 L192,167 L160,184.5 Z';             fill = @('#EEF2F5', '#B4C2D0', 160, 145, 192, 167); body = $true }     # white
    @{ d = 'M128,163 L160,145.5 L160,184.5 L128,202 Z';             fill = @('#134F8E', '#0F3F78', 128, 163, 160, 184); body = $true }

    # The gaps between the blocks.
    @{ d = 'M96,71.5 L160,106.5 M160,71.5 L96,106.5 M96,106.5 L96,184.5 M64,128 L128,163 M160,106.5 L160,184.5 M128,163 L192,128'; stroke = '#072B55'; width = 2.5; fine = $true }

    # The arrow, from under the ribbon, and then the part of the ribbon that passes in front of the cube.
    @{ d = 'M194,126 C214,140 220,170 200,186 C192,192 184,196 176,198'; stroke = @('#35E2BF', '#27C2CF', 214, 140, 176, 198); width = 9; mid = 13; cap = $true; detail = $true }
    @{ d = 'M144,204 L171,179 L181,216 Z';                          fill = @('#27C2CF', '#2FD9C2', 144, 204, 181, 198); detail = $true }
    @{ d = 'M48,82 C36,100 34,140 44,160 C54,180 84,180 110,168 C150,150 190,125 207,100'; stroke = $ribbon; width = 10; mid = 15; cap = $true; detail = $true }
)

function ConvertTo-Brush($fill) {
    if ($fill.Count -eq 1) { return [Windows.Media.SolidColorBrush]::new([Windows.Media.ColorConverter]::ConvertFromString($fill[0])) }
    $brush = [Windows.Media.LinearGradientBrush]::new(
        [Windows.Media.ColorConverter]::ConvertFromString($fill[0]), [Windows.Media.ColorConverter]::ConvertFromString($fill[1]),
        [Windows.Point]::new($fill[2], $fill[3]), [Windows.Point]::new($fill[4], $fill[5]))
    $brush.MappingMode = 'Absolute'
    return $brush
}

function New-IconVisual([double] $size) {
    $visual = [Windows.Media.DrawingVisual]::new()
    $dc = $visual.RenderOpen()
    $dc.PushTransform([Windows.Media.ScaleTransform]::new($size / 256, $size / 256))
    $small = $size -le 24
    $middle = $size -le 48 -and -not $small
    foreach ($s in $shapes) {
        if ($small -and ($s.detail -or $s.fine)) { continue }
        if ($middle -and $s.fine) { continue }
        if (-not $small -and $s.small) { continue }
        $geometry = [Windows.Media.Geometry]::Parse($s.d)
        if ($small -and $s.body) { $geometry = $geometry.Clone(); $geometry.Transform = [Windows.Media.ScaleTransform]::new(1.35, 1.35, 128, 128) }
        $brush = if ($s.fill) { ConvertTo-Brush $s.fill } else { $null }
        $pen = $null
        if ($s.stroke) {
            $width = if ($middle -and $s.mid) { $s.mid } else { $s.width }
            $pen = [Windows.Media.Pen]::new((ConvertTo-Brush @($s.stroke)), $width)
            if ($s.cap) { $pen.StartLineCap = 'Round'; $pen.EndLineCap = 'Round'; $pen.LineJoin = 'Round' }
        }
        $dc.DrawGeometry($brush, $pen, $geometry)
    }
    $dc.Pop()
    $dc.Close()
    return $visual
}

function New-IconBitmap([int] $size) {
    $bitmap = [Windows.Media.Imaging.RenderTargetBitmap]::new($size, $size, 96, 96, [Windows.Media.PixelFormats]::Pbgra32)
    $bitmap.Render((New-IconVisual $size))
    $bitmap.Freeze()
    return $bitmap
}

function Get-PngBytes($bitmap) {
    $encoder = [Windows.Media.Imaging.PngBitmapEncoder]::new()
    $encoder.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($bitmap))
    $stream = [IO.MemoryStream]::new()
    $encoder.Save($stream)
    return , $stream.ToArray()
}

New-Item -ItemType Directory -Force -Path $OutFolder | Out-Null
New-Item -ItemType Directory -Force -Path (Split-Path $PreviewFile) | Out-Null

# The SVG, from the same shapes.
$svg = [Text.StringBuilder]::new()
[void] $svg.AppendLine('<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 256 256" width="256" height="256">')
[void] $svg.AppendLine('  <defs>')
for ($i = 0; $i -lt $shapes.Count; $i++) {
    $f = $shapes[$i].fill
    if ($f -and $f.Count -gt 1 -and -not $shapes[$i].small) {
        [void] $svg.AppendLine("    <linearGradient id=`"g$i`" gradientUnits=`"userSpaceOnUse`" x1=`"$($f[2])`" y1=`"$($f[3])`" x2=`"$($f[4])`" y2=`"$($f[5])`"><stop offset=`"0`" stop-color=`"$($f[0])`"/><stop offset=`"1`" stop-color=`"$($f[1])`"/></linearGradient>")
    }
    $k = @($shapes[$i].stroke)
    if ($shapes[$i].stroke -and $k.Count -gt 1 -and -not $shapes[$i].small) {
        [void] $svg.AppendLine("    <linearGradient id=`"s$i`" gradientUnits=`"userSpaceOnUse`" x1=`"$($k[2])`" y1=`"$($k[3])`" x2=`"$($k[4])`" y2=`"$($k[5])`"><stop offset=`"0`" stop-color=`"$($k[0])`"/><stop offset=`"1`" stop-color=`"$($k[1])`"/></linearGradient>")
    }
}
[void] $svg.AppendLine('  </defs>')
for ($i = 0; $i -lt $shapes.Count; $i++) {
    $s = $shapes[$i]
    if ($s.small) { continue }
    $fill = if (-not $s.fill) { 'none' } elseif ($s.fill.Count -eq 1) { $s.fill[0] } else { "url(#g$i)" }
    $k = @($s.stroke)
    $colour = if ($k.Count -gt 1) { "url(#s$i)" } else { $k[0] }
    $caps = if ($s.cap) { ' stroke-linecap="round" stroke-linejoin="round"' } else { '' }
    $stroke = if ($s.stroke) { " stroke=`"$colour`" stroke-width=`"$($s.width)`"$caps" } else { '' }
    [void] $svg.AppendLine("  <path d=`"$($s.d)`" fill=`"$fill`"$stroke/>")
}
[void] $svg.AppendLine('</svg>')
[IO.File]::WriteAllText((Join-Path $OutFolder "$Name.svg"), $svg.ToString(), [Text.UTF8Encoding]::new($false))

# The .ico: PNG images at each size.
$sizes = 16, 20, 24, 32, 40, 48, 64, 128, 256
$bitmaps = @{}
$pngs = @{}
foreach ($size in $sizes) { $bitmaps[$size] = New-IconBitmap $size; $pngs[$size] = Get-PngBytes $bitmaps[$size] }
[IO.File]::WriteAllBytes((Join-Path $OutFolder "$Name.png"), $pngs[256])

$ico = [IO.MemoryStream]::new()
$writer = [IO.BinaryWriter]::new($ico)
$writer.Write([uint16] 0); $writer.Write([uint16] 1); $writer.Write([uint16] $sizes.Count)
$offset = 6 + 16 * $sizes.Count
foreach ($size in $sizes) {
    $writer.Write([byte] ($size % 256)); $writer.Write([byte] ($size % 256)); $writer.Write([byte] 0); $writer.Write([byte] 0)
    $writer.Write([uint16] 1); $writer.Write([uint16] 32)
    $writer.Write([uint32] $pngs[$size].Length); $writer.Write([uint32] $offset)
    $offset += $pngs[$size].Length
}
foreach ($size in $sizes) { $writer.Write($pngs[$size]) }
$writer.Flush()
[IO.File]::WriteAllBytes((Join-Path $OutFolder "$Name.ico"), $ico.ToArray())

# The preview: the large icon, each small size on a light and a dark strip, and 16 and 32 enlarged pixel for pixel.
$sheet = [Windows.Media.DrawingVisual]::new()
$dc = $sheet.RenderOpen()
$light = [Windows.Media.SolidColorBrush]::new([Windows.Media.ColorConverter]::ConvertFromString('#F3F3F3'))
$dark = [Windows.Media.SolidColorBrush]::new([Windows.Media.ColorConverter]::ConvertFromString('#202020'))
$dc.DrawRectangle($light, $null, [Windows.Rect]::new(0, 0, 900, 280))
$dc.DrawRectangle($dark, $null, [Windows.Rect]::new(0, 280, 900, 280))
foreach ($row in 0, 1) {
    $top = $row * 280
    $dc.DrawImage($bitmaps[256], [Windows.Rect]::new(12, $top + 12, 256, 256))
    $x = 290
    foreach ($size in 64, 48, 32, 24, 20, 16) {
        $dc.DrawImage($bitmaps[$size], [Windows.Rect]::new($x, $top + 20, $size, $size))
        $x += $size + 16
    }
    $group = [Windows.Media.DrawingGroup]::new()
    [Windows.Media.RenderOptions]::SetBitmapScalingMode($group, 'NearestNeighbor')
    $g = $group.Open()
    $g.DrawImage($bitmaps[32], [Windows.Rect]::new(290, $top + 110, 160, 160))
    $g.DrawImage($bitmaps[16], [Windows.Rect]::new(470, $top + 110, 160, 160))
    $g.DrawImage($bitmaps[24], [Windows.Rect]::new(650, $top + 110, 168, 168))
    $g.Close()
    $dc.DrawDrawing($group)
}
$dc.Close()
$sheetBitmap = [Windows.Media.Imaging.RenderTargetBitmap]::new(900, 560, 96, 96, [Windows.Media.PixelFormats]::Pbgra32)
$sheetBitmap.Render($sheet)
[IO.File]::WriteAllBytes($PreviewFile, (Get-PngBytes $sheetBitmap))

"Wrote $Name.svg, $Name.png, $Name.ico ($([Math]::Round($ico.Length / 1KB)) KB, sizes $($sizes -join ', ')) and the preview."
