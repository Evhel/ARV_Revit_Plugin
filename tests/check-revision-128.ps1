param([string]$RepositoryRoot=(Split-Path $PSScriptRoot -Parent))
$ErrorActionPreference='Stop'
function Method($source,$name){$start=$source.IndexOf($name);if($start -lt 0){throw ('Missing method '+$name)};$open=$source.IndexOf('{',$start);$depth=1;$end=$open+1;while($depth -gt 0){if($source[$end] -eq '{'){$depth++}elseif($source[$end] -eq '}'){$depth--};$end++};return $source.Substring($start,$end-$start)}
$out=Join-Path $RepositoryRoot 'artifacts/revision-128';New-Item -ItemType Directory -Force $out | Out-Null
$loader=[IO.File]::ReadAllText((Join-Path $RepositoryRoot 'src/LayerFlag/FlagFamily.cs'))
$loadMethod=(Method $loader 'public static void EnsureLoaded').Replace('System.IO.File.Exists','FixtureFiles.Exists')
$areas=[IO.File]::ReadAllText((Join-Path $RepositoryRoot 'src/FinishingSchedulePlugin/Command.cs'))
$areaMethods=(Method $areas 'private void SetRoomParameterWithAreas').Replace('private void','public void')+(Method $areas 'private string FormatAreaListOrdered').Replace('private string','public string')
$fixture='using System;using System.Linq;using System.Collections.Generic;using Autodesk.Revit.DB;namespace ARV.LayerFlag{internal static class FlagFamily{'+$loadMethod+'}} public class MaterialArea{public string MaterialName;public double Area;}public class AreaFixture{'+$areaMethods+'}'
[IO.File]::WriteAllText((Join-Path $out 'ActualMethods.cs'),$fixture,[Text.UTF8Encoding]::new($true))
$locator=Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio/Installer/vswhere.exe';$msbuild=& $locator -latest -products '*' -find 'MSBuild\**\Bin\MSBuild.exe' | Select-Object -First 1;$csc=Join-Path (Split-Path $msbuild -Parent) 'Roslyn/csc.exe'
& $csc /nologo /target:exe /langversion:7.3 ('/out:'+(Join-Path $out 'Checks.exe')) (Join-Path $out 'ActualMethods.cs') (Join-Path $RepositoryRoot 'src/LayerFlag/FlagCutVisibility.cs') (Join-Path $RepositoryRoot 'src/Productivity/MasonryPlanIntervals.cs') (Join-Path $RepositoryRoot 'src/Productivity/RoomTagCornerPlacement.cs') (Join-Path $RepositoryRoot 'tests/Revision128Doubles.cs') (Join-Path $RepositoryRoot 'tests/Revision128Tests.cs')
if($LASTEXITCODE -ne 0){throw 'Revision tests did not compile'}
& (Join-Path $out 'Checks.exe');if($LASTEXITCODE -ne 0){throw 'Revision tests failed'}
