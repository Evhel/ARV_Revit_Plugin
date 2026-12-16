using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using ARV.LayerFlag;
using Autodesk.Revit.DB;
internal static class LayerFlagPlacementReportsTests
{
    private static Point2 Point(string value){var v=value.Split(',');return new Point2(double.Parse(v[0],CultureInfo.InvariantCulture),double.Parse(v[1],CultureInfo.InvariantCulture));}
    private static List<string> Lines(string file){using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream(file))using(var reader=new StreamReader(stream))return reader.ReadToEnd().Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries).ToList();}
    private static List<Segment2> Segments(List<string> lines,string prefix)
    {
        int start=lines.FindIndex(l=>l.StartsWith(prefix));var result=new List<Segment2>();
        for(int i=start+1;i<lines.Count && lines[i].StartsWith("Line ");i++){var v=lines[i].Substring(5).Split(new[]{" -> "},StringSplitOptions.None);result.Add(new Segment2(Point(v[0]),Point(v[1])));}return result;
    }
    public static void Run(Action<bool,string> check)
    {
        var narrow=Lines("narrow-head-20261102.txt");
        var narrowInsertion=Point(narrow.Single(l=>l.StartsWith("Insertion: ")).Substring(11));var narrowTarget=Point(narrow.Single(l=>l.StartsWith("Target: ")).Substring(8));
        var narrowLines=Segments(narrow,"Side=0; position=90;");double nominal=double.Parse(narrow.Single(l=>l.StartsWith("Shaft paper feet: ")).Substring("Shaft paper feet: ".Length),CultureInfo.InvariantCulture)*100;
        var narrowShape=ArrowGeometry.FindForPlacement(narrowLines,0.02/304.8*100,new Point2(-1,0),nominal);
        check(narrowShape!=null,"owner report 2026-11-02: closed narrow 20-degree head is recognized despite nominal shaft mismatch");
        check(narrowShape!=null&&(narrowShape.Tip-narrowTarget).Length<1e-8&&(narrowShape.Base-narrowInsertion).Length<1e-8,"owner report: physical tip and table junction already coincide with target and insertion");
        check(narrowShape!=null&&Math.Abs(narrowShape.StemLength-(narrowTarget-narrowInsertion).Length)<1e-8&&Math.Abs(narrowShape.StemLength-nominal)>1,"owner report: visible length is used, not a fabricated nominal 20 mm shaft");
        check(ArrowGeometry.FindForPlacement(narrowLines,0.02/304.8*100,new Point2(1,0),nominal)==null,"owner report: opposite arrow direction is still rejected");
        var horizontal=Lines("horizontal-collinear.txt");var insertion=Point(horizontal.Single(l=>l.StartsWith("Insertion: ")).Substring(11));var target=Point(horizontal.Single(l=>l.StartsWith("Target: ")).Substring(8));double expected=(target-insertion).Length;
        var lines=Segments(horizontal,"Side=1; position=1;");
        var shape=ArrowGeometry.Find(lines,0.02/304.8*100,new Point2(1,0),expected);
        check(shape!=null && Math.Abs(shape.StemLength-expected)<1e-8,"actual horizontal report no longer includes 132-foot table border in shaft");
        check(shape!=null && (shape.Tip+(insertion-shape.Base)-target).Length<1e-8,"actual horizontal report reaches target after shifting real shaft base to insertion");
        var shortReport=Lines("short-arrow.txt");insertion=Point(shortReport.Single(l=>l.StartsWith("Insertion: ")).Substring(11));target=Point(shortReport.Single(l=>l.StartsWith("Target: ")).Substring(8));expected=(target-insertion).Length;
        var shortLines=Segments(shortReport,"Side=0; position=3;");
        var shortShape=ArrowGeometry.Find(shortLines,0.02/304.8*100,new Point2(0,-1),expected);
        check(shortShape!=null && Math.Abs(shortShape.StemLength-expected)<1e-8,"actual short-arrow geometry accepts 6.5 mm shaft with 5 mm head and separates table rows");
        check(ArrowGeometry.Find(lines,0.02/304.8*100,new Point2(1,0),expected/10)==null,"known native length must not select a spurious axis joint");
        var doc=new Document();var type=new HostObjAttributes{Structure=new CompoundStructure{Width=0.2}};type.Structure.Layers.Add(new CompoundStructureLayer{Width=0.2,Material=50});doc.Elements[10]=type;
        doc.Elements[50]=new Material{Id=new ElementId(50),Name="Outside"};
        var wall=new Wall{Orientation=new XYZ(0,-1,0),Location=new LocationCurve{Curve=Line.CreateBound(new XYZ(-5,0,0),new XYZ(5,0,0))},Geometry=new GeometryElement{new Solid{Min=new XYZ(-5,0,0),Max=new XYZ(5,0.2,10)}}};
        var view=new View();var settings=new FlagSettings{ParameterKey="name"};
        var left=FlagPlanner.Create(doc,view,new Element[]{wall},new XYZ(-8,-2,5),settings);
        var right=FlagPlanner.Create(doc,view,new Element[]{wall},new XYZ(8,-2,5),settings);
        check(left.Rows.Single().Name=="Outside" && left.Direction.X>0 && Math.Abs(left.Target.X+5)<1e-8,"face-on wall reads real thickness along view depth and anchors left leader to projected edge");
        check(right.Rows.Single().Name=="Outside" && right.Direction.X<0 && Math.Abs(right.Target.X-5)<1e-8,"face-on wall right placement keeps viewer-side layer order");
        var otherType=new HostObjAttributes{Structure=new CompoundStructure{Width=0.1}};otherType.Structure.Layers.Add(new CompoundStructureLayer{Width=0.1,Material=51});doc.Elements[20]=otherType;doc.Elements[51]=new Material{Id=new ElementId(51),Name="Behind"};
        var behind=new Wall{TypeId=new ElementId(20),Orientation=new XYZ(0,1,0),Location=wall.Location,Geometry=new GeometryElement{new Solid{Min=new XYZ(-5,0.2,0),Max=new XYZ(5,0.3,10)}}};
        var composed=FlagPlanner.Create(doc,view,new Element[]{behind,wall},new XYZ(-8,-2,5),settings);
        check(composed.Rows.Select(r=>r.Name).SequenceEqual(new[]{"Outside","Behind"}),"multiple face-on walls are sorted by visible depth rather than selection or leader side");
        type.Structure.Layers.Clear();type.Structure.Layers.Add(new CompoundStructureLayer{Width=0.05,Material=50});type.Structure.Layers.Add(new CompoundStructureLayer{Width=0.15,Material=52});doc.Elements[52]=new Material{Id=new ElementId(52),Name="Inside"};
        var outside=FlagPlanner.Create(doc,view,new Element[]{wall},new XYZ(-8,-2,5),settings);
        check(outside.Rows.Select(r=>r.Name).SequenceEqual(new[]{"Outside","Inside"}),"wall viewed from exterior lists exterior layers first");
        wall.Orientation=new XYZ(0,1,0);
        var inside=FlagPlanner.Create(doc,view,new Element[]{wall},new XYZ(8,-2,5),settings);
        check(inside.Rows.Select(r=>r.Name).SequenceEqual(new[]{"Inside","Outside"}),"flipped wall viewed from interior reverses composition independently of leader side");
    }
}
