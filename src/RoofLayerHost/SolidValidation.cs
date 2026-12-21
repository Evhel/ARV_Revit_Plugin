using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
namespace ARV.RoofLayerHost
{
    // Query-only validation. No cuts, offsets or snapping are applied to the solids.
    internal static class SolidValidation
    {
        // Comparison tolerance only: 1 micrometre, expressed in Revit's internal feet.
        // It never drives changes to the solids, layer thickness or placement.
        private const double SourceTolerance = 0.001 / 304.8;
        // Family regeneration may round a point by a few micrometres.
        private const double FamilyTolerance = 0.01 / 304.8;
        private static IList<Curve> Boundaries(Face face)=>face.GetEdgesAsCurveLoops().SelectMany(loop=>loop).ToList();
        private static IEnumerable<XYZ> ExactBoundarySamples(Curve curve)
        {
            if(curve.IsBound)for(int i=0;i<=4;i++)yield return curve.Evaluate(i/4.0,true);
            else if(curve.IsCyclic)for(int i=0;i<8;i++)yield return curve.Evaluate(i*curve.Period/8.0,false);
            else throw new InvalidOperationException("Не удалось проверить неограниченное ребро поверхности.");
        }
        private static XYZ NearestBoundary(IList<Curve> boundaries,XYZ p)
        {
            XYZ best=null;double distance=double.PositiveInfinity;
            foreach(var curve in boundaries)
            {
                var ends=curve.IsBound?new[]{curve.GetEndPoint(0),curve.GetEndPoint(1)}:new[]{curve.Evaluate(0,false)};
                foreach(var q in ends)
                    if(q.DistanceTo(p)<distance){best=q;distance=q.DistanceTo(p);}
                using(var projected=curve.Project(p))
                    if(projected!=null)
                    {
                        if(curve.IsBound)
                        {
                            double t=curve.ComputeNormalizedParameter(projected.Parameter);
                            if(t<0||t>1)continue;
                        }
                        if(projected.XYZPoint.DistanceTo(p)<distance){best=projected.XYZPoint;distance=best.DistanceTo(p);}
                    }
            }
            return best;
        }
        private static XYZ OnSurface(Face face,IList<Curve> boundaries,XYZ approximate)
        {
            using(var projected=face.Project(approximate))
                if(projected!=null)return projected.XYZPoint;
            // Mesh coordinates can round just outside the trimmed face at an edge.
            // Only the sample is returned to the native boundary; no solid is changed.
            var boundary=NearestBoundary(boundaries,approximate);
            if(boundary==null)throw new InvalidOperationException("Не удалось получить точную контрольную точку поверхности.");
            return boundary;
        }
        private static IEnumerable<XYZ> Samples(Solid body)
        {
            int count=0;
            foreach(Face face in body.Faces)using(var mesh=face.Triangulate())
            {
                if(mesh==null||mesh.NumTriangles==0)throw new InvalidOperationException("Не удалось проверить поверхность объёма.");
                var boundaries=Boundaries(face);
                try
                {
                    foreach(var curve in boundaries)foreach(var p in ExactBoundarySamples(curve)){count++;yield return p;}
                    foreach(XYZ p in mesh.Vertices){count++;yield return OnSurface(face,boundaries,p);}
                    for(int i=0;i<mesh.NumTriangles;i++)
                    {
                        var tri=mesh.get_Triangle(i);var center=(tri.get_Vertex(0)+tri.get_Vertex(1)+tri.get_Vertex(2))/3.0;
                        count++;yield return OnSurface(face,boundaries,center);
                    }
                }
                finally{foreach(var curve in boundaries)curve.Dispose();}
            }
            if(count==0)throw new InvalidOperationException("В объёме нет проверяемых поверхностей.");
        }
        private sealed class Query:IDisposable
        {
            internal Solid Body;internal IList<Face> Faces;private IList<Curve> Edges;
            internal double MinX=double.PositiveInfinity,MinY=double.PositiveInfinity,MinZ=double.PositiveInfinity;
            internal double MaxX=double.NegativeInfinity,MaxY=double.NegativeInfinity,MaxZ=double.NegativeInfinity;
            internal Query(Solid body)
            {
                Body=body;Faces=body.Faces.Cast<Face>().ToList();
                if(Faces.Count==0||body.Volume<=1e-9)throw new InvalidOperationException("Пустой контрольный объём.");
                using(var box=body.GetBoundingBox())for(int k=0;k<8;k++)
                {
                    var p=box.Transform.OfPoint(new XYZ((k&1)==0?box.Min.X:box.Max.X,(k&2)==0?box.Min.Y:box.Max.Y,(k&4)==0?box.Min.Z:box.Max.Z));
                    MinX=Math.Min(MinX,p.X);MinY=Math.Min(MinY,p.Y);MinZ=Math.Min(MinZ,p.Z);
                    MaxX=Math.Max(MaxX,p.X);MaxY=Math.Max(MaxY,p.Y);MaxZ=Math.Max(MaxZ,p.Z);
                }
                if(new[]{MinX,MinY,MinZ,MaxX,MaxY,MaxZ}.Any(v=>double.IsNaN(v)||double.IsInfinity(v)))throw new InvalidOperationException("Некорректные границы контрольного объёма.");
                Edges=Faces.SelectMany(Boundaries).ToList();
            }
            public void Dispose(){foreach(var curve in Edges)curve.Dispose();}
            internal bool Includes(XYZ p,SolidCurveIntersectionOptions options, double tolerance)
            {
                if(p.X<MinX-tolerance||p.X>MaxX+tolerance||p.Y<MinY-tolerance||p.Y>MaxY+tolerance||p.Z<MinZ-tolerance||p.Z>MaxZ+tolerance)return false;
                foreach(var face in Faces)using(var projection=face.Project(p))
                    if(projection!=null&&projection.Distance<=tolerance)return true;
                using(var line=Line.CreateBound(new XYZ(p.X,p.Y,MinZ-1),new XYZ(p.X,p.Y,MaxZ+1)))
                using(var hits=Body.IntersectWithCurve(line,options))
                    for(int i=0;i<hits.SegmentCount;i++)using(var segment=hits.GetCurveSegment(i))
                    {
                        double a=segment.GetEndPoint(0).Z,b=segment.GetEndPoint(1).Z;
                        if(p.Z>=Math.Min(a,b)-tolerance&&p.Z<=Math.Max(a,b)+tolerance)return true;
                    }
                var edge=NearestBoundary(Edges,p);
                if(edge!=null&&edge.DistanceTo(p)<=tolerance)return true;
                return false;
            }
        }
        private static void Within(IList<Solid> containers,IEnumerable<Solid> candidates, double tolerance)
        {
            var queries=new List<Query>();
            try
            {
                foreach(var container in containers)queries.Add(new Query(container));
                if(queries.Count==0)throw new InvalidOperationException("Нет контрольного объёма.");
                using(var options=new SolidCurveIntersectionOptions{ResultType=SolidCurveIntersectionMode.CurveSegmentsInside})
                foreach(var body in candidates)foreach(var p in Samples(body))
                    if(!queries.Any(q=>q.Includes(p,options,tolerance)))throw new InvalidOperationException("Контрольная точка объёма оказалась снаружи или внутри отверстия. Локальные координаты точки, мм: "+(p.X*304.8).ToString("0.######")+"; "+(p.Y*304.8).ToString("0.######")+"; "+(p.Z*304.8).ToString("0.######")+". Контрольные границы Z, мм: "+(queries.Min(q=>q.MinZ)*304.8).ToString("0.######")+"..."+(queries.Max(q=>q.MaxZ)*304.8).ToString("0.######")+". Допуск проверки: "+(tolerance*304.8).ToString("0.###")+" мм.");
            }
            finally{foreach(var query in queries)query.Dispose();}
        }
        internal static void Contains(Solid container,IEnumerable<Solid> candidates)=>Within(new[]{container},candidates,SourceTolerance);
        internal static void Same(IList<Solid> reference,IList<Solid> actual, bool familyCopy = false)
        {
            if(reference.Count==0||actual.Count==0)throw new InvalidOperationException("Не найден объём для сравнения основы.");
            LayerPlan.CheckVolume(actual.Sum(s=>s.Volume),reference.Sum(s=>s.Volume));
            // Internal surfaces are legitimate when a family represents one body as several forms.
            double tolerance = familyCopy ? FamilyTolerance : SourceTolerance;
            try{Within(reference,actual,tolerance);}
            catch(InvalidOperationException ex){throw new InvalidOperationException("Новая основа → исходный слой. "+ex.Message,ex);}
            try{Within(actual,reference,tolerance);}
            catch(InvalidOperationException ex){throw new InvalidOperationException("Исходный слой → новая основа. "+ex.Message,ex);}
        }
    }
}
