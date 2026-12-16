param([string]$RepositoryRoot=(Split-Path $PSScriptRoot -Parent))
$ErrorActionPreference='Stop'
function Extract($source,$name){$start=$source.IndexOf($name);if($start -lt 0){throw $name};$i=$source.IndexOf('{',$start);$depth=1;$end=$i+1;while($depth){if($source[$end] -eq '{'){$depth++}elseif($source[$end] -eq '}'){$depth--};$end++};$source.Substring($start,$end-$start)}
$catalog=[IO.File]::ReadAllText((Join-Path $RepositoryRoot 'src/Productivity/WallFinishCatalog.cs'))
$models=[IO.File]::ReadAllText((Join-Path $RepositoryRoot 'src/Productivity/WallFinishModels.cs'))
$actual='using System;using System.Linq;using System.Collections.Generic;'+(Extract $models 'public static class RoomParameterPolicy')+'public class CatalogProbe{'+(Extract $catalog 'private static bool ArchitecturalRoomParameter')+(Extract $catalog 'private static void ReadParameters')+'public static Dictionary<string,WFParameter> Read(Element e){var c=new Dictionary<string,WFParameter>();ReadParameters(e,c,null,false,true);return c;}}'
$out=Join-Path $RepositoryRoot 'artifacts/room-parameter-groups';New-Item -ItemType Directory -Force $out|Out-Null
[IO.File]::WriteAllText((Join-Path $out 'ActualCatalog.cs'),$actual,[Text.UTF8Encoding]::new($true))
$locator=Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio/Installer/vswhere.exe'
$msbuild=& $locator -latest -products '*' -find 'MSBuild\**\Bin\MSBuild.exe'|Select-Object -First 1
$csc=Join-Path (Split-Path $msbuild -Parent) 'Roslyn/csc.exe'
& $csc /nologo /target:exe /langversion:7.3 ('/out:'+(Join-Path $out 'Checks.exe')) (Join-Path $out 'ActualCatalog.cs') (Join-Path $RepositoryRoot 'tests/RoomParameterGroupTests.cs')
if($LASTEXITCODE -ne 0){throw 'Room parameter regression did not compile.'}
& (Join-Path $out 'Checks.exe');if($LASTEXITCODE -ne 0){throw 'Room parameter regression failed.'}
