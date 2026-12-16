param([string]$RepositoryRoot=(Split-Path $PSScriptRoot -Parent))
$ErrorActionPreference='Stop'
$locator=Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
$msbuild=& $locator -latest -products '*' -find 'MSBuild\**\Bin\MSBuild.exe' | Select-Object -First 1
$csc=Join-Path (Split-Path $msbuild) 'Roslyn\csc.exe'
$out=Join-Path $RepositoryRoot 'artifacts\finish-maintenance-review';New-Item -ItemType Directory -Path $out -Force | Out-Null
$runner=Join-Path $out 'FinishGeometryTests.exe'
& $csc /nologo /target:exe /langversion:7.3 /r:System.Core.dll "/out:$runner" (Join-Path $RepositoryRoot 'src\Productivity\FinishGeometryMath.cs') (Join-Path $RepositoryRoot 'tests\FinishGeometryTests.cs')
if($LASTEXITCODE -ne 0){throw 'Geometry checks did not compile.'}; & $runner;if($LASTEXITCODE -ne 0){throw 'Geometry checks failed.'}
$ownershipRunner=Join-Path $out 'FinishFilterOwnershipTests.exe'
& $csc /nologo /target:exe /langversion:7.3 /r:System.Core.dll "/out:$ownershipRunner" (Join-Path $RepositoryRoot 'src\Productivity\FinishFilterOwnership.cs') (Join-Path $RepositoryRoot 'tests\FinishFilterOwnershipTests.cs')
if($LASTEXITCODE -ne 0){throw 'Filter ownership checks did not compile.'}; & $ownershipRunner;if($LASTEXITCODE -ne 0){throw 'Filter ownership checks failed.'}
$graphicsRunner=Join-Path $out 'WallGraphicsBehaviorTests.exe'
& $csc /nologo /target:exe /langversion:7.3 /main:WallGraphicsBehaviorTests /r:System.Core.dll /r:System.Runtime.Serialization.dll "/out:$graphicsRunner" (Join-Path $RepositoryRoot 'src\Productivity\FinishWallGraphics.cs') (Join-Path $RepositoryRoot 'src\Productivity\FinishFilterOwnership.cs') (Join-Path $RepositoryRoot 'tests\FinishFilterOwnershipTests.cs') (Join-Path $RepositoryRoot 'tests\WallGraphicsBehaviorTests.cs')
if($LASTEXITCODE -ne 0){throw 'Graphics checks did not compile.'}; & $graphicsRunner;if($LASTEXITCODE -ne 0){throw 'Graphics checks failed.'}
Add-Type -AssemblyName PresentationFramework,PresentationCore,WindowsBase
[AppDomain]::CurrentDomain.add_AssemblyResolve({param($sender,$eventArgs) $name=([Reflection.AssemblyName]::new($eventArgs.Name)).Name;$path=Join-Path 'C:\Program Files\Autodesk\Revit 2022' ($name+'.dll');if(Test-Path $path){return [Reflection.Assembly]::LoadFrom($path)};return $null})
$assembly=[Reflection.Assembly]::LoadFrom((Join-Path $RepositoryRoot 'src\Productivity\bin\Release\Arv.Productivity.dll'))
$owner=$assembly.GetType('ARV.Productivity.FinishFilterOwnership',$true)
$legacy=$owner.GetMethod('LegacyName',[Reflection.BindingFlags]'NonPublic,Static')
foreach($case in @(@('_ARV_finish_123_101_ABCDEF012345',$true),@('_ARV_finish_123_101_ABCDEF012345 (2)',$true),@('_ARV_p_101_ABCDEF012345',$false),@('_ARV_wall_outline_123',$false),@('_ARV_finish_manual',$false))){if($legacy.Invoke($null,[object[]]@($case[0])) -ne $case[1]){throw 'Incorrect legacy filter recognition.'}}
$type=$assembly.GetType('ARV.Productivity.FinishContourWindow',$true)
$window=[Activator]::CreateInstance($type,[Reflection.BindingFlags]'Instance,NonPublic',$null,[object[]]@(),$null)
if($window.Width -gt 540 -or $window.Height -gt 440 -or $window.ResizeMode -ne 'NoResize'){throw 'Contour dialog must be compact and fixed.'}
$fields=[Reflection.BindingFlags]'Instance,NonPublic'
foreach($name in 'Floors','Ceilings'){if($type.GetField($name,$fields).GetValue($window).IsChecked -ne $true){throw 'Missing default checkbox.'}}
$area=$type.GetField('Area',$fields).GetValue($window);if($area.Items.Count -ne 3){throw 'Expected three scopes.'}
$content=$window.Content;$window.Content=$null
$frame=[Windows.Controls.Border]::new();$frame.Background=$window.FindResource('Arv.Background');$frame.Child=$content
foreach($dpi in 96,144){
 $width=504;$height=380
 $frame.Measure([Windows.Size]::new($width,$height));$frame.Arrange([Windows.Rect]::new(0,0,$width,$height));$frame.UpdateLayout()
 $bitmap=[Windows.Media.Imaging.RenderTargetBitmap]::new([int]($width*$dpi/96),[int]($height*$dpi/96),$dpi,$dpi,[Windows.Media.PixelFormats]::Pbgra32);$bitmap.Render($frame)
 $encoder=[Windows.Media.Imaging.PngBitmapEncoder]::new();$encoder.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($bitmap));$stream=[IO.File]::Create((Join-Path $out ('contours-'+$dpi+'.png')));try{$encoder.Save($stream)}finally{$stream.Dispose()}
}
$window.Close()
'PASS: legacy filter recognition; actual compiled contour window, two checkboxes, three scopes, 96/144 DPI. No Revit execution.'
