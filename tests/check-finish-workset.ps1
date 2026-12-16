param([string]$RepositoryRoot=(Split-Path $PSScriptRoot -Parent))
$ErrorActionPreference='Stop'
$locator=Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio/Installer/vswhere.exe'
$msbuild=& $locator -latest -products '*' -find 'MSBuild\**\Bin\MSBuild.exe' | Select-Object -First 1
$csc=Join-Path (Split-Path $msbuild -Parent) 'Roslyn/csc.exe'
$out=Join-Path $RepositoryRoot 'artifacts/finish-workset';New-Item -ItemType Directory -Force $out | Out-Null
& $csc /nologo /langversion:7.3 /target:exe ('/out:'+(Join-Path $out 'Checks.exe')) (Join-Path $RepositoryRoot 'src/Productivity/FinishWallWorkset.cs') (Join-Path $RepositoryRoot 'tests/FinishWallWorksetTests.cs')
if($LASTEXITCODE -ne 0){throw 'Workset tests did not compile'}
& (Join-Path $out 'Checks.exe');if($LASTEXITCODE -ne 0){throw 'Workset tests failed'}
$source=[IO.File]::ReadAllText((Join-Path $RepositoryRoot 'src/Productivity/WallFinishCommand.cs'))
if($source.IndexOf('FinishWallWorkset.Find(Doc)') -lt 0 -or $source.IndexOf('FinishWallWorkset.Find(Doc)') -gt $source.IndexOf('WallFinishCatalogBuilder.Build') -or $source -notmatch 'Kind == "Wall" \|\| Kind == "Plinth"' -or $source -notmatch 'Wall.Create\([^;]+;\s*FinishWallWorkset.Assign\(finish,finishWorkset\);'){throw 'Missing wall/plinth command integration before creation and for each new segment'}
'PASS: workset preflight precedes settings and assignment covers each new wall segment.'
