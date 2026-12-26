param([string]$RepositoryRoot=(Split-Path $PSScriptRoot -Parent))
$ErrorActionPreference='Stop'
$out=Join-Path $RepositoryRoot 'artifacts/tessellation-scale-tests'
New-Item -ItemType Directory -Force $out | Out-Null
$locator=Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio/Installer/vswhere.exe'
$msbuild=& $locator -latest -products '*' -find 'MSBuild\**\Bin\MSBuild.exe' | Select-Object -First 1
$csc=Join-Path (Split-Path $msbuild -Parent) 'Roslyn/csc.exe'
$exe=Join-Path $out 'Checks.exe'
& $csc /nologo /warnaserror+ /target:exe /langversion:7.3 "/out:$exe" (Join-Path $RepositoryRoot 'src/Productivity/TessellationScale.cs') (Join-Path $RepositoryRoot 'tests/TessellationScaleTests.cs')
if($LASTEXITCODE -ne 0){throw 'Tessellation scale tests did not compile.'}
& $exe
if($LASTEXITCODE -ne 0){throw 'Tessellation scale tests failed.'}
