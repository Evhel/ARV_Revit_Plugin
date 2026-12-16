param([string]$RepositoryRoot=(Split-Path $PSScriptRoot -Parent))
$ErrorActionPreference='Stop'
Add-Type -AssemblyName PresentationFramework,PresentationCore,WindowsBase
[AppDomain]::CurrentDomain.add_AssemblyResolve({param($s,$e) $p=Join-Path 'C:/Program Files/Autodesk/Revit 2022' (([Reflection.AssemblyName]::new($e.Name)).Name+'.dll');if(Test-Path $p){return [Reflection.Assembly]::LoadFrom($p)};return $null})
$dll=Join-Path $RepositoryRoot 'src/Productivity/bin/Release/Arv.Productivity.dll';[void][Reflection.Assembly]::LoadFrom($dll)
$s=[IO.File]::ReadAllText((Join-Path $RepositoryRoot 'src/Productivity/DrawingTools.cs'));$start=$s.IndexOf('var w=new ToolWindow(');$end=$s.IndexOf('double distance=0,spacing=0;',$start);$masonry=$s.Substring($start,$end-$start)
$masonry=[regex]::Replace($masonry,'string typeUid=[^\r\n]+','')
$masonry=$masonry.Replace('Ui.Selection.GetElementIds().Count>0?1:0','0').Replace('walls.Select(x=>x.WallType).GroupBy(t=>t.Id.IntegerValue).Select(g=>new Pick(g.Key,g.First().Name))','choices').Replace('Types<DimensionType>(Doc,t=>t.StyleType==DimensionStyleType.Linear)','choices')
$s=[IO.File]::ReadAllText((Join-Path $RepositoryRoot 'src/Productivity/RoomTools.cs'));$start=$s.IndexOf('var w=new ToolWindow("Марка в угол"');$end=$s.IndexOf('var saved=ProjectSettingsStore.Read',$start);$tags=$s.Substring($start,$end-$start)
$tags=[regex]::Replace($tags,'var tagTypes=allTags[^\r\n]+','var tagTypes=choices;');$tags=[regex]::Replace($tags,'if\(tagTypes.Count==0\)[^\r\n]+','');$tags=$tags.Replace('new HashSet<int>(Ui.Selection.GetElementIds().Select(id=>id.IntegerValue))','new HashSet<int>()').Replace('allTags.Any(t=>selected.Contains(t.Id.IntegerValue))?1:0','0')
$facade=@'
using System;using System.Linq;using System.Collections.Generic;using System.Reflection;using System.Windows;using System.Windows.Controls;using ARV.Productivity;
public class ToolWindow {
 public ARV.Productivity.ToolWindow Window;const BindingFlags Flags=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
 public ToolWindow(string title,string help){Window=new ARV.Productivity.ToolWindow(title,help);}
 public double Width{set{Window.Width=value;}}public double Height{set{Window.Height=value;}}public double MinHeight{set{Window.MinHeight=value;}}public double MinWidth{set{Window.MinWidth=value;}}
 public StackPanel Fields{get{return (StackPanel)Window.GetType().GetField("Fields",Flags).GetValue(Window);}}
 public Panel Target{set{Window.GetType().GetField("Target",Flags).SetValue(Window,value);}}
 object Call(string name,params object[] args){return Window.GetType().GetMethod(name,Flags).Invoke(Window,args);}
 public ComboBox Choice(string title,IEnumerable<Pick> values,int id=int.MinValue){return (ComboBox)Call("Choice",title,values,id);}
 public CheckBox Check(string title,bool value=false){return (CheckBox)Call("Check",title,value);}
 public TextBox Text(string title,string value){return (TextBox)Call("Text",title,value);}
 public List<CheckBox> Checks(string title,IEnumerable<Pick> values,ISet<int> selected=null,bool localScroll=true,double reservedHeight=100){return (List<CheckBox>)Call("Checks",title,values,selected,localScroll,reservedHeight);}
 public void Pair(Control a,Control b){Call("Pair",a,b);} public void AddSave(){Call("AddSave",(Action)(()=>{}));}
}
public static class ProjectSettingsStore{public static double Number(IDictionary<string,string> s,string k,double d,double min,double max){return d;}public static string Text(IDictionary<string,string> s,string k,string d=""){return d;}} public static class LayoutFixture {
 static List<Pick> Choices(){return Enumerable.Range(1,30).Select(i=>new Pick(i,"Тип стены "+i+" — длинное название конструкции")).ToList();}
'@
$code=$facade+'public static Window Masonry(){var choices=Choices();var saved=new Dictionary<string,string>();'+$masonry+'w.AddSave();return w.Window;}public static Window Tags(){var choices=Choices();var saved=new Dictionary<string,string>();'+$tags+'w.AddSave();return w.Window;}}'
Add-Type -TypeDefinition $code -ReferencedAssemblies $dll,PresentationFramework,PresentationCore,WindowsBase,System.Xaml,System.Core
function Walk($node){if($node -is [Windows.Media.Visual]){for($i=0;$i -lt [Windows.Media.VisualTreeHelper]::GetChildrenCount($node);$i++){$c=[Windows.Media.VisualTreeHelper]::GetChild($node,$i);$c;Walk $c}}}
$out=Join-Path $RepositoryRoot 'artifacts/revision-128';New-Item -ItemType Directory -Force $out | Out-Null
foreach($kind in 'Masonry','Tags'){
 $w=[LayoutFixture].GetMethod($kind).Invoke($null,@());$root=$w.Content;$width=$w.Width-16;$height=$w.Height-40
 $root.Measure([Windows.Size]::new($width,$height));$root.Arrange([Windows.Rect]::new(0,0,$width,$height));$root.UpdateLayout()
 if($kind -eq 'Masonry'){$control=@(Walk $root | Where-Object {$_ -is [Windows.Controls.CheckBox] -and $_.Content -is [Windows.Controls.TextBlock] -and $_.Content.Text -eq 'Габариты помещений'})[0];$body=$w.FindName('BodyScroll');$p=$control.TranslatePoint([Windows.Point]::new(0,0),$body);if($p.Y+$control.ActualHeight -gt $body.ActualHeight+1){throw 'Masonry options clipped'}}
 $bitmap=[Windows.Media.Imaging.RenderTargetBitmap]::new([int]$width,[int]$height,96,96,[Windows.Media.PixelFormats]::Pbgra32);$root.Background=$w.FindResource('Arv.Background');$bitmap.Render($root);$encoder=[Windows.Media.Imaging.PngBitmapEncoder]::new();$encoder.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($bitmap));$stream=[IO.File]::Create((Join-Path $out ($kind+'.png')));try{$encoder.Save($stream)}finally{$stream.Dispose()};$w.Close()
}
'PASS: actual tag/masonry form builders rendered with 30 fixture types using compiled controls; masonry options remain inside the non-scrolling body. No Revit execution.'
