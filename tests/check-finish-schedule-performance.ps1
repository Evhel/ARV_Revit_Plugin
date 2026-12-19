param([string]$RepositoryRoot=(Split-Path $PSScriptRoot -Parent))
$ErrorActionPreference='Stop'
function Method($source,$name){
 $start=$source.IndexOf($name);if($start -lt 0){throw ('Missing method '+$name)}
 $open=$source.IndexOf('{',$start);$depth=1;$end=$open+1
 while($depth -gt 0){if($source[$end] -eq '{'){$depth++}elseif($source[$end] -eq '}'){$depth--};$end++}
 return $source.Substring($start,$end-$start)
}
$out=Join-Path $RepositoryRoot 'artifacts/finish-schedule-performance';New-Item -ItemType Directory -Path $out -Force | Out-Null
$old=[IO.File]::ReadAllText((Join-Path $RepositoryRoot 'tests/fixtures/finish-schedule/Command_1.31.1.cs.txt'))
$new=[IO.File]::ReadAllText((Join-Path $RepositoryRoot 'src/FinishingSchedulePlugin/Command.cs'))
$using='using ArvId=System.Int32;using ARV.Common;using System;using System.Collections.Generic;using System.Linq;using Autodesk.Revit.DB;using Autodesk.Revit.DB.Architecture;'
$fixture=$using
foreach($entry in @(@('LegacyCommand',$old),@('OptimizedCommand',$new))){
 $source=$entry[1];$start=$source.IndexOf('        private string ProcessRooms');$end=$source.IndexOf('    public class RoomGroupData')
 $fixture+='namespace FinishingSchedulePlugin {public class '+$entry[0]+'{'+$source.Substring($start,$end-$start)+'}'
}
$fixture+='namespace FinishingSchedulePlugin {'+$new.Substring($new.IndexOf('    public class RoomGroupData'))
$oldWindow=[IO.File]::ReadAllText((Join-Path $RepositoryRoot 'tests/fixtures/finish-schedule/MainWindow_1.31.1.cs.txt'))
$newWindow=[IO.File]::ReadAllText((Join-Path $RepositoryRoot 'src/FinishingSchedulePlugin/MainWindow.xaml.cs'))
foreach($entry in @(@('LegacyWindow',$oldWindow),@('OptimizedWindow',$newWindow))){$fixture+='namespace FinishingSchedulePlugin {public class '+$entry[0]+'{'+(Method $entry[1] 'private List<string> GetTypeParameterValues')+'}}'}
$support=[IO.File]::ReadAllText((Join-Path $RepositoryRoot 'src/Common/RevitSupport.cs'))
$fixture+='namespace ARV.Common {public static class RevitSupport {'
foreach($name in @('public static string Text','public static Parameter Require','public static void SetText','public static void SetNumber')){$fixture+=Method $support $name}
$fixture+='}internal static class ElementIds{internal static int GetIdValue(this Autodesk.Revit.DB.ElementId id)=>id.IntegerValue;internal static Autodesk.Revit.DB.ElementId Create(long id)=>new Autodesk.Revit.DB.ElementId(checked((int)id));}}'
# Parameter binding is a Revit integration boundary; use an in-memory binding for calculation tests.
$flag=[IO.File]::ReadAllText((Join-Path $RepositoryRoot 'src/Common/RoomFinishFlag.cs'))
$fixture+='namespace ARV.Common{internal static class RoomFinishFlag{internal static void Ensure(Document doc,string name){foreach(var room in doc.Elements.OfType<Room>()){if(!room.Parameters.ContainsKey(name))room.Add(name,0,StorageType.Integer);}}'+(Method $flag 'internal static void Set')+'}}'
$actual=Join-Path $out 'ActualMethods.cs';[IO.File]::WriteAllText($actual,$fixture,[Text.UTF8Encoding]::new($true))
$locator=Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio/Installer/vswhere.exe'
$msbuild=& $locator -latest -products '*' -find 'MSBuild\**\Bin\MSBuild.exe' | Select-Object -First 1
$csc=Join-Path (Split-Path $msbuild -Parent) 'Roslyn/csc.exe'
$runner=Join-Path $out 'FinishSchedulePerformanceTests.exe'
& $csc /nologo /target:exe /langversion:7.3 /r:System.Core.dll "/out:$runner" $actual (Join-Path $RepositoryRoot 'src/FinishingSchedulePlugin/SkirtingSummary.cs') (Join-Path $RepositoryRoot 'src/Common/Algorithms.cs') (Join-Path $RepositoryRoot 'tests/FinishSchedulePerformanceDoubles.cs') (Join-Path $RepositoryRoot 'tests/FinishSchedulePerformanceTests.cs')
if($LASTEXITCODE -ne 0){throw 'Performance/equivalence tests did not compile.'}
& $runner;if($LASTEXITCODE -ne 0){throw 'Performance/equivalence tests failed.'}
