# Render the sample's code brackets at the actual APPX tile dimensions.
Add-Type -AssemblyName System.Drawing
function New-SampleIcon([string]$Name, [int]$Width, [int]$Height) {
    $bitmap = [Drawing.Bitmap]::new($Width, $Height)
    $graphics = [Drawing.Graphics]::FromImage($bitmap)
    $white = [Drawing.Pen]::new([Drawing.Color]::White, 7)
    $accent = [Drawing.Pen]::new([Drawing.ColorTranslator]::FromHtml('#97E9FF'), 7)
    try {
        $graphics.Clear([Drawing.ColorTranslator]::FromHtml('#0067C0'))
        $graphics.SmoothingMode = 'AntiAlias'
        $graphics.TranslateTransform(($Width - $Height) / 2, 0)
        $graphics.ScaleTransform($Height / 100, $Height / 100)
        $graphics.DrawLines($white, [Drawing.Point[]]@(
            [Drawing.Point]::new(34, 31), [Drawing.Point]::new(15, 50), [Drawing.Point]::new(34, 69)))
        $graphics.DrawLines($white, [Drawing.Point[]]@(
            [Drawing.Point]::new(66, 31), [Drawing.Point]::new(85, 50), [Drawing.Point]::new(66, 69)))
        $graphics.DrawLine($accent, 58, 22, 42, 78)
        $bitmap.Save((Join-Path $PSScriptRoot "Assets\$Name.png"), [Drawing.Imaging.ImageFormat]::Png)
    }
    finally {
        $white.Dispose()
        $accent.Dispose()
        $graphics.Dispose()
        $bitmap.Dispose()
    }
}
New-SampleIcon Square150x150Logo 150 150
New-SampleIcon Square44x44Logo 44 44
New-SampleIcon StoreLogo 50 50
New-SampleIcon Wide310x150Logo 310 150
