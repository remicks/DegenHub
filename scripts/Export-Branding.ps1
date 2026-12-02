$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$root = Split-Path $PSScriptRoot -Parent
$assets = Join-Path $root 'src/DegenHub.App/Assets'
$source = [Drawing.Image]::FromFile((Join-Path $assets 'degenhub.png'))
$images = @()
foreach ($size in @(16,20,24,32,40,48,64,128,256)) {
    $bitmap = [Drawing.Bitmap]::new($size,$size)
    $graphics = [Drawing.Graphics]::FromImage($bitmap)
    $graphics.InterpolationMode = [Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $graphics.DrawImage($source,0,0,$size,$size)
    $buffer = [IO.MemoryStream]::new()
    $bitmap.Save($buffer,[Drawing.Imaging.ImageFormat]::Png)
    $images += ,@($size,$buffer.ToArray())
    $graphics.Dispose(); $bitmap.Dispose(); $buffer.Dispose()
}
$source.Dispose()
$stream = [IO.File]::Create((Join-Path $assets 'degenhub.ico'))
$writer = [IO.BinaryWriter]::new($stream)
$writer.Write([uint16]0); $writer.Write([uint16]1); $writer.Write([uint16]$images.Count)
$offset = 6 + 16 * $images.Count
foreach ($entry in $images) {
    $dimension = if ($entry[0] -eq 256) { 0 } else { $entry[0] }
    $writer.Write([byte]$dimension); $writer.Write([byte]$dimension); $writer.Write([uint16]0)
    $writer.Write([uint16]1); $writer.Write([uint16]32)
    $writer.Write([uint32]$entry[1].Length); $writer.Write([uint32]$offset)
    $offset += $entry[1].Length
}
foreach ($entry in $images) { $writer.Write([byte[]]$entry[1]) }
$writer.Dispose(); $stream.Dispose()
[IO.File]::WriteAllBytes((Join-Path $assets 'degenhub.png'), [byte[]]$images[-1][1])

# Export the existing company artwork unchanged onto a dark setup canvas.
$art = [Drawing.Image]::FromFile((Join-Path $assets 'degenerates-inc.png'))
foreach ($spec in @(@('wizard.bmp',164,314),@('wizard-small.bmp',55,55))) {
    $bitmap = [Drawing.Bitmap]::new([int]$spec[1],[int]$spec[2])
    $graphics = [Drawing.Graphics]::FromImage($bitmap)
    $graphics.Clear([Drawing.ColorTranslator]::FromHtml('#171522'))
    $size = [Math]::Min($spec[1],$spec[2]); $y = [int](($spec[2]-$size)/2)
    $graphics.InterpolationMode = [Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $graphics.DrawImage($art,0,$y,$size,$size)
    $bitmap.Save((Join-Path $root ('packaging/'+$spec[0])),[Drawing.Imaging.ImageFormat]::Bmp)
    $graphics.Dispose(); $bitmap.Dispose()
}
$art.Dispose()
