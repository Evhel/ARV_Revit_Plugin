param([string]$RepositoryRoot=(Split-Path $PSScriptRoot -Parent),[string]$GeometryPath)
$ErrorActionPreference='Stop'
$out=Join-Path $RepositoryRoot 'artifacts/waterproofing-projection-tests'
New-Item -ItemType Directory -Force $out|Out-Null
$csc='C:\Program Files\Microsoft Visual Studio\2022\Community\MSBuild\Current\Bin\Roslyn\csc.exe'
$exe=Join-Path $out 'Checks.exe'
& $csc /nologo /warnaserror+ /target:exe /langversion:7.3 /r:System.Core.dll /r:System.Runtime.Serialization.dll "/out:$exe" (Join-Path $RepositoryRoot 'src/Productivity/FoundationWaterproofingProjection.cs') (Join-Path $RepositoryRoot 'tests/WaterproofingProjectionTests.cs')
if($LASTEXITCODE -ne 0){throw 'Projection checks did not compile.'}
if($GeometryPath){& $exe $GeometryPath}else{& $exe}
if($LASTEXITCODE -ne 0){throw 'Projection checks failed.'}
