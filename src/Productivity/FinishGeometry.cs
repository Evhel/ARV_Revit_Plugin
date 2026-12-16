using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
namespace ARV.Productivity
{
    internal static class FinishGeometry
    {
        internal const double Tolerance=1.0/304.8;
        internal static Room RoomFor(Element element)
        {
            if(!FinishOwnership.TryRead(element,out string uid)||string.IsNullOrWhiteSpace(uid))throw new InvalidOperationException("Нет сохранённой связи с помещением.");
            var room=element.Document.GetElement(uid) as Room;
            if(room==null)throw new InvalidOperationException("Исходное помещение удалено.");
            if(room.Location==null||room.Area<=0)throw new InvalidOperationException("Исходное помещение не размещено или не имеет площади.");
            return room;
        }
        internal static IList<CurveLoop> RoomLoops(Room room,double z)
        {
            using(var options=new SpatialElementBoundaryOptions{SpatialElementBoundaryLocation=SpatialElementBoundaryLocation.Finish})
            {
                var loops=room.GetBoundarySegments(options);
                if(loops==null||loops.Count==0)throw new InvalidOperationException("У помещения нет замкнутых границ.");
                return loops.Select(loop=>CurveLoop.Create(loop.Select(segment=>AtZ(segment.GetCurve(),z)).ToList())).ToList();
            }
        }
        internal static Curve AtZ(Curve curve,double z)
        {
            if(Math.Abs(curve.GetEndPoint(0).Z-curve.GetEndPoint(1).Z)>Tolerance)throw new InvalidOperationException("Наклонный контур не поддерживается.");
            return curve.CreateTransformed(Transform.CreateTranslation(new XYZ(0,0,z-curve.GetEndPoint(0).Z)));
        }
        internal static List<FinishEdge> Edges(IEnumerable<Curve> curves)
        {
            var edges=new List<FinishEdge>();
            foreach(var curve in curves)
            {if(!curve.IsBound)throw new InvalidOperationException("Контур содержит неограниченную кривую.");Flatten(curve,0,1,Point(curve.Evaluate(0,true)),Point(curve.Evaluate(1,true)),edges,0);}
            return edges;
        }
        private static FinishPoint Point(XYZ point)=>new FinishPoint(point.X,point.Y);
        private static void Flatten(Curve curve,double a,double b,FinishPoint p,FinishPoint q,List<FinishEdge> edges,int depth)
        {
            var chord=new FinishEdge(p,q);double mid=(a+b)/2;var m=Point(curve.Evaluate(mid,true));
            double error=new[]{.25,.5,.75}.Max(t=>FinishGeometryMath.Distance(Point(curve.Evaluate(a+(b-a)*t,true)),chord));
            if(curve is Line||error<=Tolerance/10){edges.Add(chord);return;}
            if(depth>=18)throw new InvalidOperationException("Слишком сложная кривая контура.");
            Flatten(curve,a,mid,p,m,edges,depth+1);Flatten(curve,mid,b,m,q,edges,depth+1);
        }
        internal static bool Same(IEnumerable<Curve> first,IEnumerable<Curve> second)
        {var a=Edges(first);var b=Edges(second);return FinishGeometryMath.Covered(a,b,Tolerance)&&FinishGeometryMath.Covered(b,a,Tolerance);}
        internal static bool WallMatches(Wall wall,Room room)
        {
            if(!(wall.Location is LocationCurve location))throw new InvalidOperationException("У стены нет осевой линии.");
            var expected=new List<Curve>();
            var level=wall.Document.GetElement(room.LevelId) as Level;
            double z=(level?.Elevation??0)+(room.get_Parameter(BuiltInParameter.ROOM_LOWER_OFFSET)?.AsDouble()??0)+Math.Min(100.0/304.8,room.UnboundedHeight/2);
            using(var options=new SpatialElementBoundaryOptions{SpatialElementBoundaryLocation=SpatialElementBoundaryLocation.Finish})
            {
                var loops=room.GetBoundarySegments(options);if(loops==null||loops.Count==0)throw new InvalidOperationException("У помещения нет границ.");
                foreach(var segment in loops.SelectMany(l=>l))
                {
                    var curve=segment.GetCurve();var tangent=curve.ComputeDerivatives(.5,true).BasisX.Normalize();var normal=XYZ.BasisZ.CrossProduct(tangent).Normalize();
                    var mid=curve.Evaluate(.5,true);mid=new XYZ(mid.X,mid.Y,z);XYZ inward=null;
                    foreach(double step in new[]{.005,.02,.1})
                    {if(room.IsPointInRoom(mid+normal*step)){inward=normal;break;}if(room.IsPointInRoom(mid-normal*step)){inward=-normal;break;}}
                    if(inward==null)throw new InvalidOperationException("Не определена внутренняя сторона границы помещения.");
                    // For a room-bounding finish the room edge is its inner face, not its backing face.
                    var direction=segment.ElementId==wall.Id?-inward:inward;
                    var offset=curve.CreateOffset(wall.Width/2,XYZ.BasisZ);
                    if((offset.Evaluate(.5,true)-curve.Evaluate(.5,true)).DotProduct(direction)<0)offset=curve.CreateOffset(-wall.Width/2,XYZ.BasisZ);
                    expected.Add(offset);
                }
            }
            return FinishGeometryMath.Covered(Edges(new[]{location.Curve}),Edges(expected),Tolerance);
        }
    }
}
