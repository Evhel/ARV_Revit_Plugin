param([string]$RepositoryRoot=(Split-Path $PSScriptRoot -Parent))
$ErrorActionPreference='Stop'
function Block($source,$name){$start=$source.IndexOf($name);if($start -lt 0){throw ('Missing '+$name)};$open=$source.IndexOf('{',$start);$depth=1;$end=$open+1;while($depth -gt 0){if($source[$end] -eq '{'){$depth++}elseif($source[$end] -eq '}'){$depth--};$end++};return $source.Substring($start,$end-$start)}
function Read($name){return [IO.File]::ReadAllText((Join-Path $RepositoryRoot $name))}
$out=Join-Path $RepositoryRoot 'artifacts/quantity-schedule-performance';New-Item -ItemType Directory -Force $out | Out-Null
$oldRough=Read 'tests/fixtures/quantity-schedules/WallStartCalculator_1.31.2.cs.txt';$newRough=Read 'src/WallStartSchedule/WallStartCalculator.cs'
$oldFloor=Read 'tests/fixtures/quantity-schedules/FloorScheduleCommand_1.31.2.cs.txt';$newFloor=Read 'src/Productivity/FloorScheduleCommand.cs'
$oldCore=Read 'tests/fixtures/quantity-schedules/Core_1.31.2.cs.txt';$newCore=Read 'src/Productivity/Core.cs'
$fixture='using ArvId=System.Int32;using System;using System.Collections.Generic;using System.Globalization;using System.Linq;using Autodesk.Revit.DB;using Autodesk.Revit.DB.Architecture;using Autodesk.Revit.UI;using ARV.Common;'
foreach($entry in @(@('LegacyWallStartCalculator',$oldRough),@('OptimizedWallStartCalculator',$newRough))){$fixture+='namespace WallStartSchedule{'+(Block $entry[1] 'public class WallStartCalculator').Replace('WallStartCalculator',$entry[0])+'}'}
$fixture+='namespace WallStartSchedule{'+(Block $newRough 'public class CalculateResult')+'}'
$fixture+='namespace ARV.Productivity{public abstract class QuantityProbe{protected Document Doc;protected IntPtr Owner;protected readonly List<string> Warnings=new List<string>();public Document Document{get{return Doc;}set{Doc=value;}}public string ReportText="";protected abstract Result Run();public Result Invoke(){return Run();}protected virtual void ConfigureFailures(Transaction transaction){}protected void Report(string title,string summary,IEnumerable<string> rows=null){ReportText=title+"|"+summary+"|"+string.Join(";",rows??new string[0]);}protected List<Element> Selected(Func<Element,bool> predicate,string prompt){var selected=Doc.Selected.Where(predicate).ToList();return selected.Count>0?selected:Doc.Picked.Where(predicate).ToList();}}'
foreach($entry in @(@('LegacyBatchBase',$oldCore),@('OptimizedBatchBase',$newCore))){$fixture+='public abstract class '+$entry[0]+':QuantityProbe{'+(Block $entry[1] 'protected Result Batch')+'}'}
foreach($entry in @(@('LegacyFloorCommand','LegacyBatchBase',$oldFloor),@('OptimizedFloorCommand','OptimizedBatchBase',$newFloor))){
 $source=$entry[2];$start=$source.IndexOf('private static bool IsFloor');$end=$source.IndexOf("`n",$start)
 $run=Block $source 'protected override Result Run'
 if($entry[0] -eq 'LegacyFloorCommand'){$run=$run.Replace('FloorNumberLists.Build','LegacyFloorNumberLists.Build')}
 # Fake parameter bags are dictionaries; replace only the collection adapter, not command logic.
 $run=$run.Replace('foreach(Parameter p in floor.Parameters)','foreach(Parameter p in floor.Parameters.Values)')
 $fixture+='public class '+$entry[0]+':'+$entry[1]+'{'+$source.Substring($start,$end-$start)+$run+'}'
}
$oldModels=Read 'tests/fixtures/quantity-schedules/FloorScheduleModels_1.31.2.cs.txt'
$fixture+=(Block $oldModels 'public static class FloorNumberLists').Replace('FloorNumberLists','LegacyFloorNumberLists')
$helper=Read 'src/Productivity/WallFinishCatalog.cs';$keyStart=$helper.IndexOf('internal static string Key');$keyEnd=$helper.IndexOf('internal static Parameter Find',$keyStart)
$fixture+='internal static class WallFinishParameters{'+$helper.Substring($keyStart,$keyEnd-$keyStart)+(Block $helper 'internal static Parameter Find').Replace('element.Parameters.Cast','element.Parameters.Values.Cast')+'}'
$math=Read 'src/Productivity/ToolMath.cs';$fixture+='internal static class ToolMath{'+(Block $math 'internal static int CompareValues')+'}'
$fixture+='public sealed class DefaultBatchProbe:OptimizedBatchBase{protected override Result Run(){return Batch("default",Doc.Elements.OfType<Floor>().Cast<Element>().ToList(),e=>{});}}}'
$helper=Read 'src/Common/RevitSupport.cs';$fixture+='namespace ARV.Common{public static class RevitSupport{'
foreach($name in @('public static string Text','public static Parameter Require','public static void SetText','public static void SetNumber','public static void Commit')){$fixture+=Block $helper $name}
$fixture+='}internal static class ElementIds{internal static int GetIdValue(this Autodesk.Revit.DB.ElementId id)=>id.IntegerValue;internal static Autodesk.Revit.DB.ElementId Create(long id)=>new Autodesk.Revit.DB.ElementId(checked((int)id));}}'
# Parameter binding is a Revit integration boundary; use an in-memory binding for calculation tests.
$flag=[IO.File]::ReadAllText((Join-Path $RepositoryRoot 'src/Common/RoomFinishFlag.cs'))
$fixture+='namespace ARV.Common{internal static class RoomFinishFlag{internal static void Ensure(Document doc,string name){foreach(var room in doc.Elements.OfType<Room>()){if(!room.Parameters.ContainsKey(name))room.Add(name,0,StorageType.Integer);}}'+(Block $flag 'internal static void Set')+'}}'
$actual=Join-Path $out 'ActualMethods.cs';[IO.File]::WriteAllText($actual,$fixture,[Text.UTF8Encoding]::new($true))
$locator=Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio/Installer/vswhere.exe';$msbuild=& $locator -latest -products '*' -find 'MSBuild\**\Bin\MSBuild.exe' | Select-Object -First 1;$csc=Join-Path (Split-Path $msbuild -Parent) 'Roslyn/csc.exe'
$runner=Join-Path $out 'QuantitySchedulePerformanceTests.exe'
& $csc /nologo /target:exe /langversion:7.3 /r:System.Core.dll "/out:$runner" $actual (Join-Path $RepositoryRoot 'src/Productivity/FloorScheduleModels.cs') (Join-Path $RepositoryRoot 'src/Common/Algorithms.cs') (Join-Path $RepositoryRoot 'tests/QuantityScheduleDoubles.cs') (Join-Path $RepositoryRoot 'tests/QuantitySchedulePerformanceTests.cs')
if($LASTEXITCODE -ne 0){throw 'Quantity/performance comparisons did not compile.'};& $runner;if($LASTEXITCODE -ne 0){throw 'Quantity/performance comparisons failed.'}
