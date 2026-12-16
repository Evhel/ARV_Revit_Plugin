using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using ARV.LayerFlag;
internal static class LayerFlagBehaviorTests
{
    public static void Run(Action<bool,string> check)
    {
        var doc=new Document();
        var material=new Material{Name="Имя из проекта",Id=new ElementId(50)};doc.Elements[50]=material;
        check(MaterialCatalog.DefaultKey(doc)==FlagDefaults.MaterialParameterKey,"default remains the selected GUID even when absent");
        material.Parameters.Add(new Parameter{IsShared=true,GUID=Guid.NewGuid(),Definition=new Definition{Name="ADSK_Материал наименование"},Value="Неверный GUID"});
        check(MaterialCatalog.DefaultKey(doc)==FlagDefaults.MaterialParameterKey,"matching display name with different GUID cannot replace the selected source");
        var actual=new Parameter{IsShared=true,GUID=new Guid("87ce1509-068e-400f-afab-75df889463c7"),Definition=new Definition{Name="Переименованный параметр"},Value="Кирпич по GUID"};material.Parameters.Add(actual);
        check(MaterialCatalog.DefaultKey(doc)==FlagDefaults.MaterialParameterKey,"GUID lookup survives arbitrary parameter name");
        var host=new Wall{Name="Стена"};var layer=new CompoundStructureLayer{Material=50,Width=0};
        var row=MaterialCatalog.Row(doc,host,layer,new FlagSettings());
        check(row.Name=="Кирпич по GUID" && material.GuidReads>0,"material label is read by GUID directly");
        check(row.ThicknessText=="" && row.ThicknessCellText=="\u200B","zero thickness uses an invisible placeholder to keep label row without zero or question mark");
        var other=new Material{Name="Резервное имя",Id=new ElementId(51)};doc.Elements[51]=other;
        check(MaterialCatalog.Row(doc,host,new CompoundStructureLayer{Material=51,Width=1},new FlagSettings()).Name=="-","missing default GUID on material produces dash without fallback");
        foreach(var emptyValue in new string[]{null,""," \r\n\t "})
        {
            actual.Value=emptyValue;
            check(MaterialCatalog.Row(doc,host,layer,new FlagSettings()).Name=="-","empty or whitespace ADSK value produces dash without fallback");
        }
        var sameName=new Parameter{Id=new ElementId(101),Definition=new Definition{Name=actual.Definition.Name},Value=""};material.Parameters.Add(sameName);
        var choices=MaterialCatalog.Parameters(doc);
        check(choices.Single(p=>p.Key==FlagDefaults.MaterialParameterKey).Name==actual.Definition.Name,"shared parameter displays only its name while retaining GUID identity");
        check(choices.Single(p=>p.Key==MaterialCatalog.Key(sameName)).Name==sameName.Definition.Name,"ordinary parameter displays only its name without numeric ID");
        check(choices.Count(p=>p.Name==actual.Definition.Name)==2,"equal visible names retain distinct parameter identities");
        check(MaterialCatalog.Row(doc,host,layer,new FlagSettings{ParameterKey=MaterialCatalog.Key(sameName)}).Name=="-","empty explicitly selected parameter produces dash without fallback");
        check(MaterialCatalog.Row(doc,host,layer,new FlagSettings{ParameterKey="id:99999"}).Name=="-","missing arbitrary selected parameter preserves dash instead of throwing or falling back");
        check(MaterialCatalog.Row(doc,host,layer,new FlagSettings{ParameterKey="name"}).Name==material.Name,"explicit material-name source uses only material name");
        actual.Value="Кирпич";
        other.Parameters.Add(new Parameter{IsShared=true,GUID=FlagDefaults.MaterialNameGuid,Value="Резервное имя"});
        var wall=new Wall{Category=new Category{Id=new ElementId(100),Name="Стены"},Id=new ElementId(1)};
        var floor=new Floor{Category=new Category{Id=new ElementId(200),Name="Перекрытия"},Id=new ElementId(2)};
        doc.Elements[1]=wall;doc.Elements[2]=floor;
        var ui=new UIDocument{Document=doc};ui.Selection.First=new Reference{ElementId=wall.Id};ui.Selection.Multiple=new[]{new Reference{ElementId=wall.Id}};
        ui.Selection.SetPicks(new Reference{ElementId=wall.Id});var picked=FlagSelection.Pick(ui);
        check(ui.Selection.Cleared==1 && ui.Selection.FirstPicks==1 && ui.Selection.MultiPicks==1,"always clears stale preselection and asks for fresh selection");
        check(ui.Selection.Initial.Count==1 && picked.Single().Element==wall && ui.Selection.LastObjectType==Autodesk.Revit.UI.Selection.ObjectType.Element,"first object is highlighted as a whole element and retained in native preselection");
        check(ui.Selection.LastFilter.AllowElement(wall) && !ui.Selection.LastFilter.AllowElement(floor),"wall first locks selection to walls");
        ui.Selection.First=new Reference{ElementId=floor.Id};ui.Selection.Multiple=new[]{new Reference{ElementId=floor.Id}};ui.Selection.SetPicks(new Reference{ElementId=floor.Id});FlagSelection.Pick(ui);
        check(ui.Selection.LastFilter.AllowElement(floor) && !ui.Selection.LastFilter.AllowElement(wall),"floor first locks selection to the horizontal group");
        foreach(var item in new HostObject[]{new Ceiling{Id=new ElementId(3),Category=new Category{Id=new ElementId(300),Name="Потолки"}},new RoofBase{Id=new ElementId(4),Category=new Category{Id=new ElementId(400),Name="Кровли"}}})
        {
            doc.Elements[item.Id.IntegerValue]=item;ui.Selection.First=new Reference{ElementId=item.Id};ui.Selection.Multiple=new[]{new Reference{ElementId=item.Id}};ui.Selection.SetPicks(new Reference{ElementId=item.Id});FlagSelection.Pick(ui);
            check(ui.Selection.LastFilter.AllowElement(item) && !ui.Selection.LastFilter.AllowElement(wall) && (item is RoofBase ? ui.Selection.LastFilter.AllowElement(floor) : !ui.Selection.LastFilter.AllowElement(floor)),"category group applies to "+item.Category.Name);
        }
        check(new HostFilter().AllowElement(wall) && new HostFilter().AllowElement(floor),"hovering on first pick does not lock category prematurely");
        var a=new HostSlice{ElementId=1,Start=0,End=1,Reverse=true};a.Layers.AddRange(new[]{new LayerRow{Name="A",MaterialKey="a"},new LayerRow{Name="B",MaterialKey="b"}});
        var b=new HostSlice{ElementId=2,Start=1,End=2,Reverse=false};b.Layers.Add(new LayerRow{Name="C",MaterialKey="c"});
        bool positive;double nearest;
        var left=LayerOrder.FromPlacement(new[]{a,b},-1,0.001,out positive,out nearest);
        check(!positive && nearest==0 && LayerOrder.Build(left,new HashSet<string>(),0.001).Select(r=>r.Name).SequenceEqual(new[]{"B","A","C"}),"left or below placement lists nearest physical layer first");
        var right=LayerOrder.FromPlacement(new[]{a,b},3,0.001,out positive,out nearest);
        check(positive && nearest==2 && LayerOrder.Build(right,new HashSet<string>(),0.001).Select(r=>r.Name).SequenceEqual(new[]{"C","A","B"}),"right or above placement reverses both host order and internal layer order");
        check(a.Start==0 && a.End==1 && a.Reverse,"placement ordering does not mutate original geometric slices");
        bool inside=false;try{LayerOrder.FromPlacement(new[]{a,b},0.5,0.001,out positive,out nearest);}catch(InvalidOperationException){inside=true;}
        check(inside,"insertion within construction is rejected instead of choosing arbitrary order");
        foreach(var direction in new[]{new Point2(1,0),new Point2(-1,0),new Point2(0,1),new Point2(0,-1)})
        {
            var rear=direction*-1;var side=new Point2(-direction.Y,direction.X);
            var lines=new List<Segment2>{new Segment2(new Point2(0,0),rear*20),new Segment2(new Point2(0,0),rear+side),new Segment2(new Point2(0,0),rear-side),new Segment2(rear*10,rear*10+side*8)};
            var shape=ArrowGeometry.Find(lines,0.001,direction);
            check(shape!=null && shape.Direction.Dot(direction)>0.999 && Math.Abs(shape.StemLength-10)<1e-8,"arrow geometry recognizes side "+direction.X+","+direction.Y+" and trims table edge from stem");
        }
        check(ArrowGeometry.Find(new[]{new Segment2(new Point2(0,0),new Point2(10,0)),new Segment2(new Point2(0,0),new Point2(0,1))},0.001)==null,"table T junction cannot be mistaken for an arrowhead");
        var type=new HostObjAttributes{Structure=new CompoundStructure{Width=0.2}};type.Structure.Layers.Add(new CompoundStructureLayer{Width=0.2,Material=50});doc.Elements[10]=type;
        floor.TypeId=new ElementId(10);floor.Geometry=new GeometryElement{new Solid{Min=new XYZ(-10,-10,0),Max=new XYZ(10,10,0.2)}};
        var above=FlagPlanner.Create(doc,new View(),new[]{floor},new XYZ(0,0,2),new FlagSettings());
        var below=FlagPlanner.Create(doc,new View(),new[]{floor},new XYZ(0,0,-2),new FlagSettings());
        check(above.Direction.Z<0 && Math.Abs(above.Target.Z-0.2)<1e-8,"floor above placement points downward to nearest surface");
        check(below.Direction.Z>0 && Math.Abs(below.Target.Z)<1e-8,"floor below placement points upward to nearest surface");
        type.Structure.Layers.Clear();type.Structure.Layers.Add(new CompoundStructureLayer{Width=0.1,Material=50});type.Structure.Layers.Add(new CompoundStructureLayer{Width=0.1,Material=51});
        var fromAbove=FlagPlanner.Create(doc,new View(),new[]{floor},new XYZ(0,0,2),new FlagSettings());
        var fromBelow=FlagPlanner.Create(doc,new View(),new[]{floor},new XYZ(0,0,-2),new FlagSettings());
        check(fromAbove.Rows[0].Name=="Кирпич" && fromAbove.Rows[1].Name=="Резервное имя","above floor lists top physical layer first");
        check(fromBelow.Rows[0].Name=="Резервное имя" && fromBelow.Rows[1].Name=="Кирпич","below floor lists bottom physical layer first");
        wall.Location=new LocationCurve{Curve=Line.CreateBound(new XYZ(0,0,0),new XYZ(0,1,0))};wall.TypeId=new ElementId(10);
        wall.Geometry=new GeometryElement{new Solid{Min=new XYZ(0,-10,-10),Max=new XYZ(0.2,10,10)}};
        var wallLeft=FlagPlanner.Create(doc,new View(),new[]{wall},new XYZ(-2,0,0),new FlagSettings());
        var wallRight=FlagPlanner.Create(doc,new View(),new[]{wall},new XYZ(2,0,0),new FlagSettings());
        check(wallLeft.Direction.X>0 && Math.Abs(wallLeft.Target.X)<1e-8,"wall left placement points right to nearest surface");
        check(wallRight.Direction.X<0 && Math.Abs(wallRight.Target.X-0.2)<1e-8,"wall right placement points left to nearest surface");
    }
}
