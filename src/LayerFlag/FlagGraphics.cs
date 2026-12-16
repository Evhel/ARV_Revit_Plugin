using System;
using System.Collections.Generic;
using Autodesk.Revit.DB;
namespace ARV.LayerFlag
{
    internal static class FlagGraphics
    {
        public static List<Segment2> Lines(FamilyInstance flag, View view)
        {
            var result = new List<Segment2>();
            // У Generic Annotation Element.Geometry может быть null. OriginalGeometry
            // учитывает параметры экземпляра и возвращает координаты символа.
            // ComputeReferences для этого API должен оставаться false.
            using (var options = new Options { IncludeNonVisibleObjects = false, ComputeReferences = false, DetailLevel = ViewDetailLevel.Fine })
            using (var original = flag.GetOriginalGeometry(options))
                if (original != null) Collect(original, flag.GetTransform(), view, result);
            if (result.Count > 0) return result;
            using (var options = new Options { View = view, IncludeNonVisibleObjects = false })
            using (var geometry = flag.get_Geometry(options))
                if (geometry != null) Collect(geometry, Transform.Identity, view, result);
            return result;
        }
        private static void Add(Line line, Transform transform, View view, List<Segment2> result)
        {
            Add(line.GetEndPoint(0), line.GetEndPoint(1), transform, view, result);
        }
        private static void Add(XYZ start, XYZ end, Transform transform, View view, List<Segment2> result)
        {
            var segment = new Segment2(Project(transform.OfPoint(start), view), Project(transform.OfPoint(end), view));
            if ((segment.B - segment.A).Length > 1e-10) result.Add(segment);
        }
        private static Point2 Project(XYZ point, View view) => new Point2(point.DotProduct(view.RightDirection), point.DotProduct(view.UpDirection));
        private static void Collect(GeometryElement geometry, Transform transform, View view, List<Segment2> result)
        {
            foreach (var item in geometry)
            {
                var line = item as Line;
                if (line != null) { Add(line, transform, view, result); continue; }
                var polyline = item as PolyLine;
                if (polyline != null)
                {
                    var points = polyline.GetCoordinates();
                    for (int i = 1; i < points.Count; i++)
                    {
                        var a = Project(transform.OfPoint(points[i - 1]), view);
                        var b = Project(transform.OfPoint(points[i]), view);
                        if ((b - a).Length > 1e-10) result.Add(new Segment2(a, b));
                    }
                    continue;
                }
                var solid = item as Solid;
                if (solid != null)
                {
                    // Залитая головка может вернуться рёбрами Solid, а не отдельными Line.
                    foreach (Edge edge in solid.Edges)
                        using (var curve = edge.AsCurve())
                            if (curve is Line) Add((Line)curve, transform, view, result);
                    continue;
                }
                var mesh = item as Mesh;
                if (mesh != null)
                {
                    for (int i = 0; i < mesh.NumTriangles; i++)
                    {
                        var triangle = mesh.get_Triangle(i);
                        for (int edge = 0; edge < 3; edge++) Add(triangle.get_Vertex(edge), triangle.get_Vertex((edge + 1) % 3), transform, view, result);
                    }
                    continue;
                }
                var nested = item as GeometryInstance;
                if (nested != null)
                    using (var symbol = nested.GetSymbolGeometry())
                        if (symbol != null) Collect(symbol, transform.Multiply(nested.Transform), view, result);
            }
        }
    }
}
