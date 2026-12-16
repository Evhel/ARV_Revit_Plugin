param([string]$RepositoryRoot=(Split-Path $PSScriptRoot -Parent))
$ErrorActionPreference='Stop'
function Method($s,$name){$start=$s.IndexOf($name);if($start -lt 0){throw ('Missing method '+$name)};$i=$s.IndexOf('{',$start);$depth=1;$end=$i+1;while($depth){if($s[$end] -eq '{'){$depth++}elseif($s[$end] -eq '}'){$depth--};$end++};$s.Substring($start,$end-$start)}
$source=[IO.File]::ReadAllText((Join-Path $RepositoryRoot 'src/Productivity/SessionServices.cs'))
$ensure=Method $source 'internal static void Ensure';$idle=Method $source 'private static void OnIdle';$track=Method $source 'internal static void Track'
$filter=(Method $source 'internal void Filter(UIApplication app)').Replace('if(filtering||','FilterCalls++;if(filtering||')
$size=Method $source 'private void ResizeToCategories'
$prefix='using System;using System.Collections.Generic;using System.Linq;using Autodesk.Revit.DB;using Autodesk.Revit.UI;using Autodesk.Revit.UI.Events;'
$palette='public class PaletteFilterFixture{public bool IsVisible;bool filtering;Document document;HashSet<int> enabled=new HashSet<int>();HashSet<int> lastSelection;public int FilterCalls;void ReadDocument(Document d){document=d;}void Draw(){lastSelection=null;}public void Enabled(int id){enabled.Clear();enabled.Add(id);lastSelection=null;}'+$filter+'}'
$layout='public class PaletteSizeFixture{class Buttons{public List<int> Children=new List<int>();public double Width;}Buttons buttons=new Buttons();double MaxWidth;public double Width,Height;public void Measure(int count,double max){buttons.Children=Enumerable.Range(0,count).ToList();MaxWidth=max;ResizeToCategories();}'+$size+'}'
$probe=@'
public static class SessionProbe{
 static UIApplication app;static PaletteFilterFixture palette;static bool idleAttached;static long nextIdle;static List<TemporaryColors> temporary=new List<TemporaryColors>();
 class TemporaryColors{public Document Doc;public ElementId ViewId;public List<ElementId> Created;public bool Reported=false;}
 static void OnSaving(object s,EventArgs e){}static void OnSavingAs(object s,EventArgs e){}static bool Cleanup(TemporaryColors state,bool restore){temporary.Remove(state);return true;}
 public static void RunChecks(UIApplication ui,Action<bool,string> check){Ensure(ui);OnIdle(ui,new IdlingEventArgs());check(ui.Subscriptions==0,"idle detaches when no work exists");palette=new PaletteFilterFixture{IsVisible=true};Ensure(ui);OnIdle(ui,new IdlingEventArgs());int calls=palette.FilterCalls;OnIdle(ui,new IdlingEventArgs());check(palette.FilterCalls==calls,"idle rate is limited");nextIdle=0;OnIdle(ui,new IdlingEventArgs());check(palette.FilterCalls==calls+1,"active panel remains responsive");palette.IsVisible=false;OnIdle(ui,new IdlingEventArgs());check(ui.Subscriptions==0,"closing panel detaches idle");ui.ActiveUIDocument.Document.Elements[99]=new View{Temporary=true};Track(ui.ActiveUIDocument.Document,new View(),new ElementId[0]);check(ui.Subscriptions==1,"temporary tracking reattaches idle");temporary.Clear();OnIdle(ui,new IdlingEventArgs());check(ui.Subscriptions==0,"last temporary state releases idle");}
'@
$out=Join-Path $RepositoryRoot 'artifacts/revision-129';New-Item -ItemType Directory -Force $out | Out-Null
[IO.File]::WriteAllText((Join-Path $out 'ActualCallbacks.cs'),$prefix+$palette+$layout+$probe+$ensure+$idle+$track+'}',[Text.UTF8Encoding]::new($true))
$locator=Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio/Installer/vswhere.exe';$msbuild=& $locator -latest -products '*' -find 'MSBuild\**\Bin\MSBuild.exe' | Select-Object -First 1;$csc=Join-Path (Split-Path $msbuild -Parent) 'Roslyn/csc.exe'
& $csc /nologo /target:exe /langversion:7.3 ('/out:'+(Join-Path $out 'Checks.exe')) (Join-Path $RepositoryRoot 'src/Common/ProjectSettingsStore.cs') (Join-Path $RepositoryRoot 'src/Productivity/DimensionLane.cs') (Join-Path $out 'ActualCallbacks.cs') (Join-Path $RepositoryRoot 'tests/Revision129Doubles.cs') (Join-Path $RepositoryRoot 'tests/Revision129Tests.cs')
if($LASTEXITCODE -ne 0){throw 'Revision 129 checks failed to compile'};& (Join-Path $out 'Checks.exe');if($LASTEXITCODE -ne 0){throw 'Revision 129 checks failed'}
