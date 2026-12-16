using System;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using Autodesk.Revit.UI.Selection;
using ARV.LayerFlag;
internal static class LayerFlagLinkTests
{
    private static bool Rejects(Action action) { try { action(); return false; } catch (InvalidOperationException) { return true; } }
    private static Material Material(Document doc, string value)
    {
        var m = new Material { Id = new ElementId(50), Name = "Same name" };
        m.Parameters.Add(new Parameter { IsShared = true, GUID = FlagDefaults.MaterialNameGuid, Value = value }); doc.Elements[50] = m; return m;
    }
    private static Floor Floor(Document doc, int id, double z, params double[] widths)
    {
        var cs = new CompoundStructure { Width = widths.Sum() };
        cs.Layers.AddRange(widths.Select(w => new CompoundStructureLayer { Width = w, Material = 50 }));
        doc.Elements[10] = new HostObjAttributes { Id = new ElementId(10), Structure = cs };
        var floor = new Floor { Id = new ElementId(id), Category = new Category { Id = new ElementId(200) }, Geometry = new GeometryElement { new Solid { Min = new XYZ(-5,-5,z), Max = new XYZ(5,5,z+widths.Sum()) } } };
        doc.Elements[id] = floor; return floor;
    }
    public static void Run(Action<bool,string> check)
    {
        var doc = new Document(); var linked = new Document(); var settings = new FlagSettings();
        var localMaterial = Material(doc, "AR"); var linkMaterial = Material(linked, "KZh");
        var ar = Floor(doc, 1, 1, 0.1); var kz = Floor(linked, 1, 0, 0.2);
        var link = new RevitLinkInstance { Id = new ElementId(100), Name = "KZh link", LinkedDocument = linked, Pose = new Transform { Origin = new XYZ(100,200,0.5), BasisX = new XYZ(0,1,0), BasisY = new XYZ(-1,0,0) } }; doc.Elements[100] = link;
        var localRef = new Reference { ElementId = ar.Id }; var linkedRef = new Reference { ElementId = link.Id, LinkedElementId = kz.Id };
        var source = FlagSource.FromReference(doc, linkedRef);
        check(source.Element == kz && source.Document == linked && source.Link == link, "linked reference resolves source document rather than colliding host ElementId");
        var filter = new HostFilter(ar);
        check(!filter.AllowElement(link) && filter.AllowElement(ar) && !filter.AllowReference(linkedRef, new XYZ(0,0,0)), "host-only filter rejects linked geometry and accepts local floor");
        linked.Elements[2] = new Wall { Id = new ElementId(2) };
        check(!filter.AllowReference(new Reference { ElementId = link.Id, LinkedElementId = new ElementId(2) }, new XYZ(0,0,0)), "category lock rejects linked wall after floor");
        var ui = new UIDocument { Document = doc }; ui.Selection.First = linkedRef; ui.Selection.Multiple = new[] { localRef, linkedRef, linkedRef };
        ui.Selection.SetPicks(localRef);ui.Selection.SetBatches(new[]{localRef},new[]{linkedRef});
        var picked = FlagSelection.Pick(ui);
        check(picked.Count == 1 && picked[0].Element == ar && ui.Selection.Initial.Count == 1, "loaded links do not add a linked selection phase");
        ui.Selection.First = localRef;
        ui.Selection.SetPicks(localRef);ui.Selection.SetBatches(new[]{localRef},new[]{linkedRef});picked = FlagSelection.Pick(ui);
        check(picked.Count == 1 && picked[0].Element == ar, "repeat native selection remains local-only");
        // Legacy source decoding is retained to identify old linked flags without losing their data.
        picked.Add(source);
        // Place probe at translated link coordinates: intersection fails if it is not transformed back.
        var linkedOnly = FlagPlanner.Create(doc, new View(), new[] { source }, new XYZ(100,200,3), settings);
        check(Math.Abs(linkedOnly.Target.Z - 0.7) < 1e-8 && linkedOnly.Rows.Single().Name == "KZh", "translated and rotated linked geometry targets host-coordinate surface and reads linked material");
        var plan = FlagPlanner.Create(doc, new View(), picked, new XYZ(100,200,3), settings);
        check(plan.Rows.Select(row => row.Name).SequenceEqual(new[] { "AR", "KZh" }), "mixed assembly orders host and transformed linked bounds despite identical element and material IDs");
        var flag = new FamilyInstance(); FlagBindings.Write(flag, picked.Concat(new[] { source }), new XYZ(100,200,3)); var binding = FlagBindings.Read(flag);
        check(binding.SourceIds.Count == 2 && FlagBindings.Sources(doc,binding).Select(s=>s.Key).SequenceEqual(picked.Select(s=>s.Key)), "binding persists host UID plus link-instance UID and linked-element UID with exact round trip");
        var second = new RevitLinkInstance { Id = new ElementId(101), Name = "KZh second", LinkedDocument = linked, Pose = new Transform { Origin = new XYZ(0,0,2) } }; doc.Elements[101] = second;
        var otherSource = new FlagSource(linked, kz, second);
        check(otherSource.Key != source.Key && FlagSource.Resolve(doc, otherSource.Key).Link == second, "two instances of same linked model remain distinct source identities");
        var materials = MaterialCatalog.Materials(doc, settings);
        check(materials.Count == 2 && materials.Select(m=>m.Key).Distinct().Count() == 2 && materials.All(m=>!m.Name.Contains("KZh")), "settings lists current-model materials only");
        settings.Excluded.Add(FlagSource.LinkedKey(link.UniqueId, linkMaterial.UniqueId));
        plan = FlagPlanner.Create(doc, new View(), picked, new XYZ(100,200,3), settings);
        check(plan.Rows.Single().Name == "AR", "excluding linked material leaves equal-UID host material visible"); settings.Excluded.Clear();
        linkMaterial.Parameters.Single().Value = "Changed KZh";
        link.Pose.Origin = new XYZ(100,200,2);
        var refreshed = FlagPlanner.Create(doc, new View(), FlagBindings.Sources(doc,binding), new XYZ(100,200,3), settings);
        check(refreshed.Rows.Select(row=>row.Name).SequenceEqual(new[] { "Changed KZh", "AR" }) && Math.Abs(refreshed.Target.Z-2.2)<1e-8, "refresh rereads linked material and current moved link transform rather than cached coordinates");
        var linkedStructure=((HostObjAttributes)linked.Elements[10]).Structure;
        linkedStructure.Layers.Add(new CompoundStructureLayer{Width=0,Material=50});
        check(FlagPlanner.Create(doc,new View(),FlagBindings.Sources(doc,binding),new XYZ(100,200,3),settings).Rows.Count==3, "refresh reads changed linked type layer count without recreating binding"); linkedStructure.Layers.RemoveAt(1);
        linkMaterial.Parameters.Single().Value = " ";
        check(FlagPlanner.Create(doc,new View(),new[]{source},new XYZ(100,200,3),settings).Rows.Single().Name == "-", "empty linked shared parameter stays dash with no host-material fallback");
        localMaterial.Parameters.Add(new Parameter { Id = new ElementId(700), Value = "Host ordinary" }); linkMaterial.Parameters.Add(new Parameter { Id = new ElementId(700), Value = "Unrelated linked ordinary" });
        check(MaterialCatalog.Row(linked,kz,new CompoundStructureLayer{Material=50,Width=0.2},new FlagSettings{ParameterKey="id:700"},link.UniqueId).Name=="-", "host project parameter numeric ID cannot read unrelated linked project parameter");
        var customGuid = Guid.NewGuid(); linkMaterial.Parameters.Add(new Parameter { IsShared=true,GUID=customGuid,Definition=new Definition{Name="Only in link"} });
        check(!MaterialCatalog.Parameters(doc).Any(p=>p.Key=="guid:"+customGuid.ToString("D")), "settings excludes parameters that exist only in linked materials");
        link.LinkedDocument = null;
        check(!filter.AllowElement(link) && Rejects(()=>FlagBindings.Sources(doc,binding)), "unloaded link prevents selection and full refresh instead of silently dropping its layers"); link.LinkedDocument=linked;
        linked.Elements.Remove(1);
        check(Rejects(()=>FlagBindings.Sources(doc,binding)), "deleted linked source prevents partial refresh"); linked.Elements[1]=kz;
        doc.Elements.Remove(100);
        check(Rejects(()=>FlagBindings.Sources(doc,binding)), "deleted link instance cannot resolve a different instance of the same RVT"); doc.Elements[100]=link;
        check(Rejects(()=>FlagSource.Resolve(doc,"link|broken|bad")), "malformed linked source address reports an invalid binding");
        // A wall rotated around Z: exterior normal must be transformed before ordering.
        var wall = new Wall { Id=new ElementId(2),Orientation=new XYZ(0,-1,0),Geometry=new GeometryElement{new Solid{Min=new XYZ(-5,0,0),Max=new XYZ(5,0.3,10)}} };
        linked.Elements[2]=wall; linked.Elements[10]=new HostObjAttributes{Structure=new CompoundStructure{Layers={new CompoundStructureLayer{Width=0.1,Material=50},new CompoundStructureLayer{Width=0.2,Material=51}}}};
        linkMaterial.Parameters.Single(p=>p.IsShared && p.GUID==FlagDefaults.MaterialNameGuid).Value="Exterior";
        var interior=new Material{Id=new ElementId(51)};interior.Parameters.Add(new Parameter{IsShared=true,GUID=FlagDefaults.MaterialNameGuid,Value="Interior"});linked.Elements[51]=interior;
        link.Pose.Origin=new XYZ(100,200,5);
        var wallSource=new FlagSource(linked,wall,link);
        var left=FlagPlanner.Create(doc,new View(),new[]{wallSource},new XYZ(98,200,7),settings);
        var right=FlagPlanner.Create(doc,new View(),new[]{wallSource},new XYZ(102,200,7),settings);
        check(left.Rows[0].Name=="Interior" && right.Rows[0].Name=="Exterior" && Math.Abs(left.Target.X-99.7)<1e-8 && Math.Abs(right.Target.X-100)<1e-8, "rotated linked wall transforms exterior direction and arrow target consistently");
        var complex=((HostObjAttributes)linked.Elements[10]).Structure; complex.IsVerticallyCompound=true; complex.AtHeight=(height,offset)=>complex;
        linked.Elements[11]=new Level{ProjectElevation=0}; wall.Parameters[BuiltInParameter.WALL_USER_HEIGHT_PARAM]=new Parameter{Number=10};
        FlagPlanner.Create(doc,new View(),new[]{wallSource},new XYZ(98,200,7),settings);
        check(Math.Abs(complex.SampledOffset-2)<1e-8, "linked complex wall samples source elevation after inverse transform");
        link.Pose.BasisY=new XYZ(1,0,0);
        var mirroredLeft=FlagPlanner.Create(doc,new View(),new[]{wallSource},new XYZ(98,200,7),settings);
        var mirroredRight=FlagPlanner.Create(doc,new View(),new[]{wallSource},new XYZ(102,200,7),settings);
        check(mirroredLeft.Rows[0].Name=="Exterior" && mirroredRight.Rows[0].Name=="Interior" && Math.Abs(mirroredLeft.Target.X-100)<1e-8 && Math.Abs(mirroredRight.Target.X-100.3)<1e-8, "mirrored rotated link preserves physical wall sides and surface targets");
        check(new LayerRow{ThicknessMm=10,NominalVariableThickness=true}.ThicknessText=="от 10 мм (перем.)" && new LayerRow{ThicknessMm=10,MaximumThicknessMm=80}.ThicknessText=="10–80 мм", "variable fallback reports from minimum while actual range remains numeric");
    }
}
