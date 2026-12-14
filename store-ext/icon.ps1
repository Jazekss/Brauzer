param([string]$Glyph, [string]$Color, [string]$OutDir)
# Paplašinājuma ikona: Segoe Fluent simbols uz krāsaina noapaļota kvadrāta (16, 32, 48, 128 px)
Add-Type -AssemblyName PresentationFramework, PresentationCore, WindowsBase
$g = [char][Convert]::ToInt32($Glyph, 16)
foreach ($s in 16, 32, 48, 128) {
  $dv = New-Object Windows.Media.DrawingVisual
  $dc = $dv.RenderOpen()
  $bg = New-Object Windows.Media.SolidColorBrush ([Windows.Media.ColorConverter]::ConvertFromString($Color))
  $r = $s * 0.22
  $dc.DrawRoundedRectangle($bg, $null, (New-Object Windows.Rect 0, 0, $s, $s), $r, $r)
  $font = $null
  foreach ($f in 'Segoe Fluent Icons', 'Segoe MDL2 Assets') { $ff = New-Object Windows.Media.FontFamily $f; if ($ff.FamilyTypefaces.Count -gt 0) { $font = $ff; break } }
  $tf = New-Object Windows.Media.Typeface $font, ([Windows.FontStyles]::Normal), ([Windows.FontWeights]::Normal), ([Windows.FontStretches]::Normal)
  $ft = New-Object Windows.Media.FormattedText ([string]$g), ([Globalization.CultureInfo]::InvariantCulture), ([Windows.FlowDirection]::LeftToRight), $tf, ($s * 0.6), ([Windows.Media.Brushes]::White), 1.0
  $dc.DrawText($ft, (New-Object Windows.Point (($s - $ft.Width) / 2), (($s - $ft.Height) / 2)))
  $dc.Close()
  $bmp = New-Object Windows.Media.Imaging.RenderTargetBitmap $s, $s, 96, 96, ([Windows.Media.PixelFormats]::Pbgra32)
  $bmp.Render($dv)
  $enc = New-Object Windows.Media.Imaging.PngBitmapEncoder
  $enc.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($bmp))
  $fs = [IO.File]::Create((Join-Path $OutDir "icon$s.png")); $enc.Save($fs); $fs.Close()
}
