using System;using System.Collections.Generic;using System.Globalization;using System.Linq;using Autodesk.Revit.DB;using Autodesk.Revit.UI;using ARV.Common;using ARV.Productivity;
class Revision129Tests
{
 static int count;internal static void Check(bool ok,string label){count++;if(!ok)throw new Exception(label);}
 static Dictionary<string,string> Values(params string[] pairs){var d=new Dictionary<string,string>();for(int i=0;i<pairs.Length;i+=2)d[pairs[i]]=pairs[i+1];return d;}
 static void Main()
 {
  var a=new Document();var b=new Document();Check(ProjectSettingsStore.Read(a,"FinishSchedule").Count==0,"new document defaults");
  ProjectSettingsStore.Save(a,"FinishSchedule",Values("Reserve","5","Walls","Чистовая отделка стен"));ProjectSettingsStore.Save(a,"RoomTagCorner",Values("Horizontal","300","Vertical","150","Corner","3"));
  Check(ProjectSettingsStore.Read(a,"FinishSchedule")["Reserve"]=="5","saving another tool preserves clean settings");Check(ProjectSettingsStore.Read(b,"FinishSchedule").Count==0,"settings are project-local");
  ProjectSettingsStore.Save(a,"MasonryDimensions",Values("Offset","10","Gap","7","Type","unique:123"));ProjectSettingsStore.Save(a,"FinishSchedule",Values("Reserve","15"));
  Check(ProjectSettingsStore.Read(a,"RoomTagCorner")["Vertical"]=="150"&&ProjectSettingsStore.Read(a,"MasonryDimensions")["Gap"]=="7","namespace separation");Check(!ProjectSettingsStore.Read(a,"FinishSchedule").ContainsKey("Walls"),"old keys removed only for saved tool");
  var read=ProjectSettingsStore.Read(a,"FinishSchedule");read["Reserve"]="77";Check(ProjectSettingsStore.Read(a,"FinishSchedule")["Reserve"]=="15","read dictionary is detached");
  RevitSupport.RejectCommit=true;bool failed=false;try{ProjectSettingsStore.Save(a,"FinishSchedule",Values("Reserve","99"));}catch(InvalidOperationException){failed=true;}RevitSupport.RejectCommit=false;
  Check(failed&&ProjectSettingsStore.Read(a,"FinishSchedule")["Reserve"]=="15","failed save rolls back");
  CultureInfo.CurrentCulture=CultureInfo.GetCultureInfo("ru-RU");Check(ProjectSettingsStore.Number(Values("x","12.5"),"x",10,.1,100)==12.5,"invariant numbers");Check(ProjectSettingsStore.Number(Values("x","NaN"),"x",10,.1,100)==10,"NaN rejected");Check(ProjectSettingsStore.Number(Values("x","-1"),"x",10,.1,100)==10,"out-of-range rejected");
  Check(DimensionLane.Conflicts(0,10,10,1,9,10,7,.01),"coincident door and room lanes");Check(!DimensionLane.Conflicts(0,10,17,1,9,10,7,.01),"7 mm spacing clears lane");Check(!DimensionLane.Conflicts(0,10,10,11,20,10,7,.01),"disjoint dimensions keep lane");Check(!DimensionLane.Conflicts(0,10,10,10,20,10,7,.01),"touching endpoints do not collide");
  var layout=new PaletteSizeFixture();layout.Measure(5,double.PositiveInfinity);Check(layout.Width==242&&layout.Height==36,"five categories compact size");layout.Measure(17,400);Check(layout.Width<=400&&layout.Height==66,"wrap fits work area");layout.Measure(0,400);Check(layout.Width==92&&layout.Height==36,"settings and reset remain without categories");
  var doc=new Document();doc.Elements[1]=new Element{Category=new Category{Id=new ElementId(10)}};doc.Elements[2]=new Element{Category=new Category{Id=new ElementId(20)}};
  var app=new UIApplication{ActiveUIDocument=new UIDocument{Document=doc}};app.ActiveUIDocument.Selection.Ids.AddRange(new[]{new ElementId(1),new ElementId(2)});
  var filter=new PaletteFilterFixture{IsVisible=true};filter.Enabled(10);filter.Filter(app);Check(doc.Reads==2&&app.ActiveUIDocument.Selection.Ids.Count==1,"initial selection filtered");filter.Filter(app);Check(doc.Reads==2,"unchanged selection does not read elements again");filter.Enabled(20);filter.Filter(app);Check(doc.Reads==3&&app.ActiveUIDocument.Selection.Ids.Count==0,"changed category resets cache");
  SessionProbe.RunChecks(app,Check);
  Console.WriteLine("PASS: "+count+" project-settings, rollback, dimension-lane, palette-size and actual idle/filter checks. No Revit execution.");
 }
}
