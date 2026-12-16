param([string]$RepositoryRoot=(Split-Path $PSScriptRoot -Parent))
$ErrorActionPreference='Stop'
$out=Join-Path $RepositoryRoot 'artifacts/waterproofing-diagnostic-tests'
New-Item -ItemType Directory -Force $out|Out-Null
$locator=Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio/Installer/vswhere.exe'
$msbuild=& $locator -latest -products '*' -find 'MSBuild\**\Bin\MSBuild.exe'|Select-Object -First 1
$csc=Join-Path (Split-Path $msbuild -Parent) 'Roslyn/csc.exe'
$runner=Join-Path $out 'Checks.exe'
& $csc /nologo /target:exe /langversion:7.3 /r:System.Core.dll /r:System.Runtime.Serialization.dll /r:System.Xml.dll "/out:$runner" (Join-Path $RepositoryRoot 'src/Productivity/FoundationWaterproofingDiagnostics.cs') (Join-Path $RepositoryRoot 'tests/WaterproofingDiagnosticTests.cs')
if($LASTEXITCODE -ne 0){throw 'Diagnostic tests did not compile.'}
& $runner $out
if($LASTEXITCODE -ne 0){throw 'Diagnostic tests failed.'}
