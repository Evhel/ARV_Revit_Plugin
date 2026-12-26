using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using V=ARV.Productivity.GeneralLayerMesh.V;
using T=ARV.Productivity.GeneralLayerMesh.Triangle;

namespace ARV.Productivity
{
    internal static class GeneralLayerGeometry
    {
        internal static GeneralLayerMesh.Result Build(IList<Element> sources,double thickness,double accuracy,
            IList<Solid> bodies,IList<Tuple<XYZ,XYZ>> paintSamples,out XYZ anchor,Action<string> progress, IList<double[][]> capturedInput = null)
        {
            var solids=new List<Solid>();
            try
            {
                foreach(var element in sources.GroupBy(e=>e.Id).Select(g=>g.First()))
                {
                    int before=solids.Count;
                    using(var options=new Options{DetailLevel=ViewDetailLevel.Fine,IncludeNonVisibleObjects=false})
                        WaterproofingUnion.Collect(element.get_Geometry(options),Transform.Identity,solids);
                    if(before==solids.Count)throw new InvalidOperationException("Элемент "+element.Id+": нет объёмных тел. Он не был молча пропущен.");
                }
                if(solids.Count==0)throw new InvalidOperationException("Не выбраны объёмные тела.");
                var minima=new List<XYZ>();
                foreach(var solid in solids)using(var box=solid.GetBoundingBox())
                    for(int mask=0;mask<8;mask++)minima.Add(box.Transform.OfPoint(new XYZ(
                        (mask&1)==0?box.Min.X:box.Max.X,(mask&2)==0?box.Min.Y:box.Max.Y,(mask&4)==0?box.Min.Z:box.Max.Z)));
                anchor=new XYZ(minima.Min(p=>p.X),minima.Min(p=>p.Y),minima.Min(p=>p.Z));
                var triangles=new List<T>();
                var captureBuffer=capturedInput==null?null:new List<double[][]>();
                var move=Transform.CreateTranslation(-anchor);
                int index=0;
                foreach(var solid in solids)
                using(var local=SolidUtils.CreateTransformed(solid,move))
                using(var controls=new SolidOrShellTessellationControls())
                {
                    double requestedAccuracy=accuracy/2;
                    double factor=TessellationScale.Factor(requestedAccuracy);
                    XYZ center;
                    using(var box=local.GetBoundingBox())center=box.Transform.OfPoint((box.Min+box.Max)/2);
                    var normalization=Transform.Identity;
                    normalization.BasisX=XYZ.BasisX*factor;
                    normalization.BasisY=XYZ.BasisY*factor;
                    normalization.BasisZ=XYZ.BasisZ*factor;
                    normalization.Origin=-center*factor;
                    using(var box=local.GetBoundingBox())
                        for(int mask=0;mask<8;mask++)
                        {
                            var corner=box.Transform.OfPoint(new XYZ((mask&1)==0?box.Min.X:box.Max.X,
                                (mask&2)==0?box.Min.Y:box.Max.Y,(mask&4)==0?box.Min.Z:box.Max.Z));
                            if(!XYZ.IsWithinLengthLimits(normalization.OfPoint(corner)))
                                throw new InvalidOperationException("При таком размере тела выбранный допуск требует выхода за пределы координат Revit. Увеличьте допуск общего режима.");
                        }
                    var inverse=normalization.Inverse;
                    string context="тела "+(++index)+" / "+solids.Count+" (временный масштаб ×"+factor+", Accuracy "+(requestedAccuracy*factor*304.8).ToString("0.######")+" мм)";
                    progress("Настройка тесселяции "+context);
                    controls.Accuracy=requestedAccuracy*factor;
                    controls.DisableLevelOfDetail();
                    using(var normalized=SolidUtils.CreateTransformed(local,normalization))
                    {
                    progress("Тесселяция "+context);
                    using(var mesh=SolidUtils.TessellateSolidOrShell(normalized,controls))
                    {
                        var part=new List<T>();double signedVolume=0;
                        for(int shell=0;shell<mesh.ShellComponentCount;shell++)
                        using(var component=mesh.GetShellComponent(shell))
                        for(int i=0;i<component.TriangleCount;i++)
                        {
                            var triangle=component.GetTriangle(i);
                            V a=Point(inverse.OfPoint(component.GetVertex(triangle.VertexIndex0)));
                            V b=Point(inverse.OfPoint(component.GetVertex(triangle.VertexIndex1)));
                            V c=Point(inverse.OfPoint(component.GetVertex(triangle.VertexIndex2)));
                            if((b-a).Cross(c-a).Length<1e-20)continue;
                            part.Add(new T(a,b,c));signedVolume+=a.Dot(b.Cross(c))/6;
                        }
                        if(!(Math.Abs(signedVolume)>1e-12))throw new InvalidOperationException("Тесселяция исходного тела не содержит ориентированного замкнутого объёма.");
                        if(signedVolume<0)part=part.Select(t=>new T(t.A,t.C,t.B)).ToList();
                        progress("Отбор нижних поверхностей тела "+index+" / "+solids.Count);
                        foreach(var rawFacet in part)
                        {
                            var facet=rawFacet;
                            XYZ nativeNormal;
                            Face support=FindSupport(local,facet,out nativeNormal);
                            if(facet.N.Dot(Point(nativeNormal))<0)facet=new T(facet.A,facet.C,facet.B);
                            var planar=support as PlanarFace;
                            if(!LayerSurfaceDirection.IsLower(nativeNormal.Z,planar!=null))continue;
                            if(planar!=null)
                            {
                                // Exact native support plane, not a numerically unstable
                                // cross product of a long, narrow tessellation triangle.
                                var stable=LayerSurfaceDirection.OnNativePlane(facet,Point(planar.FaceNormal),Point(planar.Origin),accuracy/2);
                                triangles.Add(stable);
                                Capture(captureBuffer,stable,nativeNormal);
                            }
                            else
                            {
                                // A nearly vertical numerical facet must not override a
                                // well-defined lower source surface. Repair only within
                                // the declared geometric budget, never by relaxing depth.
                                if(Math.Abs(facet.N.Z)<0.001)
                                using(var hit=support.Project(Point((facet.A+facet.B+facet.C)*(1.0/3))))
                                {
                                    if(hit==null)throw new InvalidOperationException("Не удалось стабилизировать расчётный фрагмент исходной поверхности.");
                                    facet=LayerSurfaceDirection.OnNativePlane(facet,Point(nativeNormal),Point(hit.XYZPoint),accuracy/2);
                                }
                                triangles.Add(facet);
                                Capture(captureBuffer,facet,nativeNormal);
                            }
                        }
                    }
                    }
                }
                if(captureBuffer!=null)foreach(var record in captureBuffer)capturedInput.Add(record);
                var result=GeneralLayerMesh.Build(triangles,thickness,accuracy,progress);
                var profiles=LayerProfiles.Build(result,thickness,accuracy);
                double shortEdge=sources[0].Document.Application.ShortCurveTolerance;
                var ready=profiles.SelectMany(p=>LayerProfiles.Prepare(p,thickness,accuracy,shortEdge)).ToList();
                var queue=new Queue<LayerProfiles.Profile>(ready);
                int attempt=0;
                string lastRejection=null;
                while(queue.Count>0)
                {
                    var profile=queue.Dequeue();
                    progress("Выдавливание "+(++attempt)+", готово тел "+bodies.Count+
                        ", фрагментов в профиле "+profile.Parts.Count+", ребро "+(profile.MinEdge*304.8).ToString("0.######")+
                        " мм, зазор "+(profile.Gap*304.8).ToString("0.########")+" мм, масштаб ×"+profile.Scale+
                        (lastRejection==null?"":". Предыдущий отказ: "+lastRejection));
                    try { AddProfile(profile,bodies,paintSamples); }
                    catch(Exception ex) when(profile.Parts.Count>1&&GeometryFailure(ex))
                    {
                        lastRejection=ex.Message;
                        // Rebuild closed profiles on both sides of a spatial split.
                        // Each retry strictly reduces the number of source triangles.
                        foreach(var child in LayerProfiles.Split(profile,thickness,accuracy))
                            foreach(var patch in LayerProfiles.Prepare(child,thickness,accuracy,shortEdge))
                                queue.Enqueue(patch);
                    }
                }
                double expected=result.Shells.Sum(s=>s.PaintArea)*thickness;
                if(Math.Abs(bodies.Sum(s=>s.Volume)-expected)>Math.Max(1e-9,expected*1e-6))
                    throw new InvalidOperationException("Суммарный объём выдавливаний отличается от площади низа, умноженной на толщину.");
                return result;
            }
            finally{foreach(var solid in solids)solid.Dispose();}
        }

        private static bool GeometryFailure(Exception ex)=>
            ex is Autodesk.Revit.Exceptions.ArgumentException||ex is Autodesk.Revit.Exceptions.InvalidOperationException||
            ex is Autodesk.Revit.Exceptions.InternalException||ex is InvalidOperationException;

        private static void AddProfile(LayerProfiles.Profile profile,IList<Solid> bodies,
            IList<Tuple<XYZ,XYZ>> samples)
        {
            double factor=profile.Scale;
            var origin=Point(profile.Loops[0][0]);
            var loops=new List<CurveLoop>();
            Solid body=null;
            try
            {
                foreach(var ring in profile.Loops)
                {
                    var loop=new CurveLoop();
                    loops.Add(loop);
                    var vertices=ring.Select(v=>(Point(v)-origin)*factor).ToArray();
                    for(int i=0;i<vertices.Length;i++)
                    {
                        if(!XYZ.IsWithinLengthLimits(vertices[i])||!XYZ.IsWithinLengthLimits(vertices[i]-XYZ.BasisZ*(profile.Depth*factor)))
                            throw new InvalidOperationException("Размер профиля при нормализации выходит за пределы Revit.");
                        using(var line=Line.CreateBound(vertices[i],vertices[(i+1)%vertices.Length]))loop.Append(line);
                    }
                }
                using(var extrusion=GeometryCreationUtilities.CreateExtrusionGeometry(loops,-XYZ.BasisZ,profile.Depth*factor))
                using(var restore=Transform.CreateTranslation(origin))
                {
                    restore.BasisX=XYZ.BasisX/factor;
                    restore.BasisY=XYZ.BasisY/factor;
                    restore.BasisZ=XYZ.BasisZ/factor;
                    body=SolidUtils.CreateTransformed(extrusion,restore);
                }
                double volume=profile.Area*profile.Depth*Math.Abs(profile.Normal.Z);
                if(!(body.Volume>0)||Math.Abs(body.Volume-volume)>Math.Max(1e-10,volume*1e-6))
                    throw new InvalidOperationException("Объём выдавливания отличается от расчётного.");
                samples.Add(Tuple.Create(Point(profile.BottomSample),Point(profile.Normal)));
                bodies.Add(body);
                body=null;
            }
            finally
            {
                body?.Dispose();
                foreach(var loop in loops)loop.Dispose();
            }
        }

        private static Face FindSupport(Solid source,T facet,out XYZ nativeNormal)
        {
            XYZ p=Point((facet.A+facet.B+facet.C)*(1.0/3));
            var faces=source.Faces.Cast<Face>().ToList();
            // Coplanar native faces have identical classification even when a mesh
            // chord near a hole lies just outside the original trim boundary.
            var exact=faces.OfType<PlanarFace>().Where(face=>new[]{facet.A,facet.B,facet.C}.All(v=>
                Math.Abs((Point(v)-face.Origin).DotProduct(face.FaceNormal))<1e-8))
                .OrderByDescending(face=>face.FaceNormal.DotProduct(Point(facet.N))).FirstOrDefault();
            if(exact!=null){nativeNormal=exact.FaceNormal;return exact;}
            Face best=null;XYZ bestNormal=null;double bestDistance=double.PositiveInfinity,bestDot=-2;
            foreach(var face in faces)
            {
                try
                {
                    using(var hit=face.Project(p))
                    {
                        if(hit==null||!face.IsInside(hit.UVPoint))continue;
                        var normal=face.ComputeNormal(hit.UVPoint);
                        double distance=hit.Distance,dot=normal.DotProduct(Point(facet.N));
                        if(distance<bestDistance-1e-9 || (Math.Abs(distance-bestDistance)<=1e-9&&dot>bestDot))
                        {best=face;bestNormal=normal;bestDistance=distance;bestDot=dot;}
                    }
                }
                catch(Autodesk.Revit.Exceptions.InvalidOperationException){ }
            }
            if(best==null)throw new InvalidOperationException("Не удалось сопоставить расчётный треугольник с исходной поверхностью Revit. Геометрия не была молча пропущена.");
            nativeNormal=bestNormal;return best;
        }
        private static void Capture(IList<double[][]> capture,T triangle,XYZ nativeNormal)
        {
            capture?.Add(new[]{new[]{triangle.A.X,triangle.A.Y,triangle.A.Z},new[]{triangle.B.X,triangle.B.Y,triangle.B.Z},
                new[]{triangle.C.X,triangle.C.Y,triangle.C.Z},new[]{triangle.N.X,triangle.N.Y,triangle.N.Z},new[]{nativeNormal.X,nativeNormal.Y,nativeNormal.Z}});
        }
        private static V Point(XYZ p)=>new V(p.X,p.Y,p.Z);
        private static XYZ Point(V p)=>new XYZ(p.X,p.Y,p.Z);
    }
}
