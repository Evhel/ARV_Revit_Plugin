using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using V=ARV.Productivity.GeneralLayerMesh.V;
using EdgeData=ARV.Productivity.MitredSkin.Edge;

namespace ARV.Productivity
{
    internal sealed class MitredLayer
    {
        private readonly MitredSkin skin;
        private readonly double thickness;
        internal double PaintArea;
        internal int Count=>skin.Faces.Count;
        internal double Correction=>skin.MaxCorrection;
        private static V Vector(XYZ p)=>new V(p.X,p.Y,p.Z);
        private static XYZ Point(V v)=>new XYZ(v.X,v.Y,v.Z);

        internal MitredLayer(Solid union,double depth,double tolerance,double shortEdge)
        {
            thickness=depth;skin=new MitredSkin(tolerance);
            foreach(var face in WaterproofingFaceSelection.SelectBottoms(union))
            {
                var plane=face as PlanarFace;
                var rings=new List<List<(V start,V? mid)>>();
                foreach(EdgeArray boundary in face.EdgeLoops)
                {
                    var ring=new List<(V start,V? mid)>();
                    foreach(Edge edge in boundary)
                    using(var curve=edge.AsCurveFollowingFace(face))
                    {
                        if(!(curve is Line)&&!(curve is Arc))throw new InvalidOperationException("Для сопряжения нужны прямые или дуги.");
                        ring.Add((Vector(curve.GetEndPoint(0)),curve is Arc?(V?)Vector(curve.Evaluate(.5,true)):null));
                    }
                    rings.Add(ring);
                }
                skin.Add(plane==null?(V?)null:Vector(plane.FaceNormal),rings);
            }
            skin.Solve(depth,shortEdge);
        }

        private Curve Shape(EdgeData e,bool bottom)
        {
            var points=bottom?skin.Bottom:skin.Top;
            XYZ a=Point(points[e.A]),b=Point(points[e.B]);
            if(!e.Mid.HasValue)return Line.CreateBound(a,b);
            V mid=e.Mid.Value;
            if(bottom)mid+=(points[e.A]-skin.Top[e.A]+points[e.B]-skin.Top[e.B])*.5;
            return Arc.Create(a,b,Point(mid));
        }

        private static BRepBuilderSurfaceGeometry SurfaceData(Surface surface)
        {
            if(surface is Plane||surface is CylindricalSurface)return BRepBuilderSurfaceGeometry.Create(surface,null);
            using(var data=ExportUtils.GetNurbsSurfaceDataForSurface(surface))
            {
                if(!data.IsValid())throw new InvalidOperationException("Некорректная поверхность торца.");
                if(data.IsRational)return BRepBuilderSurfaceGeometry.CreateNURBSSurface(data.DegreeU,data.DegreeV,
                    data.GetKnotsU(),data.GetKnotsV(),data.GetControlPoints(),data.GetWeights(),data.ReverseOrientation,null);
                return BRepBuilderSurfaceGeometry.CreateNURBSSurface(data.DegreeU,data.DegreeV,
                    data.GetKnotsU(),data.GetKnotsV(),data.GetControlPoints(),data.ReverseOrientation,null);
            }
        }

        private Solid Sew()
        {
            using(var builder=new BRepBuilder(BRepType.Solid))
            {
                var edges=new Dictionary<(int,int,bool),BRepBuilderGeometryId>();
                var ends=new Dictionary<int,BRepBuilderGeometryId>();
                foreach(var e in skin.Faces.SelectMany(f=>f.Rings).SelectMany(r=>r))
                foreach(bool low in new[]{false,true})
                {
                    if(edges.ContainsKey((e.B,e.A,low)))continue;
                    using(var curve=Shape(e,low))
                        edges.Add((e.A,e.B,low),builder.AddEdge(BRepBuilderEdgeGeometry.Create(curve)));
                }
                Action<BRepBuilderGeometryId,EdgeData,bool,bool> use=(loop,e,low,reverse)=>{
                    bool flip=!edges.ContainsKey((e.A,e.B,low));
                    builder.AddCoEdge(loop,edges[flip?(e.B,e.A,low):(e.A,e.B,low)],reverse^flip);
                };
                foreach(var patch in skin.Faces)
                foreach(bool low in new[]{false,true})
                using(var plane=Plane.CreateByNormalAndOrigin(Point(patch.N),Point(patch.Origin+patch.N*(low?thickness:0))))
                using(var surface=SurfaceData(plane))
                {
                    // A single native face can contain several disconnected outer
                    // trims. Pass each island to BRepBuilder as a separate face.
                    var outer=new List<List<EdgeData>>();var holes=new List<List<EdgeData>>();
                    foreach(var ring in patch.Rings)
                        using(var wire=CurveLoop.Create(ring.Select(e=>Shape(e,low)).ToList()))
                            (wire.IsCounterclockwise(Point(patch.N))?outer:holes).Add(ring);
                    if(outer.Count==0||(outer.Count>1&&holes.Count>0))throw new InvalidOperationException("Не определена вложенность границ.");
                    foreach(var island in outer)
                    {
                        var id=builder.AddFace(surface,!low);
                        foreach(var ring in new[]{island}.Concat(holes))
                        {
                            var loop=builder.AddLoop(id);
                            foreach(var e in low?ring.AsEnumerable():ring.AsEnumerable().Reverse())use(loop,e,low,!low);
                            builder.FinishLoop(loop);
                        }
                        builder.FinishFace(id);
                    }
                }
                foreach(var e in skin.Boundary)
                using(var a=Shape(e,false))
                using(var b=Shape(e,true))
                using(var side=RuledSurface.Create(a,b))
                using(var surface=SurfaceData(side))
                {
                    // RuledSurface may simplify to a plane or cylinder, changing UV axes.
                    Func<double,double,UV> uv=(u,v)=>{
                        UV result;double distance;
                        side.Project(a.Evaluate(u,true)*(1-v)+b.Evaluate(u,true)*v,out result,out distance);
                        return result;
                    };
                    UV center=uv(.5,.5),x=uv(.501,.5)-center,y=uv(.5,.501)-center;
                    bool reverse=(x.U*y.V-x.V*y.U<0)^!side.OrientationMatchesParametricOrientation;
                    var id=builder.AddFace(surface,reverse);
                    var loop=builder.AddLoop(id);
                    foreach(int i in new[]{e.A,e.B})if(!ends.ContainsKey(i))
                        using(var line=Line.CreateBound(Point(skin.Top[i]),Point(skin.Bottom[i])))
                            ends.Add(i,builder.AddEdge(BRepBuilderEdgeGeometry.Create(line)));
                    use(loop,e,false,false);builder.AddCoEdge(loop,ends[e.B],false);
                    use(loop,e,true,true);builder.AddCoEdge(loop,ends[e.A],true);
                    builder.FinishLoop(loop);builder.FinishFace(id);
                }
                if(builder.Finish()!=BRepBuilderOutcome.Success||!builder.IsResultAvailable())
                    throw new InvalidOperationException("Не удалось сшить грани в замкнутое тело.");
                return builder.GetResult();
            }
        }

        private Solid Blend(List<EdgeData> ring)
        {
            using(var a=CurveLoop.Create(ring.Select(e=>Shape(e,false)).ToList()))
            using(var b=CurveLoop.Create(ring.Select(e=>Shape(e,true)).ToList()))
                return GeometryCreationUtilities.CreateBlendGeometry(a,b,Enumerable.Range(0,ring.Count).Select(i=>new VertexPair(i,i)).ToList());
        }

        private Solid UniteBlends()
        {
            Solid result=null;
            try
            {
                foreach(var patch in skin.Faces)
                {
                    var outer=new List<List<EdgeData>>();var holes=new List<List<EdgeData>>();
                    foreach(var ring in patch.Rings)
                        using(var loop=CurveLoop.Create(ring.Select(e=>Shape(e,false)).ToList()))
                            (loop.IsCounterclockwise(Point(patch.N))?outer:holes).Add(ring);
                    if(outer.Count==0||(outer.Count>1&&holes.Count>0))throw new InvalidOperationException("Не удалось определить вложенность контуров.");
                    foreach(var ring in outer)
                    {
                        var part=Blend(ring);
                        try
                        {
                            foreach(var hole in holes)using(var cut=Blend(hole))
                            {
                                var next=BooleanOperationsUtils.ExecuteBooleanOperation(part,cut,BooleanOperationsType.Difference);
                                part.Dispose();part=next;
                            }
                            if(result==null){result=part;part=null;}
                            else
                            {
                                var next=WaterproofingUnion.Unite(result,part,"Сопряжение скатов.");
                                result.Dispose();result=next;
                            }
                        }
                        finally{part?.Dispose();}
                    }
                }
                var body=result;result=null;return body;
            }
            finally{result?.Dispose();}
        }

        internal void Build(IList<Solid> bodies,IList<Tuple<XYZ,XYZ>> samples,Action<string> progress)
        {
            Solid solid=null;
            try
            {
                progress("Сшивка верхних и нижних граней слоя");
                try{solid=Sew();}
                catch(Exception ex) when(ex is InvalidOperationException||ex is Autodesk.Revit.Exceptions.ArgumentException||
                    ex is Autodesk.Revit.Exceptions.InvalidOperationException||ex is Autodesk.Revit.Exceptions.InternalException)
                {
                    progress("Объединение сопряжённых участков после отказа сшивки ("+ex.Message+")");
                    solid=UniteBlends();
                }
                progress("Проверка нижней поверхности сопряжённого слоя");
                if(solid==null||!(solid.Volume>1e-9))throw new InvalidOperationException("Не получен замкнутый слой.");
                foreach(var face in solid.Faces.OfType<PlanarFace>())
                {
                    if(!skin.Faces.Any(p=>Point(p.N).DotProduct(face.FaceNormal)>1-1e-10&&
                        Math.Abs((Vector(face.Origin)-p.Origin).Dot(p.N)-thickness)<1e-6))continue;
                    PaintArea+=face.Area;
                    using(var mesh=face.Triangulate())
                    {
                        var triangle=Enumerable.Range(0,mesh.NumTriangles).Select(i=>mesh.get_Triangle(i)).OrderByDescending(t=>
                            (t.get_Vertex(1)-t.get_Vertex(0)).CrossProduct(t.get_Vertex(2)-t.get_Vertex(0)).GetLength()).First();
                        samples.Add(Tuple.Create((triangle.get_Vertex(0)+triangle.get_Vertex(1)+triangle.get_Vertex(2))/3,face.FaceNormal));
                    }
                }
                if(!(PaintArea>0))throw new InvalidOperationException("Не найдена нижняя поверхность слоя.");
                double expected=skin.Area(true);
                if(Math.Abs(PaintArea-expected)>Math.Max(1e-6,expected*1e-6))
                    throw new InvalidOperationException("Площадь нижних граней не совпала с площадью смещённых контуров.");
                bodies.Add(solid);solid=null;
            }
            finally{solid?.Dispose();}
        }
    }
}
