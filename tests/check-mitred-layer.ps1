param([string]$RepositoryRoot=(Split-Path $PSScriptRoot -Parent),[string]$GeometryPath)
$ErrorActionPreference='Stop'
$out=Join-Path $RepositoryRoot 'artifacts/mitred-layer-tests'
New-Item -ItemType Directory -Force $out | Out-Null
$locator=Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio/Installer/vswhere.exe'
$msbuild=& $locator -latest -products '*' -find 'MSBuild\**\Bin\MSBuild.exe' | Select-Object -First 1
$csc=Join-Path (Split-Path $msbuild -Parent) 'Roslyn/csc.exe'
$exe=Join-Path $out 'Checks.exe'
& $csc /nologo /target:exe /langversion:7.3 /r:System.Core.dll /r:System.Runtime.Serialization.dll "/out:$exe" (Join-Path $RepositoryRoot 'src/Productivity/MitredSkin.cs') (Join-Path $RepositoryRoot 'src/Productivity/GeneralLayerMesh.cs') (Join-Path $RepositoryRoot 'src/Productivity/LayerSurfaceDirection.cs') (Join-Path $RepositoryRoot 'tests/MitredLayerTests.cs')
if($LASTEXITCODE -ne 0){throw 'Mitred layer tests did not compile.'}
if($GeometryPath){& $exe $GeometryPath}else{& $exe}
if($LASTEXITCODE -ne 0){throw 'Mitred layer tests failed.'}
