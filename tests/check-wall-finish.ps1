param([string]$RepositoryRoot=(Split-Path $PSScriptRoot -Parent))
$ErrorActionPreference='Stop'
$locator=Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio/Installer/vswhere.exe'
$msbuild=& $locator -latest -products '*' -find 'MSBuild\**\Bin\MSBuild.exe'|Select-Object -First 1
$csc=Join-Path (Split-Path $msbuild -Parent) 'Roslyn/csc.exe'
$out=Join-Path $RepositoryRoot 'artifacts/floor-schedule-20261027/ui';New-Item -ItemType Directory -Path $out -Force|Out-Null
& $csc /nologo /target:exe /langversion:7.3 /r:System.Runtime.Serialization.dll ('/out:'+(Join-Path $out 'WallFinishTests.exe')) (Join-Path $RepositoryRoot 'src/Productivity/WallFinishModels.cs') (Join-Path $RepositoryRoot 'src/Productivity/FloorScheduleModels.cs') (Join-Path $RepositoryRoot 'src/Productivity/ToolMath.cs') (Join-Path $RepositoryRoot 'tests/WallFinishTests.cs')
if($LASTEXITCODE -ne 0){throw 'Settings checks did not compile.'};& (Join-Path $out 'WallFinishTests.exe');if($LASTEXITCODE -ne 0){throw 'Settings checks failed.'}
$wpf=Join-Path ([Runtime.InteropServices.RuntimeEnvironment]::GetRuntimeDirectory()) 'WPF'
$references=@('/r:System.Runtime.Serialization.dll',('/r:'+(Join-Path $wpf 'PresentationCore.dll')),('/r:'+(Join-Path $wpf 'PresentationFramework.dll')),('/r:'+(Join-Path $wpf 'WindowsBase.dll')),'/r:System.Xaml.dll',('/r:'+(Join-Path $RepositoryRoot 'src/Productivity/bin/Release/Arv.Productivity.dll')))
& $csc /nologo /target:exe /platform:x64 /langversion:7.3 $references ('/out:'+(Join-Path $out 'WallFinishUiProbe.exe')) (Join-Path $RepositoryRoot 'tests/WallFinishUiProbe.cs')
if($LASTEXITCODE -ne 0){throw 'WPF checks did not compile.'}
Copy-Item -LiteralPath (Join-Path $RepositoryRoot 'src/Productivity/bin/Release/Arv.Productivity.dll') -Destination $out -Force
& (Join-Path $out 'WallFinishUiProbe.exe') $out;if($LASTEXITCODE -ne 0){throw 'WPF checks failed.'}
