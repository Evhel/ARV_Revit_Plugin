using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using ARV.LayerFlag;
internal static class LayerFlagVariableTests
{
    private static Reference Face(XYZ normal,params XYZ[] vertices)
    {
        return new Reference{Face=new PlanarFace{FaceNormal=normal,Origin=vertices[0],Vertices=vertices.ToList()}};
    }
    private static Solid Wedge(double from,double to,double slope)
    {
        var solid=new Solid{Min=new XYZ(from,-1,0),Max=new XYZ(to,1,0.6)};
        solid.ClipPlanes.Add(Tuple.Create(new XYZ(-slope,0,1),0.3));return solid;
    }
    private static HostSlice Read(Document doc,HostObject host,double x=0.5)
    {
        SliceInterval interval;LayerGeometry.TryInterval(host,new XYZ(x,0,-2),new XYZ(x,0,2),out interval);
        var slice=new HostSlice{ElementId=host.Id.IntegerValue,Start=interval.Start,End=interval.End,Reverse=true};
        slice.Layers.AddRange(LayerGeometry.Composition(doc,host,new FlagSettings{ParameterKey="name"},0));return slice;
    }
    private static bool Rejects(Action action)
    {try{action();return false;}catch(InvalidOperationException){return true;}}
    public static void Run(Action<bool,string> check)
    {
        var doc=new Document();var cs=new CompoundStructure{VariableLayerIndex=1,Width=0.3};
        cs.Layers.Add(new CompoundStructureLayer{Width=0.1,Material=50});
        cs.Layers.Add(new CompoundStructureLayer{Width=0.2,Material=51});
        doc.Elements[10]=new HostObjAttributes{Structure=cs};
        doc.Elements[50]=new Material{Id=new ElementId(50),Name="Constant"};
        doc.Elements[51]=new Material{Id=new ElementId(51),Name="Variable"};
        var floor=new Floor{Geometry=new GeometryElement{Wedge(-1,0,-0.3),Wedge(0,1,0.3)}};
        floor.BottomFaces.Add(Face(new XYZ(0,0,-1),new XYZ(-1,-1,0),new XYZ(1,-1,0),new XYZ(1,1,0),new XYZ(-1,1,0)));
        floor.TopFaces.Add(Face(new XYZ(0.3,0,1),new XYZ(-1,-1,0.6),new XYZ(0,-1,0.3),new XYZ(0,1,0.3),new XYZ(-1,1,0.6)));
        floor.TopFaces.Add(Face(new XYZ(-0.3,0,1),new XYZ(0,-1,0.3),new XYZ(1,-1,0.6),new XYZ(1,1,0.6),new XYZ(0,1,0.3)));
        var slice=Read(doc,floor);
        check(slice.Layers.Count==2,"variable floor accepts differently oriented top facets");
        check(Math.Abs(slice.Layers[0].ThicknessMm-30.48)<1e-8 && !slice.Layers[0].MaximumThicknessMm.HasValue,"constant layers retain their nominal normal thickness");
        check(Math.Abs(slice.Layers[1].ThicknessMm-60.96)<1e-8 && Math.Abs(slice.Layers[1].MaximumThicknessMm.Value-152.4)<1e-8,"variable range subtracts constant layers from full element thickness extrema");
        check(Math.Abs(slice.End-slice.Start-0.45)<1e-8,"local wedge intersection uses independently clipped sloping geometry");
        var atValley=Read(doc,floor,0);var atEdge=Read(doc,floor,0.9);
        check(atValley.Layers[1].ThicknessText==slice.Layers[1].ThicknessText && atEdge.Layers[1].ThicknessText==slice.Layers[1].ThicknessText,"full element extrema do not change with flag probe location");
        check(slice.Layers[1].ThicknessCellText=="60,96–152,4 мм","range reaches the actual thickness cell in Russian format");
        var ordered=LayerOrder.Build(new[]{slice},new HashSet<string>(),0.001);
        check(ordered[0].Name=="Variable" && ordered[0].MaximumThicknessMm==slice.Layers[1].MaximumThicknessMm,"reversal preserves variable range on matching material");
        check(LayerOrder.Build(new[]{slice},new HashSet<string>{"id:51"},0.001).Single().Name=="Constant","excluded variable material does not discard fixed layers");
        var above=FlagPlanner.Create(doc,new View(),new Element[]{floor},new XYZ(0.5,0,3),new FlagSettings{ParameterKey="name"});
        var below=FlagPlanner.Create(doc,new View(),new Element[]{floor},new XYZ(0.5,0,-3),new FlagSettings{ParameterKey="name"});
        check(above.Rows[0].Name=="Constant" && above.Rows[1].ThicknessText=="60,96–152,4 мм" && Math.Abs(above.Target.Z-0.45)<1e-8,"automatic above placement preserves range and targets the local sloped surface");
        check(below.Rows[0].Name=="Variable" && below.Rows[0].ThicknessText=="60,96–152,4 мм" && Math.Abs(below.Target.Z)<1e-8,"automatic below placement reverses layers while preserving whole element range");
        var flat=new Floor{Geometry=new GeometryElement{new Solid{Min=new XYZ(-1,-1,0),Max=new XYZ(1,1,0.3)}}};
        flat.BottomFaces=floor.BottomFaces;
        flat.TopFaces.Add(Face(new XYZ(0,0,1),new XYZ(-1,-1,0.3),new XYZ(1,-1,0.3),new XYZ(1,1,0.3)));
        check(Read(doc,flat).Layers[1].ThicknessText=="60,96 мм","variable designation without shape edits keeps one actual thickness");
        var meshRoof = new RoofBase{Geometry=floor.Geometry};
        foreach(var f in floor.TopFaces) meshRoof.TopFaces.Add(new Reference{Face=new Face{Vertices=f.Face.Vertices.ToList()}});
        foreach(var f in floor.BottomFaces) meshRoof.BottomFaces.Add(new Reference{Face=new Face{Vertices=f.Face.Vertices.ToList()}});
        check(Read(doc,meshRoof).Layers[1].ThicknessText==slice.Layers[1].ThicknessText,"non-PlanarFace roof surfaces retain mesh-derived variable range");
        meshRoof.TopFaces[0].Face.Vertices.Add(new XYZ(-0.5,0,0.25));
        check(Math.Abs(Read(doc,meshRoof).Layers[1].ThicknessMm-45.72)<1e-8,"mesh range includes an internal extremum on a nonplanar roof face");
        cs.VariableLayerIndex=-1;
        check(!Read(doc,floor).Layers[1].MaximumThicknessMm.HasValue,"nonvariable layer stays nominal regardless of surface shape");
        cs.VariableLayerIndex=1;
        var bottom=floor.BottomFaces[0].Face;bottom.FaceNormal=new XYZ(0.2,0,-1);
        floor.BottomFaces.Add(Face(new XYZ(-0.2,0,-1),new XYZ(0,0,0),new XYZ(1,0,0.2),new XYZ(1,1,0.2)));
        check(Read(doc,floor).Layers[1].NominalVariableThickness,"unavailable plane keeps complete composition and marks nominal variable thickness");
        floor.BottomFaces.RemoveAt(1);bottom.FaceNormal=new XYZ(0,0,-1);
        cs.Layers[0].Width=0.4;
        check(Read(doc,floor).Layers[1].NominalVariableThickness,"negative residual cannot be presented as actual range and falls back to marked nominal value");cs.Layers[0].Width=0.1;
        cs.VariableLayerIndex=0;
        var first=Read(doc,floor);
        check(Math.Abs(first.Layers[0].ThicknessMm-30.48)<1e-8 && Math.Abs(first.Layers[0].MaximumThicknessMm.Value-121.92)<1e-8 && !first.Layers[1].MaximumThicknessMm.HasValue,"variable index zero is honored instead of assuming uppermost or last layer");
        cs.VariableLayerIndex=1;
        var ceiling=new Ceiling{Geometry=floor.Geometry,TopFaces=floor.TopFaces,BottomFaces=floor.BottomFaces};
        var roof=new RoofBase{Geometry=floor.Geometry,TopFaces=floor.TopFaces,BottomFaces=floor.BottomFaces};
        check(Read(doc,ceiling).Layers[1].ThicknessText==slice.Layers[1].ThicknessText && Read(doc,roof).Layers[1].ThicknessText==slice.Layers[1].ThicknessText,"same variable layer algorithm applies to ceiling and roof hosts");
        // Flat top with a shaped underside: choose the top as the reference plane.
        var bottomLeft=new Solid{Min=new XYZ(-1,-1,0),Max=new XYZ(0,1,0.6)};
        bottomLeft.ClipPlanes.Add(Tuple.Create(new XYZ(0.3,0,-1),-0.3));
        var bottomRight=new Solid{Min=new XYZ(0,-1,0),Max=new XYZ(1,1,0.6)};
        bottomRight.ClipPlanes.Add(Tuple.Create(new XYZ(-0.3,0,-1),-0.3));
        var inverted=new Floor{Geometry=new GeometryElement{bottomLeft,bottomRight}};
        inverted.TopFaces.Add(Face(new XYZ(0,0,1),new XYZ(-1,-1,0.6),new XYZ(1,-1,0.6),new XYZ(1,1,0.6)));
        inverted.BottomFaces.Add(Face(new XYZ(0.3,0,-1),new XYZ(-1,-1,0),new XYZ(0,-1,0.3),new XYZ(0,1,0.3)));
        inverted.BottomFaces.Add(Face(new XYZ(-0.3,0,-1),new XYZ(0,-1,0.3),new XYZ(1,-1,0),new XYZ(1,1,0)));
        var invertedRange=Read(doc,inverted);
        check(invertedRange.Reverse && invertedRange.Layers[1].ThicknessText==slice.Layers[1].ThicknessText,"flat top reference preserves upward direction and range for shaped underside");
        // A rotated plane must use its normal distance rather than global Z height.
        var n=new XYZ(0.6,0,0.8);var tangent=new XYZ(0.8,0,-0.6);
        var tiltedSolid=new Solid{Min=new XYZ(-2,-2,-2),Max=new XYZ(2,2,2)};
        tiltedSolid.ClipPlanes.Add(Tuple.Create(n*-1,0.0));
        tiltedSolid.ClipPlanes.Add(Tuple.Create(n-tangent*0.3,0.3));
        tiltedSolid.ClipPlanes.Add(Tuple.Create(tangent,1.0));
        tiltedSolid.ClipPlanes.Add(Tuple.Create(tangent*-1,0.0));
        var tilted=new Floor{Geometry=new GeometryElement{tiltedSolid}};
        tilted.BottomFaces.Add(Face(n*-1,new XYZ(0,0,0),tangent,tangent+new XYZ(0,1,0)));
        tilted.TopFaces.Add(Face(n-tangent*0.3,n*0.3,n*0.6+tangent,n*0.3+new XYZ(0,1,0)));
        var tiltedRange=Read(doc,tilted);
        check(Math.Abs(tiltedRange.Layers[1].ThicknessMm-60.96)<1e-8 && Math.Abs(tiltedRange.Layers[1].MaximumThicknessMm.Value-152.4)<1e-8,"sloped reference projects vertices along its normal, not vertical height");
    }
}
