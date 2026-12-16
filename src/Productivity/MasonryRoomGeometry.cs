using ARV.Common;
#if REVIT2024
using ArvId = System.Int64;
#else
using ArvId = System.Int32;
#endif
using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
namespace ARV.Productivity
{
    public sealed partial class MasonryDimensionsCommand
    {
        private bool Inside(Room room,XYZ point)
        {
            var level=Doc.GetElement(room.LevelId) as Level;if(level==null)return false;
            double z=level.Elevation+(room.get_Parameter(BuiltInParameter.ROOM_LOWER_OFFSET)?.AsDouble()??0)+Feet(1);
            return room.IsPointInRoom(new XYZ(point.X,point.Y,z));
        }
        private bool RoomInFragment(Room room,HashSet<ArvId> selected)
        {
            if(selected.Contains(room.Id.GetIdValue()))return true;
            var walls=new HashSet<ArvId>(RoomSegments(room).Select(s=>s.ElementId.GetIdValue()));
            return selected.Any(id=>walls.Contains(id)||(Doc.GetElement(ARV.Common.ElementIds.Create(id)) is FamilyInstance door&&door.Host!=null&&walls.Contains(door.Host.Id.GetIdValue())));
        }
        private static List<BoundarySegment> RoomSegments(Room room)
        {using(var options=new SpatialElementBoundaryOptions{SpatialElementBoundaryLocation=SpatialElementBoundaryLocation.Finish})return (room.GetBoundarySegments(options)??new List<IList<BoundarySegment>>()).SelectMany(s=>s).ToList();}
        private List<PlanarFace> BoundaryFaces(Room room,View view,XYZ normal)
        {
            var result=new List<PlanarFace>();var seen=new HashSet<string>();
            foreach(var segment in RoomSegments(room))
            {
                var wall=Doc.GetElement(segment.ElementId) as Wall;var line=segment.GetCurve() as Line;
                if(wall==null||line==null||Math.Abs(line.Direction.DotProduct(normal))>1e-4)continue;
                var center=line.Evaluate(.5,true);
                var face=Faces(wall,new Options{ComputeReferences=true,View=view},normal)
                    .OrderBy(f=>Math.Abs((f.Origin-center).DotProduct(normal))).ThenByDescending(f=>f.Area).FirstOrDefault();
                if(face!=null&&seen.Add(face.Reference.ConvertToStableRepresentation(Doc)))result.Add(face);
            }
            return result;
        }
        private void DoorDimensions(FamilyInstance door,ViewPlan view,DimensionType type,double offset,List<Room> rooms)
        {
            var host=door.Host as Wall;if(host==null||!((host.Location as LocationCurve)?.Curve is Line axis))throw new InvalidOperationException("У двери нет прямой стены-основы.");
            var center=(door.Location as LocationPoint)?.Point;if(center==null)throw new InvalidOperationException("У двери нет точки вставки.");
            XYZ along=axis.Direction,across=XYZ.BasisZ.CrossProduct(along).Normalize();
            var left=door.GetReferences(FamilyInstanceReferenceType.Left).FirstOrDefault();var right=door.GetReferences(FamilyInstanceReferenceType.Right).FirstOrDefault();
            double width=door.get_Parameter(BuiltInParameter.DOOR_WIDTH)?.AsDouble()??door.Symbol.get_Parameter(BuiltInParameter.DOOR_WIDTH)?.AsDouble()??0;
            if(width<=0)throw new InvalidOperationException("Не найдена ширина двери.");
            if(left==null||right==null)
            {
                var jambs=Faces(host,new Options{ComputeReferences=true,View=view},along).ToList();
                left=jambs.Where(f=>(f.Origin-center).DotProduct(along)<-Feet(1)&&Math.Abs((f.Origin-center).DotProduct(along)+width/2)<Feet(100)).OrderBy(f=>Math.Abs((f.Origin-center).DotProduct(along)+width/2)).FirstOrDefault()?.Reference;
                right=jambs.Where(f=>(f.Origin-center).DotProduct(along)>Feet(1)&&Math.Abs((f.Origin-center).DotProduct(along)-width/2)<Feet(100)).OrderBy(f=>Math.Abs((f.Origin-center).DotProduct(along)-width/2)).FirstOrDefault()?.Reference;
            }
            else if(door.HandOrientation.DotProduct(along)<0){var swap=left;left=right;right=swap;}
            if(left==null||right==null)throw new InvalidOperationException("Нет опор обеих сторон дверного проёма. Нужны опоры «Слева/Справа» либо геометрические грани проёма.");
            foreach(int side in new[]{1,-1})
            {
                var inward=across*side;var p=center+inward*(host.Width/2+offset);
                foreach(var room in rooms.Where(r=>Inside(r,p)).OrderBy(r=>r.Number))
                {
                    var faces=BoundaryFaces(room,view,along).Where(f=>WithinWallSpan(f,p,across)).ToList();
                    var before=faces.Where(f=>(f.Origin-center).DotProduct(along)<-width/2-Feet(1)).OrderByDescending(f=>f.Origin.DotProduct(along)).FirstOrDefault();
                    var after=faces.Where(f=>(f.Origin-center).DotProduct(along)>width/2+Feet(1)).OrderBy(f=>f.Origin.DotProduct(along)).FirstOrDefault();
                    if(before==null||after==null)continue;
                    var references=new ReferenceArray();references.Append(before.Reference);references.Append(left);references.Append(right);references.Append(after.Reference);
                    DimensionOnce(view,Line.CreateUnbound(new XYZ(p.X,p.Y,view.GenLevel.Elevation),along),references,type,inward);return;
                }
            }
            throw new InvalidOperationException("Не найдены обе боковые стены помещения для привязки двери.");
        }
        private void RoomDimensions(Room room,ViewPlan view,DimensionType type,double offset,double spacing)
        {
            var lines=RoomSegments(room).Select(s=>s.GetCurve()).OfType<Line>().ToList();
            if(lines.Count==0)throw new InvalidOperationException("У помещения нет прямых границ для линейных размеров.");
            var axis=lines.OrderByDescending(l=>l.Length).First().Direction;axis=new XYZ(axis.X,axis.Y,0).Normalize();
            var perpendicular=XYZ.BasisZ.CrossProduct(axis).Normalize();
            RoomSpan(room,view,type,offset,spacing,axis,perpendicular);
            RoomSpan(room,view,type,offset,spacing,perpendicular,-axis);
        }
        private void RoomSpan(Room room,ViewPlan view,DimensionType type,double offset,double spacing,XYZ axis,XYZ across)
        {
            var vertices=RoomSegments(room).SelectMany(s=>s.GetCurve().Tessellate()).ToList();
            double min=vertices.Min(p=>p.DotProduct(across)),max=vertices.Max(p=>p.DotProduct(across));
            double inset=Math.Min(offset,(max-min)/3);
            var faces=BoundaryFaces(room,view,axis);if(faces.Count<2)throw new InvalidOperationException("Нет двух опорных граней стен для размера помещения.");
            var edges=new List<PlanEdge>();
            foreach(var segment in RoomSegments(room))
            {
                var points=segment.GetCurve().Tessellate();
                for(int i=0;i+1<points.Count;i++)edges.Add(new PlanEdge(points[i].DotProduct(axis),points[i].DotProduct(across),points[i+1].DotProduct(axis),points[i+1].DotProduct(across)));
            }
            foreach(var initial in new[]{min+inset,max-inset,(min+max)/2})
            {
                double station=initial;int sign=initial<=(min+max)/2?1:-1;
                for(int attempt=0;attempt<200&&station>min&&station<max;attempt++)
                {
                var sorted=faces.Where(f=>WithinWallSpan(f,across*station,across)).OrderBy(f=>f.Origin.DotProduct(axis)).ToList();
                var spans=new List<Tuple<PlanarFace,PlanarFace,double>>();
                for(int i=0;i+1<sorted.Count;i++)
                {
                    double start=sorted[i].Origin.DotProduct(axis),end=sorted[i+1].Origin.DotProduct(axis);
                    var middle=axis*((start+end)/2)+across*station;
                    if(end-start>Feet(1)&&Inside(room,middle)&&MasonryPlanIntervals.At(edges,station).Any(interval=>start>=interval[0]-Feet(1)&&end<=interval[1]+Feet(1)))spans.Add(Tuple.Create(sorted[i],sorted[i+1],end-start));
                }
                var span=spans.OrderByDescending(s=>s.Item3).FirstOrDefault();if(span==null)break;
                double a=span.Item1.Origin.DotProduct(axis),b=span.Item2.Origin.DotProduct(axis);
                var origin=axis*((a+b)/2)+across*station;origin=new XYZ(origin.X,origin.Y,view.GenLevel.Elevation);
                var references=new ReferenceArray();references.Append(span.Item1.Reference);references.Append(span.Item2.Reference);
                var signature=new HashSet<string>(references.Cast<Reference>().Select(r=>r.ConvertToStableRepresentation(Doc)));
                var matching=dimensionCache.Where(d=>d.IsValidObject&&d.GetTypeId()==type.Id&&d.NumberOfSegments==0&&d.Curve is Line&&Inside(room,d.Origin)&&d.References!=null&&signature.SetEquals(d.References.Cast<Reference>().Select(r=>r.ConvertToStableRepresentation(Doc)))).FirstOrDefault();
                var occupied=OccupiedStation(a,b,station,axis,across,spacing,matching);
                if(occupied.HasValue){station=occupied.Value+sign*spacing;continue;}
                var inward=station<(min+max)/2?across:-across;
                DimensionOnce(view,Line.CreateUnbound(origin,axis),references,type,inward,matching);return;
                }
            }
            throw new InvalidOperationException("Не удалось разместить размер внутри контура помещения.");
        }
        private double? OccupiedStation(double from,double to,double station,XYZ axis,XYZ across,double gap,Dimension ignore)
        {
            var occupied=new List<double>();
            foreach(var dimension in dimensionCache.Where(d=>d.IsValidObject&&d!=ignore))
            {
                var line=dimension.Curve as Line;if(line==null||Math.Abs(line.Direction.DotProduct(axis))<.9999)continue;
                double otherStation=line.Origin.DotProduct(across);var bounds=new List<double>();
                if(dimension.NumberOfSegments>0)
                    foreach(DimensionSegment segment in dimension.Segments){double half=(segment.Value??0)/2;bounds.Add(segment.Origin.DotProduct(axis)-half);bounds.Add(segment.Origin.DotProduct(axis)+half);}
                else if(dimension.Value.HasValue){double half=dimension.Value.Value/2;bounds.Add(dimension.Origin.DotProduct(axis)-half);bounds.Add(dimension.Origin.DotProduct(axis)+half);}
                if(bounds.Count>0&&DimensionLane.Conflicts(from,to,station,bounds.Min(),bounds.Max(),otherStation,gap,Feet(.5)))occupied.Add(otherStation);
            }
            return occupied.Count==0?(double?)null:occupied.OrderBy(value=>Math.Abs(value-station)).First();
        }
        private void MoveShortTexts(Dimension dimension,DimensionType type,XYZ inward,int scale)
        {
            Doc.Regenerate();double textHeight=(type.get_Parameter(BuiltInParameter.TEXT_SIZE)?.AsDouble()??Feet(2.5))*scale;
            try
            {
                if(dimension.NumberOfSegments>0)
                {
                    foreach(DimensionSegment segment in dimension.Segments)
                        if(segment.IsTextPositionAdjustable()&&(segment.Value??0)<Math.Max(3,(segment.ValueString??"").Length)*textHeight*.65)
                            segment.TextPosition=segment.Origin+inward*textHeight*1.5;
                }
                else if(dimension.IsTextPositionAdjustable()&&(dimension.Value??0)<Math.Max(3,(dimension.ValueString??"").Length)*textHeight*.65)
                    dimension.TextPosition=dimension.Origin+inward*textHeight*1.5;
            }
            catch(Autodesk.Revit.Exceptions.InvalidOperationException){Warnings.Add(dimension.Id+": размер создан, но его текст нельзя автоматически сдвинуть для выбранного типа.");}
        }
    }
}
