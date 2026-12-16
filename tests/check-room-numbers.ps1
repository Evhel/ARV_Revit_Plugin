param([string]$RepositoryRoot=(Split-Path $PSScriptRoot -Parent))
$ErrorActionPreference='Stop'
$locator=Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
$msbuild=& $locator -latest -products '*' -find 'MSBuild\**\Bin\MSBuild.exe' | Select-Object -First 1
$csc=Join-Path (Split-Path $msbuild) 'Roslyn\csc.exe'
$out=Join-Path $RepositoryRoot 'artifacts\room-number-review'
New-Item -ItemType Directory -Path $out -Force | Out-Null
$runner=Join-Path $out 'RoomNumberUpdateTests.exe'
& $csc /nologo /target:exe /langversion:7.3 /r:System.Core.dll "/out:$runner" (Join-Path $RepositoryRoot 'src\Productivity\RoomNumberUpdateLogic.cs') (Join-Path $RepositoryRoot 'tests\RoomNumberUpdateTests.cs')
if($LASTEXITCODE -ne 0){throw 'Room-number checks did not compile.'}
& $runner
if($LASTEXITCODE -ne 0){throw 'Room-number checks failed.'}
