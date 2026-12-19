param([string]$Exe="$PSScriptRoot\SnapInk.exe")
$ErrorActionPreference='Stop'
Add-Type -AssemblyName PresentationCore,WindowsBase,PresentationFramework
$asm=[Reflection.Assembly]::Load([IO.File]::ReadAllBytes($Exe))
$store=$asm.GetType('Editor').GetMethod('Store',[Reflection.BindingFlags]'NonPublic,Static')
$img=[Windows.Media.Imaging.BitmapSource]::Create(2,2,96,96,[Windows.Media.PixelFormats]::Bgr32,$null,[byte[]]::new(16),8)
$base=Join-Path $PSScriptRoot ('NamingTest-'+[Guid]::NewGuid().ToString('N'))
$a=Join-Path $base 'test'
$b=Join-Path $base '实验 2_A'
function Assert-Name([string]$dir,[string]$expected){
 $outFile=$store.Invoke($null,[object[]]@($img,$dir))
 if([IO.Path]::GetFileName($outFile) -cne $expected){throw "Unexpected: $outFile"}
 $read=[Windows.Media.Imaging.BitmapFrame]::Create([uri]$outFile,[Windows.Media.Imaging.BitmapCreateOptions]::None,[Windows.Media.Imaging.BitmapCacheOption]::OnLoad)
 if($read.PixelWidth -ne 2){throw 'PNG error'}
 "PASS $expected"
}
Assert-Name $a 'test_001.png'
Assert-Name "$a\" 'test_002.png'
Assert-Name $b '实验 2_A_001.png'
foreach($name in 'TEST_7.PNG','test_024_copy.png','test_123.jpg','other_345.png','拾帧_2026-12-19_16-00-00_001.png'){[IO.File]::WriteAllText("$a\$name",'preserve')}
Assert-Name $a 'test_008.png'
if([IO.File]::ReadAllText("$a\TEST_7.PNG") -ne 'preserve'){throw 'File overwritten'}
[IO.File]::WriteAllText("$b\实验 2_A_999.png",'preserve')
Assert-Name $b '实验 2_A_1000.png'
Assert-Name $a 'test_009.png'
if(Get-ChildItem -LiteralPath $base -Recurse -Filter '*.tmp'){throw 'Temporary files left behind'}
"Verified version $($asm.GetName().Version)"
