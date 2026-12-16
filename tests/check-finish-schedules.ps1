param([string]$RepositoryRoot=(Split-Path $PSScriptRoot -Parent))
$ErrorActionPreference='Stop'
Add-Type -AssemblyName PresentationFramework,PresentationCore,WindowsBase
$out=Join-Path $RepositoryRoot 'artifacts/finish-schedules-20261027/ui';New-Item -ItemType Directory -Path $out -Force|Out-Null
$locator=Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio/Installer/vswhere.exe'
$msbuild=& $locator -latest -products '*' -find 'MSBuild\**\Bin\MSBuild.exe'|Select-Object -First 1
$csc=Join-Path (Split-Path $msbuild -Parent) 'Roslyn/csc.exe'
& $csc /nologo /target:exe /langversion:7.3 ('/out:'+(Join-Path $out 'SkirtingSummaryTests.exe')) (Join-Path $RepositoryRoot 'src/FinishingSchedulePlugin/SkirtingSummary.cs') (Join-Path $RepositoryRoot 'tests/SkirtingSummaryTests.cs')
if($LASTEXITCODE -ne 0){throw 'Quantity tests did not compile.'};& (Join-Path $out 'SkirtingSummaryTests.exe');if($LASTEXITCODE -ne 0){throw 'Quantity tests failed.'}
[AppDomain]::CurrentDomain.add_AssemblyResolve({param($s,$e) $path=Join-Path 'C:/Program Files/Autodesk/Revit 2022' (([Reflection.AssemblyName]::new($e.Name)).Name+'.dll');if(Test-Path -LiteralPath $path){return [Reflection.Assembly]::LoadFrom($path)};return $null})
foreach($project in @('WallStartSchedule','FinishingSchedulePlugin')){
 $dll=Join-Path $RepositoryRoot ('src/'+$project+'/bin/Release/'+$project+'.dll')
 $assembly=[Reflection.Assembly]::LoadFrom($dll);$type=$assembly.GetType($project+'.MainWindow',$true)
 [xml]$xaml=[IO.File]::ReadAllText((Join-Path $RepositoryRoot ('src/'+$project+'/MainWindow.xaml')))
 $xaml.DocumentElement.RemoveAttribute('Class','http://schemas.microsoft.com/winfx/2006/xaml')
 foreach($node in $xaml.SelectNodes('//*')){foreach($event in @('Click','SelectionChanged')){if($node.HasAttribute($event)){if(-not $type.GetMethod($node.GetAttribute($event),[Reflection.BindingFlags]'Instance,Public,NonPublic')){throw 'Missing event handler'};$node.RemoveAttribute($event)}}}
 $window=[Windows.Markup.XamlReader]::Load([Xml.XmlNodeReader]::new($xaml))
 if($window.ResizeMode -ne 'NoResize'){throw 'VO dialog must be fixed size.'}
 if($project -eq 'WallStartSchedule'){
  $window.FindName('FilterComboBox').ItemsSource=@('Черновая отделка стен');$window.FindName('FilterComboBox').SelectedIndex=0
  foreach($i in 1..5){$c=$window.FindName('ComboBox'+$i);$c.ItemsSource=@('— Нет —','Отделка_штукатурка_20');$c.SelectedIndex=1}
 }else{
  foreach($entry in @{cmbWalls='Чистовая отделка стен';cmbCeilings='Потолок';cmbPlinths='Отделка плинтус'}.GetEnumerator()){$c=$window.FindName($entry.Key);$c.ItemsSource=@($entry.Value);$c.SelectedIndex=0}
 }
 foreach($dpi in @(96,144)){
  $window.Show();$window.UpdateLayout();$root=[Windows.FrameworkElement]$window.Content
  $size=[Windows.Size]::new($root.ActualWidth,$root.ActualHeight)
  $bitmap=[Windows.Media.Imaging.RenderTargetBitmap]::new([int]($size.Width*$dpi/96),[int]($size.Height*$dpi/96),$dpi,$dpi,[Windows.Media.PixelFormats]::Pbgra32)
  $visual=[Windows.Media.DrawingVisual]::new();$drawing=$visual.RenderOpen();$drawing.DrawRectangle($window.Background,$null,[Windows.Rect]::new(0,0,$size.Width,$size.Height));$drawing.Close();$bitmap.Render($visual);$bitmap.Render($root)
  $encoder=[Windows.Media.Imaging.PngBitmapEncoder]::new();$encoder.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($bitmap));$stream=[IO.File]::Create((Join-Path $out ($project+'-'+$dpi+'.png')));try{$encoder.Save($stream)}finally{$stream.Dispose()};$window.Hide()
 }
 $window.Close()
}
$ribbon=[IO.File]::ReadAllText((Join-Path $RepositoryRoot 'src/ARV_Ribbon/Class1.cs'))
foreach($start in @(0,3,5)){if($ribbon -notmatch ('panel.AddStackedItems\(FinishItems\[FinishOrder\['+$start+'\]\]')){throw 'Missing finish stack.'}}
'PASS: both compiled VO window resources and handlers; compact previews at 96/144 DPI; three finish stacks declared. No Revit execution.'