param([string]$RepositoryRoot=(Split-Path $PSScriptRoot -Parent))
$ErrorActionPreference='Stop'
$out=Join-Path $RepositoryRoot 'artifacts/layer-surface-direction-tests'
New-Item -ItemType Directory -Force $out | Out-Null
$locator=Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio/Installer/vswhere.exe'
$msbuild=& $locator -latest -products '*' -find 'MSBuild\**\Bin\MSBuild.exe' | Select-Object -First 1
$csc=Join-Path (Split-Path $msbuild -Parent) 'Roslyn/csc.exe'
$exe=Join-Path $out 'Checks.exe'
& $csc /nologo /warnaserror+ /target:exe /langversion:7.3 /r:System.Core.dll "/out:$exe" (Join-Path $RepositoryRoot 'src/Productivity/GeneralLayerMesh.cs') (Join-Path $RepositoryRoot 'src/Productivity/LayerSurfaceDirection.cs') (Join-Path $RepositoryRoot 'tests/LayerSurfaceDirectionTests.cs')
if($LASTEXITCODE -ne 0){throw 'Surface-direction tests did not compile.'}
& $exe
if($LASTEXITCODE -ne 0){throw 'Surface-direction tests failed.'}
