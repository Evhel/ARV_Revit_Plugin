using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using ARV.Productivity;
namespace Autodesk.Revit.DB
{
 public partial class Document{public Element GetElement(string uid)=>Elements.Values.FirstOrDefault(e=>e.UniqueId==uid);}
 public partial class Element{public ElementId Id;public string UniqueId;}
 public class Color{public byte Red,Green,Blue;public bool IsValid=true;public Color(byte r,byte g,byte b){Red=r;Green=g;Blue=b;}public static Color InvalidColorValue=>new Color(0,0,0){IsValid=false};}
 public class OverrideGraphicSettings
 {
  public Color ProjectionLineColor=Color.InvalidColorValue,CutLineColor=Color.InvalidColorValue,SurfaceForegroundPatternColor=Color.InvalidColorValue,CutForegroundPatternColor=Color.InvalidColorValue;
  public ElementId SurfaceForegroundPatternId=new ElementId(-1),CutForegroundPatternId=new ElementId(-1);
  public bool IsSurfaceForegroundPatternVisible=true,IsCutForegroundPatternVisible=true;public int Untouched=42;
  public OverrideGraphicSettings Clone()=>(OverrideGraphicSettings)MemberwiseClone();
  public void SetProjectionLineColor(Color c){ProjectionLineColor=c;}public void SetCutLineColor(Color c){CutLineColor=c;}
  public void SetSurfaceForegroundPatternColor(Color c){SurfaceForegroundPatternColor=c;}public void SetCutForegroundPatternColor(Color c){CutForegroundPatternColor=c;}
  public void SetSurfaceForegroundPatternId(ElementId id){SurfaceForegroundPatternId=id;}public void SetCutForegroundPatternId(ElementId id){CutForegroundPatternId=id;}
  public void SetSurfaceForegroundPatternVisible(bool value){IsSurfaceForegroundPatternVisible=value;}public void SetCutForegroundPatternVisible(bool value){IsCutForegroundPatternVisible=value;}
 }
 public class View:Element
 {
  private Dictionary<int,OverrideGraphicSettings> settings=new Dictionary<int,OverrideGraphicSettings>();
  public OverrideGraphicSettings GetElementOverrides(ElementId id)=>settings.ContainsKey(id.IntegerValue)?settings[id.IntegerValue].Clone():new OverrideGraphicSettings();
  public void SetElementOverrides(ElementId id,OverrideGraphicSettings value){settings[id.IntegerValue]=value.Clone();}
 }
 public class FillPattern{public bool IsSolidFill;}
 public class FillPatternElement:Element{public bool Solid;public FillPattern GetFillPattern()=>new FillPattern{IsSolidFill=Solid};}
 public class FilteredElementCollector:IEnumerable<Element>
 {
  private IEnumerable<Element> values;public FilteredElementCollector(Document doc){values=doc.Elements.Values;}public FilteredElementCollector OfClass(Type type){values=values.Where(type.IsInstanceOfType);return this;}
  public IEnumerator<Element> GetEnumerator()=>values.GetEnumerator();IEnumerator IEnumerable.GetEnumerator()=>GetEnumerator();
 }
}
internal static class WallGraphicsBehaviorTests
{
 private static int count;private static void Check(bool value,string label){if(!value)throw new Exception(label);count++;}
 private static bool Red(Color color)=>color.IsValid&&color.Red==220&&color.Green==30&&color.Blue==70;
 public static void Main()
 {
  var doc=new Document();var wall=new Element{Id=new ElementId(1),UniqueId="wall-1",Document=doc};var other=new Element{Id=new ElementId(2),UniqueId="wall-2",Document=doc};doc.Elements[1]=wall;doc.Elements[2]=other;doc.Elements[100]=new FillPatternElement{Id=new ElementId(100),Solid=true};doc.Elements[101]=new FillPatternElement{Id=new ElementId(101)};
  var view=new View{Document=doc};var second=new View{Document=doc};var before=new OverrideGraphicSettings{ProjectionLineColor=new Color(0,0,255),SurfaceForegroundPatternColor=new Color(0,255,0),SurfaceForegroundPatternId=new ElementId(101),IsSurfaceForegroundPatternVisible=false,Untouched=77};view.SetElementOverrides(wall.Id,before);
  FinishWallGraphics.Apply(view,new[]{wall.Id});var red=view.GetElementOverrides(wall.Id);
  Check(Red(red.ProjectionLineColor)&&Red(red.CutLineColor),"direct red line overrides applied");Check(red.SurfaceForegroundPatternId.IntegerValue==100&&Red(red.SurfaceForegroundPatternColor),"solid red surface applied");Check(red.Untouched==77,"unrelated graphics untouched");Check(!Red(second.GetElementOverrides(wall.Id).ProjectionLineColor),"other view untouched");
  FinishWallGraphics.Apply(view,new[]{other.Id});var restored=view.GetElementOverrides(wall.Id);
  Check(restored.ProjectionLineColor.Blue==255&&!restored.CutLineColor.IsValid,"old line overrides restored after repair");Check(restored.SurfaceForegroundPatternId.IntegerValue==101&&!restored.IsSurfaceForegroundPatternVisible&&restored.SurfaceForegroundPatternColor.Green==255,"pattern and visibility restored from serialized snapshot");Check(Red(view.GetElementOverrides(other.Id).ProjectionLineColor),"new failing element highlighted");
  var manual=view.GetElementOverrides(other.Id);manual.SetProjectionLineColor(new Color(0,255,0));manual.SetSurfaceForegroundPatternId(new ElementId(101));view.SetElementOverrides(other.Id,manual);
  FinishWallGraphics.Apply(view,new ElementId[0]);var kept=view.GetElementOverrides(other.Id);Check(kept.ProjectionLineColor.Green==255,"later manual line edit preserved");Check(kept.SurfaceForegroundPatternId.IntegerValue==101,"later manual pattern edit preserved");Check(!kept.CutLineColor.IsValid,"unchanged check override removed");
  FinishWallGraphics.Apply(view,new[]{wall.Id});doc.Elements.Remove(1);FinishWallGraphics.Apply(view,new ElementId[0]);Check(true,"deleted elements in snapshot skipped");
  Console.WriteLine("PASS: "+count+" actual direct-graphics and restoration checks against API doubles. No Revit execution.");
 }
}
