param([string]$RepositoryRoot=(Split-Path $PSScriptRoot -Parent))
$ErrorActionPreference='Stop'
$out=Join-Path $RepositoryRoot 'artifacts/foundation-waterproofing-tests'
New-Item -ItemType Directory -Force $out|Out-Null
$locator=Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio/Installer/vswhere.exe'
$msbuild=& $locator -latest -products '*' -find 'MSBuild\**\Bin\MSBuild.exe'|Select-Object -First 1
$csc=Join-Path (Split-Path $msbuild -Parent) 'Roslyn/csc.exe'
$runner=Join-Path $out 'Checks.exe'
& $csc /nologo /target:exe /langversion:7.3 /r:System.Core.dll "/out:$runner" (Join-Path $RepositoryRoot 'src/Productivity/FoundationWaterproofingGeometry.cs') (Join-Path $RepositoryRoot 'src/Productivity/FoundationWaterproofingView.cs') (Join-Path $RepositoryRoot 'tests/FoundationWaterproofingTests.cs')
if($LASTEXITCODE -ne 0){throw 'Waterproofing regression did not compile.'}
& $runner
if($LASTEXITCODE -ne 0){throw 'Waterproofing regression failed.'}
