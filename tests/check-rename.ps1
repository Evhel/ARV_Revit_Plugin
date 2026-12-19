param([string]$RepositoryRoot=(Split-Path $PSScriptRoot -Parent))
$ErrorActionPreference='Stop'
$out=Join-Path $RepositoryRoot 'artifacts/rename-tests.exe'
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:exe /out:$out (Join-Path $RepositoryRoot 'src/CopyViewsWithRename/RenamePlan.cs') (Join-Path $RepositoryRoot 'tests/RenamePlanTests.cs')
if($LASTEXITCODE){throw 'Compilation failed'}
& $out
if($LASTEXITCODE){throw 'Rename tests failed'}
