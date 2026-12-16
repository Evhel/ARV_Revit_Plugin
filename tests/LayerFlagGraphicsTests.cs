using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using ARV.LayerFlag;
internal static class LayerFlagGraphicsTests
{
    private static Line Line(XYZ a,XYZ b)=>Autodesk.Revit.DB.Line.CreateBound(a,b);
    private static GeometryElement Graphic()
    {
        var tip=new XYZ(0,-20,0);var left=new XYZ(-1,-18,0);var right=new XYZ(1,-18,0);
        var head=new Solid();head.Edges.Add(new Edge{Curve=Line(tip,left)});head.Edges.Add(new Edge{Curve=Line(left,right)});head.Edges.Add(new Edge{Curve=Line(right,tip)});
        // Duplicate reversed edge as produced by adjacent solid faces.
        head.Edges.Add(new Edge{Curve=Line(left,tip)});
        return new GeometryElement{
            head,
            new PolyLine{Points=new[]{new XYZ(0,-18,0),new XYZ(0,-10,0),new XYZ(0,0,0)}},
            new PolyLine{Points=new[]{new XYZ(0,0,0),new XYZ(-40,0,0),new XYZ(-40,12,0),new XYZ(0,12,0),new XYZ(0,0,0)}}
        };
    }
    private static bool Near(Point2 a,Point2 b)=>(a-b).Length<1e-8;
    private static Point2 P(XYZ p,View view)=>new Point2(p.DotProduct(view.RightDirection),p.DotProduct(view.UpDirection));
    public static void Run(Action<bool,string> check)
    {
        var view=new View();
        foreach(int scale in new[]{1,50,100,200})
        {
            var pose=new Transform{BasisX=new XYZ(scale,0,0),BasisY=new XYZ(0,0,scale),BasisZ=new XYZ(0,-scale,0),Origin=new XYZ(100,200,300)};
            var flag=new FamilyInstance{OriginalGeometry=Graphic(),Pose=pose};
            var lines=FlagGraphics.Lines(flag,view);
            check(flag.OriginalReads==1 && flag.RenderReads==0 && lines.Count==10,"null Element.Geometry is bypassed by actual annotation adapter, scale "+scale);
            var shape=ArrowGeometry.Find(lines,0.001,new Point2(0,-1));
            check(shape!=null && Near(shape.Tip,P(pose.OfPoint(new XYZ(0,-20,0)),view)) && Near(shape.Base,P(pose.OfPoint(new XYZ(0,0,0)),view)),"filled head and split shaft use transformed symbol coordinates exactly once, scale "+scale);
            check(shape!=null && Math.Abs(shape.StemLength-20*scale)<1e-8 && ArrowGeometry.BodyBehind(lines,shape,0.001),"head back edge and shaft splits cannot reject valid table or shorten stem, scale "+scale);
        }
        var meshHead=new Mesh();meshHead.Triangles.Add(new[]{new XYZ(0,-20,0),new XYZ(-1,-18,0),new XYZ(1,-18,0)});
        var meshGraphic=Graphic();meshGraphic[0]=meshHead;
        var meshPose=new Transform{BasisX=new XYZ(1,0,0),BasisY=new XYZ(0,0,1),BasisZ=new XYZ(0,-1,0)};
        var meshLines=FlagGraphics.Lines(new FamilyInstance{OriginalGeometry=meshGraphic,Pose=meshPose},view);
        var meshShape=ArrowGeometry.Find(meshLines,0.001,new Point2(0,-1));
        check(meshShape!=null && Math.Abs(meshShape.StemLength-20)<1e-8,"triangulated filled arrowhead is recognized through actual Mesh adapter");
        var parent=new Transform{BasisX=new XYZ(50,0,0),BasisY=new XYZ(0,0,50),BasisZ=new XYZ(0,-50,0),Origin=new XYZ(100,200,300)};
        var nested=new Transform{BasisX=new XYZ(0,1,0),BasisY=new XYZ(-1,0,0),Origin=new XYZ(4,-6,0)};
        var instance=new FamilyInstance{Pose=parent,OriginalGeometry=new GeometryElement{new GeometryInstance{Transform=nested,Geometry=Graphic()}}};
        var nestedLines=FlagGraphics.Lines(instance,view);var nestedShape=ArrowGeometry.Find(nestedLines,0.001,new Point2(1,0));
        check(nestedShape!=null && Near(nestedShape.Tip,P(parent.OfPoint(nested.OfPoint(new XYZ(0,-20,0))),view)),"nested symbol rotation, translation and annotation scale compose in correct order");
        var world=new GeometryElement{Line(new XYZ(5,0,7),new XYZ(8,0,7))};
        var fallback=new FamilyInstance{Geometry=world,Pose=parent};
        var fallbackLines=FlagGraphics.Lines(fallback,view);
        check(fallback.OriginalReads==1 && fallback.RenderReads==1 && fallbackLines.Count==1 && Near(fallbackLines[0].A,new Point2(5,7)) && Near(fallbackLines[0].B,new Point2(8,7)),"rendered geometry fallback already uses project coordinates and must not be transformed twice");
        check(FlagGraphics.Lines(new FamilyInstance(),view).Count==0,"absent geometry is reported as empty without fabricating arrow shape");
        foreach(var wanted in new[]{new Point2(1,0),new Point2(-1,0),new Point2(0,1),new Point2(0,-1)})
        {
            var rear=wanted*-1;var side=new Point2(-wanted.Y,wanted.X);var tip=new Point2(17,29);
            var closed=new List<Segment2>{new Segment2(tip,tip+rear*2+side),new Segment2(tip,tip+rear*2-side),new Segment2(tip+rear*2+side,tip+rear*2-side),new Segment2(tip+rear*2,tip+rear*8),new Segment2(tip+rear*8,tip+rear*20),new Segment2(tip+rear*20,tip+rear*20+side*40)};
            var shape=ArrowGeometry.Find(closed,0.001,wanted);
            check(shape!=null && Near(shape.Base,tip+rear*20) && ArrowGeometry.BodyBehind(closed,shape,0.001),"closed head and disconnected-at-tip shaft are recognized toward "+wanted.X+","+wanted.Y);
            closed[3]=new Segment2(tip+rear*5,tip+rear*8);
            check(ArrowGeometry.Find(closed,0.001,wanted)==null,"large gap between head and shaft must not be joined across empty space");
        }
        var t=new Point2(0,0);var wrongSide=new[]{new Segment2(t,new Point2(-1,2)),new Segment2(t,new Point2(1,2)),new Segment2(t,new Point2(0,20)),new Segment2(new Point2(0,10),new Point2(10,10)),new Segment2(new Point2(10,10),new Point2(10,5))};
        check(ArrowGeometry.Find(wrongSide,0.001,new Point2(0,-1))==null,"body protruding toward the construction is still rejected");
        check(ArrowGeometry.Find(new[]{new Segment2(t,t),new Segment2(t,new Point2(0,10)),new Segment2(t,new Point2(0,10))},0.001)==null,"duplicate and degenerate lines cannot form fictitious arrowhead");
    }
}
