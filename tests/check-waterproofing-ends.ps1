param([string]$RepositoryRoot=(Split-Path $PSScriptRoot -Parent),[string]$GeometryPath,[string]$OutputPath)
$ErrorActionPreference='Stop'
$out=Join-Path $RepositoryRoot 'artifacts/waterproofing-ends-tests'
New-Item -ItemType Directory -Force $out|Out-Null
$csc='C:\Program Files\Microsoft Visual Studio\2022\Community\MSBuild\Current\Bin\Roslyn\csc.exe'
$exe=Join-Path $out 'Checks.exe'
& $csc /nologo /target:exe /langversion:7.3 /r:System.Core.dll /r:System.Runtime.Serialization.dll "/out:$exe" (Join-Path $RepositoryRoot 'src/Productivity/FoundationWaterproofingEnds.cs') (Join-Path $RepositoryRoot 'tests/WaterproofingEndsTests.cs')
if($LASTEXITCODE -ne 0){throw 'End correction tests failed to compile.'}
if($GeometryPath){& $exe $GeometryPath $OutputPath}else{& $exe (Join-Path $RepositoryRoot "tests/fixtures/waterproofing-end-strips.json") (Join-Path $out "fixture-corrected.json") fixture}
if($LASTEXITCODE -ne 0){throw 'End correction tests failed.'}
$profile = Join-Path $out 'LayerProfileChecks.exe'
& $csc /nologo /target:exe /langversion:7.3 /r:System.Runtime.Serialization.dll /main:FoundationLayerProfileTests "/out:$profile" (Join-Path $RepositoryRoot 'src/Productivity/FoundationWaterproofingEnds.cs') (Join-Path $RepositoryRoot 'src/Productivity/FoundationLayerProfile.cs') (Join-Path $RepositoryRoot 'tests/WaterproofingEndsTests.cs') (Join-Path $RepositoryRoot 'tests/FoundationLayerProfileTests.cs')
if ($LASTEXITCODE -ne 0) { throw 'Layer profile tests failed to compile.' }
& $profile
if ($LASTEXITCODE -ne 0) { throw 'Layer profile tests failed.' }
