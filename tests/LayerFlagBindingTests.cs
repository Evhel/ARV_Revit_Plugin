using System;
using System.Linq;
using Autodesk.Revit.DB;
using ARV.LayerFlag;
internal static class LayerFlagBindingTests
{
    private static bool Rejects(Action action){try{action();return false;}catch(InvalidOperationException){return true;}}
    public static void Run(Action<bool,string> check)
    {
        var doc=new Document();var material=new Material{Id=new ElementId(50),Name="Name is not the source"};var value=new Parameter{IsShared=true,GUID=FlagDefaults.MaterialNameGuid,Value="Before"};material.Parameters.Add(value);doc.Elements[50]=material;
        var cs=new CompoundStructure{Width=0.2};cs.Layers.Add(new CompoundStructureLayer{Width=0.2,Material=50});doc.Elements[10]=new HostObjAttributes{Id=new ElementId(10),Structure=cs};
        var floor=new Floor{Id=new ElementId(1),Category=new Category{Id=new ElementId(200)},Geometry=new GeometryElement{new Solid{Min=new XYZ(-5,-5,0),Max=new XYZ(5,5,0.2)}}};doc.Elements[1]=floor;
        var roof=new RoofBase{Id=new ElementId(2),Category=new Category{Id=new ElementId(400)},Geometry=new GeometryElement{new Solid{Min=new XYZ(-5,-5,0.2),Max=new XYZ(5,5,0.4)}}};doc.Elements[2]=roof;
        check(new HostFilter(floor).AllowElement(roof) && new HostFilter(roof).AllowElement(floor),"roof and floor lock the same selection group in either pick order");
        check(!new HostFilter(floor).AllowElement(new Ceiling()) && !new HostFilter(roof).AllowElement(new Wall()),"horizontal group does not admit ceiling or wall");
        floor.FailGeometry=true;roof.FailGeometry=true;cs.VariableLayerIndex=0;
        var settings=new FlagSettings();var rows=LayerGeometry.Composition(doc,roof,settings,0);
        check(rows.Single().Name=="Before" && rows[0].ThicknessText=="от 60,96 мм (перем.)","unreadable variable roof still uses complete type composition with explicit nominal label");
        roof.FaceFailure=new Autodesk.Revit.Exceptions.RegenerationFailedException();bool fatal=false;
        try{LayerGeometry.Composition(doc,roof,settings,0);}catch(Autodesk.Revit.Exceptions.RegenerationFailedException){fatal=true;}
        check(fatal,"regeneration failure propagates instead of being suppressed as nominal-thickness fallback");roof.FaceFailure=null;
        var ui=new Autodesk.Revit.UI.UIDocument{Document=doc};ui.Selection.First=new Reference{ElementId=floor.Id};ui.Selection.Multiple=new[]{new Reference{ElementId=floor.Id},new Reference{ElementId=roof.Id}};
        ui.Selection.SetPicks(new Reference{ElementId=floor.Id},new Reference{ElementId=roof.Id});
        check(FlagSelection.Pick(ui).Count==2,"actual selection flow accepts floor plus roof in one flag");
        ui.Selection.First=new Reference{ElementId=roof.Id};ui.Selection.SetPicks(new Reference{ElementId=roof.Id},new Reference{ElementId=floor.Id});check(FlagSelection.Pick(ui).Count==2,"actual selection flow accepts roof first and floor next");
        cs.VariableLayerIndex=-1;
        var plan=FlagPlanner.Create(doc,new View(),new Element[]{roof,floor},new XYZ(0,0,3),settings);
        check(plan.Rows.Count==2 && plan.Rows.All(r=>r.Name=="Before"),"mixed floor and roof create one composition despite unavailable model geometry");
        var wall=new Wall{Orientation=new XYZ(1,0,0),FailGeometry=true,Geometry=new GeometryElement{new Solid{Min=new XYZ(0,-5,0),Max=new XYZ(0.2,5,10)}}};
        check(FlagPlanner.Create(doc,new View(),new Element[]{wall},new XYZ(-3,0,5),settings).Rows.Single().Name=="Before","wall composition does not require reading or validating its physical thickness");
        var flag=new FamilyInstance{Pose=new Transform{Origin=new XYZ(10,20,30),BasisX=new XYZ(0,100,0),BasisY=new XYZ(-100,0,0),BasisZ=new XYZ(0,0,100)}};
        var anchor=new XYZ(8,23,31);
        check(!FlagBindings.Has(flag) && FlagBindings.Read(flag)==null,"legacy flag remains unbound and is not guessed from proximity");
        FlagBindings.Write(flag,new Element[]{floor,roof,floor},anchor);var binding=FlagBindings.Read(flag);
        check(FlagBindings.Has(flag) && binding.SourceIds.Count==2 && FlagBindings.Sources(doc,binding).Select(s=>s.Element).SequenceEqual(new Element[]{floor,roof}),"binding stores distinct unique IDs and resolves exact sources");
        check(FlagBindings.Anchor(flag,binding).DistanceTo(anchor)<1e-8,"local anchor round trip includes annotation transform and scale");
        flag.Pose.Origin=flag.Pose.Origin+new XYZ(2,-3,4);
        check(FlagBindings.Anchor(flag,binding).DistanceTo(anchor+new XYZ(2,-3,4))<1e-8,"manual flag translation moves the stored anchor without recreating the instance");
        value.Value="After";cs.Layers.Add(new CompoundStructureLayer{Width=0,Material=50});
        var updated=FlagPlanner.Create(doc,new View(),FlagBindings.Sources(doc,binding),new XYZ(0,0,3),settings);
        check(updated.Rows.Count==4 && updated.Rows.All(r=>r.Name=="After"),"refresh rereads changed material parameter and changed type layer count for all sources");
        doc.Elements.Remove(2);check(Rejects(()=>FlagBindings.Sources(doc,binding)),"deleted source prevents partial misleading refresh");
        doc.Elements[2]=new RoofBase{Id=new ElementId(2),StableUid="different-unique-id"};
        check(Rejects(()=>FlagBindings.Sources(doc,binding)),"reused numeric element ID cannot silently replace the bound unique ID");
        check(new LayerRow{ThicknessMm=0,NominalVariableThickness=true}.ThicknessText=="от 0 мм (перем.)","unavailable variable range with zero nominal width does not assert actual zero thickness");
    }
}
