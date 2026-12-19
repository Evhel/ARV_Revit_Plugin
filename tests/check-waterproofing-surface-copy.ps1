param([string]$RepositoryRoot=(Split-Path $PSScriptRoot -Parent))
$ErrorActionPreference='Stop'
$out=Join-Path $RepositoryRoot 'artifacts/waterproofing-surface-copy-tests'
New-Item -ItemType Directory -Force $out|Out-Null
$csc='C:\Program Files\Microsoft Visual Studio\2022\Community\MSBuild\Current\Bin\Roslyn\csc.exe'
$exe=Join-Path $out 'Checks.exe'
& $csc /nologo /warnaserror+ /target:exe /langversion:7.3 /r:System.Core.dll "/out:$exe" (Join-Path $RepositoryRoot 'src/Productivity/FoundationWaterproofingSurfaceCopy.cs') (Join-Path $RepositoryRoot 'tests/WaterproofingSurfaceCopyTests.cs')
if($LASTEXITCODE -ne 0){throw 'Surface-copy checks did not compile.'}
& $exe
if($LASTEXITCODE -ne 0){throw 'Surface-copy checks failed.'}
