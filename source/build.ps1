$ErrorActionPreference='Stop'
Set-Location -LiteralPath $PSScriptRoot
Add-Type -AssemblyName System.Drawing
$png=New-Object IO.MemoryStream
$b=New-Object Drawing.Bitmap 128,128
$g=[Drawing.Graphics]::FromImage($b)
$g.SmoothingMode='AntiAlias'
$p=New-Object Drawing.Drawing2D.GraphicsPath
foreach($arc in @(@(2,2,180),@(70,2,270),@(70,70,0),@(2,70,90))){$p.AddArc($arc[0],$arc[1],56,56,$arc[2],90)}
$p.CloseFigure()
$g.FillPath([Drawing.SolidBrush]::new([Drawing.ColorTranslator]::FromHtml('#F29B76')),$p)
$ink=[Drawing.SolidBrush]::new([Drawing.ColorTranslator]::FromHtml('#302521'))
$pen=[Drawing.Pen]::new($ink,9)
$pen.StartCap='Round'
$pen.EndCap='Round'
$pen.LineJoin='Round'
$g.TranslateTransform(64,64)
1..4 | ForEach-Object {
 $g.DrawLines($pen,[Drawing.Point[]]@([Drawing.Point]::new(-35,-16),[Drawing.Point]::new(-35,-35),[Drawing.Point]::new(-16,-35)))
 $g.RotateTransform(90)
}
$g.FillEllipse($ink,-16,-16,32,32)
$g.Dispose()
$b.Save($png,[Drawing.Imaging.ImageFormat]::Png)
$b.Dispose()
$f=[IO.BinaryWriter]::new([IO.File]::Create("$PSScriptRoot\SnapInk.ico"))
$f.Write([byte[]](0,0,1,0,1,0,128,128,0,0,1,0,32,0))
$f.Write([int]$png.Length)
$f.Write([int]22)
$f.Write($png.ToArray())
$f.Close()
$fw="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
& "$fw\csc.exe" /nologo /codepage:65001 /optimize+ /target:winexe /platform:x64 /out:SnapInk.exe /win32manifest:app.manifest /win32icon:SnapInk.ico /resource:settings.xaml /resource:SnapInk.ico /lib:"$fw\WPF" /r:WindowsBase.dll,PresentationCore.dll,PresentationFramework.dll,System.Xaml.dll,System.Windows.Forms.dll,System.Drawing.dll,Microsoft.CSharp.dll Main.cs Editor.cs
if ($LASTEXITCODE) {throw "Compilation failed"}
