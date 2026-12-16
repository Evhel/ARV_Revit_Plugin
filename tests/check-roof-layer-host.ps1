param([string]$RepositoryRoot=(Split-Path $PSScriptRoot -Parent))
$ErrorActionPreference='Stop'
$csc='C:\Program Files\Microsoft Visual Studio\2022\Community\MSBuild\Current\Bin\Roslyn\csc.exe'
$out=Join-Path $RepositoryRoot 'artifacts/roof-layer-tests'
New-Item -ItemType Directory -Force $out|Out-Null
foreach($name in @('LayerPlan','SolidValidation','Placement')){
 $files=@((Join-Path $RepositoryRoot ('src/RoofLayerHost/'+$name+'.cs')),(Join-Path $RepositoryRoot ('tests/roof-layer-host/'+$name+'Tests.cs')))
 if($name -eq 'SolidValidation'){$files+=(Join-Path $RepositoryRoot 'src/RoofLayerHost/LayerPlan.cs')}
 $exe=Join-Path $out ($name+'Tests.exe')
 & $csc /nologo /target:exe /langversion:7.3 /r:System.Core.dll "/out:$exe" @files
 if($LASTEXITCODE -ne 0){throw ('Compilation failed: '+$name)}
 & $exe
 if($LASTEXITCODE -ne 0){throw ('Tests failed: '+$name)}
}
