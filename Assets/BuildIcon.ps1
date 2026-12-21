# Run on Windows with PowerShell in STA mode after editing Icon.xaml.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationFramework, PresentationCore
$drawing = [Windows.Markup.XamlReader]::Parse((Get-Content -Raw -LiteralPath "$PSScriptRoot/Icon.xaml"))
$drawing.Freeze()
$sizes = 256, 128, 96, 64, 48, 40, 32, 24, 20, 16
$frames = @{}
foreach ($size in $sizes) {
    $visual = [Windows.Media.DrawingVisual]::new()
    $dc = $visual.RenderOpen()
    $scale = $size * 4 / 256
    $dc.PushTransform([Windows.Media.ScaleTransform]::new($scale, $scale))
    $dc.DrawDrawing($drawing)
    $dc.Pop()
    $dc.Close()
    $source = [Windows.Media.Imaging.RenderTargetBitmap]::new($size * 4, $size * 4, 96, 96, [Windows.Media.PixelFormats]::Pbgra32)
    $source.Render($visual)
    $bitmap = [Windows.Media.Imaging.TransformedBitmap]::new($source, [Windows.Media.ScaleTransform]::new(.25, .25))
    $png = [Windows.Media.Imaging.PngBitmapEncoder]::new()
    $png.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($bitmap))
    $stream = [IO.MemoryStream]::new()
    $png.Save($stream)
    $frames[$size] = $stream.ToArray()
    $stream.Dispose()
}
# WPF Image defaults to the smallest decoded ICO frame. Give it the full-size PNG.
[IO.File]::WriteAllBytes("$PSScriptRoot/MidiaViewer.png", $frames[256])
# ICO directory followed by one transparent PNG per resolution.
$writer = [IO.BinaryWriter]::new([IO.File]::Create("$PSScriptRoot/MidiaViewer.ico"))
try {
    $writer.Write([uint16]0)
    $writer.Write([uint16]1)
    $writer.Write([uint16]$sizes.Count)
    $offset = 6 + 16 * $sizes.Count
    foreach ($size in $sizes) {
        $writer.Write([byte]($size % 256))
        $writer.Write([byte]($size % 256))
        $writer.Write([uint16]0)
        $writer.Write([uint16]1)
        $writer.Write([uint16]32)
        $writer.Write([int]$frames[$size].Length)
        $writer.Write([int]$offset)
        $offset += $frames[$size].Length
    }
    foreach ($size in $sizes) { $writer.Write([byte[]]$frames[$size]) }
}
finally { $writer.Dispose() }
