using ARV.Common;
using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
namespace ARV.LayerFlag
{
    internal sealed class FlagPlan
    {
        public List<LayerRow> Rows;
        public XYZ Direction, Target;
    }
    internal static class FlagPlanner
    {
        public static FlagPlan Create(Document doc, View view, IList<Element> elements, XYZ insertion, FlagSettings settings)
        {
            return Create(doc, view, elements.Select(e => new FlagSource(doc, e)).ToList(), insertion, settings);
        }
        public static FlagPlan Create(Document doc, View view, IList<FlagSource> sources, XYZ insertion, FlagSettings settings)
        {
            var elements = sources.Select(s => s.Element).ToList();
            if (elements.Count == 0) throw new InvalidOperationException("Не выбраны элементы флажка.");
            if (elements.Any(e => !LayerGeometry.Supported(e) || !HostFilter.SameGroup(elements[0], e)))
                throw new InvalidOperationException("Можно объединять кровли с перекрытиями, отдельно стены или отдельно потолки.");
            bool walls = elements[0] is Wall;
            XYZ drawingAxis = (walls ? view.RightDirection : view.UpDirection).Normalize();
            bool faceOn = walls && sources.All(s => Math.Abs(s.Transform.OfVector(((Wall)s.Element).Orientation).Normalize().DotProduct(drawingAxis)) < 1e-8);
            XYZ orderingAxis = faceOn ? view.ViewDirection.Normalize() : drawingAxis;
            var slices = new List<HostSlice>();
            double min = double.PositiveInfinity, max = double.NegativeInfinity;
            foreach (var source in sources)
            {
                var element = source.Element; var transform = source.Transform; var inverse = transform.Inverse;
                var box = element.get_BoundingBox(null);
                if (box == null) throw new InvalidOperationException(element.Id + ": нет границ для положения флажка.");
                var points = new List<XYZ>();
                foreach (double x in new[] { box.Min.X, box.Max.X }) foreach (double y in new[] { box.Min.Y, box.Max.Y }) foreach (double z in new[] { box.Min.Z, box.Max.Z })
                    points.Add(transform.OfPoint(box.Transform.OfPoint(new XYZ(x,y,z))));
                min = Math.Min(min, points.Min(p => p.DotProduct(drawingAxis))); max = Math.Max(max, points.Max(p => p.DotProduct(drawingAxis)));
                double first = points.Min(p => p.DotProduct(orderingAxis)), last = points.Max(p => p.DotProduct(orderingAxis));
                if (last <= first) last = first + LayerGeometry.Tolerance;
                // Точная линия уточняет только положение/порядок. Неудача не
                // блокирует чтение состава и переводит размещение на границы.
                var probe = faceOn ? points.Aggregate(new XYZ(0,0,0), (sum,p) => sum+p) * (1.0/points.Count) : insertion;
                if (faceOn) probe = probe + view.UpDirection * (insertion - probe).DotProduct(view.UpDirection);
                double reach = points.Max(p => p.DistanceTo(probe)) + 1;
                var start = probe - orderingAxis*reach; var end = probe + orderingAxis*reach;
                SliceInterval actual;
                if (LayerGeometry.TryInterval(element, inverse.OfPoint(start), inverse.OfPoint(end), out actual)) { first = start.DotProduct(orderingAxis)+actual.Start; last = start.DotProduct(orderingAxis)+actual.End; }
                var wall = element as Wall;
                bool reverse = wall != null ? transform.OfVector(wall.Orientation).Normalize().DotProduct(orderingAxis)>0 : transform.OfVector(new XYZ(0,0,1)).DotProduct(orderingAxis)>0;
                var slice = new HostSlice { ElementId=element.Id.GetIdValue(),SourceKey=source.Key,Start=first,End=last,Reverse=reverse };
                slice.Layers.AddRange(LayerGeometry.Composition(source.Document, element, settings, inverse.OfPoint(insertion).Z, source.Link?.UniqueId)); slices.Add(slice);
            }
            bool fromPositive; double nearest;
            IList<HostSlice> ordered;
            if (faceOn)
            {
                double position = insertion.DotProduct(drawingAxis);
                if (position >= min-LayerGeometry.Tolerance && position <= max+LayerGeometry.Tolerance) throw new InvalidOperationException("Поставьте флажок слева или справа от границ стен.");
                fromPositive = position > max; nearest = fromPositive ? max : min; ordered = slices;
            }
            else ordered = LayerOrder.FromPlacement(slices, insertion.DotProduct(orderingAxis), LayerGeometry.Tolerance, out fromPositive, out nearest);
            var rows = LayerOrder.Build(ordered, settings.Excluded, LayerGeometry.Tolerance, true);
            if (rows.Count == 0) throw new InvalidOperationException("Все слои исключены настройками.");
            return new FlagPlan { Rows=rows,Direction=drawingAxis*(fromPositive ? -1:1),Target=insertion+drawingAxis*(nearest-insertion.DotProduct(drawingAxis)) };
        }
    }
}
