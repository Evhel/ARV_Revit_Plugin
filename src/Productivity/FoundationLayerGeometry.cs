using System;
using System.Collections.Generic;
using System.Linq;
using System.Globalization;
using Autodesk.Revit.DB;

namespace ARV.Productivity
{
    internal static class FoundationLayerGeometry
    {
        // Solve n · displacement = thickness for all faces meeting at a vertex.
        // Two planes give a bisector, three independent planes fix the corner.
        internal static XYZ Offset(IList<XYZ> normals, double thickness)
        {
            var first = normals[0];
            var second = normals.OrderBy(n => n.DotProduct(first)).First();
            var axis = first.CrossProduct(second);
            var move = first * thickness;
            if (axis.GetLength() > 1e-8)
            {
                move = (first + second) * (thickness / (1 + first.DotProduct(second)));
                var third = normals.OrderByDescending(n => Math.Abs(axis.DotProduct(n))).First();
                double determinant = third.DotProduct(axis);
                if (Math.Abs(determinant) > 1e-8)
                    move += axis * ((thickness - third.DotProduct(move)) / determinant);
            }
            if (normals.Any(n => !(Math.Abs(n.DotProduct(move) - thickness) < 0.001 / 304.8)))
                throw new InvalidOperationException("Смежные грани не образуют общий угол при заданной толщине.");
            return move;
        }

        private sealed class Corner
        {
            internal XYZ Point, Bottom;
            internal readonly List<XYZ> Normals = new List<XYZ>();
        }

        // Each ARV blend has two parallel caps. Its inclined side walls at mitres
        // must not become extra bottom faces of the next layer.
        internal static bool TryBuildBelowLayer(FamilyInstance instance, double thickness, double shortEdge, IList<Solid> bodies)
        {
            const string prefix = "ARV_FoundationLayer|normal-mm=";
            var tag = instance.get_Parameter(BuiltInParameter.ALL_MODEL_INSTANCE_COMMENTS)?.AsString();
            if (tag == null || !tag.StartsWith(prefix, StringComparison.Ordinal)) return false;
            double previousMm;
            if (!double.TryParse(tag.Substring(prefix.Length).Split('|')[0], NumberStyles.Float,
                CultureInfo.InvariantCulture, out previousMm) || !(previousMm > 0)) return false;

            var parts = new List<Solid>();
            try
            {
                var move = Transform.CreateTranslation(-instance.GetTransform().Origin);
                using (var options = new Options { DetailLevel = ViewDetailLevel.Fine })
                    WaterproofingUnion.Collect(instance.get_Geometry(options), move, parts);
                if (parts.Count == 0) return false;
                var bottoms = new List<Face>();
                foreach (var part in parts)
                {
                    var planes = part.Faces.OfType<PlanarFace>().ToList();
                    var matches = planes.Where(bottom => bottom.FaceNormal.Z < -1e-8 &&
                        planes.Any(top => top.FaceNormal.DotProduct(bottom.FaceNormal) < -1 + 1e-9 &&
                            Math.Abs((bottom.Origin - top.Origin).DotProduct(bottom.FaceNormal) * 304.8 - previousMm) <= 0.01)).ToList();
                    if (matches.Count != 1) return false;
                    bottoms.Add(matches[0]);
                }
                var vertices = new Dictionary<Face, List<XYZ>>();
                foreach (var face in bottoms)
                {
                    var points = new List<XYZ>();
                    foreach (EdgeArray boundary in face.EdgeLoops)
                    {
                        var edges = boundary.Cast<Edge>().Select(edge => edge.AsCurveFollowingFace(face)).ToList();
                        for (int i = 0; i < edges.Count; i++)
                        {
                            var next = edges[(i + 1) % edges.Count];
                            if (!edges[i].IsBound || !next.IsBound) continue;
                            var a = edges[i].GetEndPoint(1);
                            var b = next.GetEndPoint(0);
                            if (a.DistanceTo(b) <= FoundationLayerProfile.JoinTolerance) points.Add((a + b) * 0.5);
                        }
                    }
                    vertices.Add(face, points);
                }
                Build(bottoms, thickness, shortEdge, bodies, vertices);
                return true;
            }
            finally { foreach (var part in parts) part.Dispose(); }
        }

        internal static void Build(Solid shell, double thickness, double shortEdge, IList<Solid> bodies) =>
            Build(shell.Faces.Cast<Face>(), thickness, shortEdge, bodies);

        private static void Build(IEnumerable<Face> faces, double thickness, double shortEdge, IList<Solid> bodies,
            IDictionary<Face, List<XYZ>> vertices = null)
        {
            var corners = new List<Corner>();
            Func<XYZ, Corner> find = point =>
            {
                var corner = corners.FirstOrDefault(c => c.Point.DistanceTo(point) <= FoundationLayerProfile.JoinTolerance);
                if (corner == null)
                {
                    corner = new Corner { Point = point };
                    corners.Add(corner);
                }
                return corner;
            };
            var regions = new List<Tuple<XYZ, IList<CurveLoop>>>();
            foreach (Face face in faces)
            {
                var plane = face as PlanarFace;
                if (plane == null)
                    throw new InvalidOperationException("Для слоя постоянной толщины нужны плоские скаты. Обнаружена поверхность " + face.GetType().Name + ".");
                IList<CurveLoop> loops = new List<CurveLoop>();
                var neighbours = vertices?.Where(pair => pair.Key != face).SelectMany(pair => pair.Value).ToList();
                foreach (EdgeArray boundary in plane.EdgeLoops)
                {
                    try
                    {
                        var edges = boundary.Cast<Edge>().Select(edge => edge.AsCurveFollowingFace(plane)).ToList();
                        loops.Add(FoundationLayerProfile.Close(edges, plane.Origin, plane.FaceNormal, shortEdge, neighbours));
                    }
                    catch (Exception ex) when (ex is InvalidOperationException || ex is Autodesk.Revit.Exceptions.ArgumentException)
                    {
                        throw new InvalidOperationException("Грань " + (regions.Count + 1) + ", контур " +
                            (loops.Count + 1) + ". " + ex.Message, ex);
                    }
                }
                regions.Add(Tuple.Create(plane.FaceNormal, loops));
                foreach (var curve in loops.SelectMany(loop => loop))
                {
                    if (!curve.IsBound || (!(curve is Line) && !(curve is Arc)))
                        throw new InvalidOperationException("Для слоя поддержаны отрезки и ограниченные круговые дуги.");
                    for (int i = 0; i < 2; i++) find(curve.GetEndPoint(i)).Normals.Add(plane.FaceNormal);
                }
            }
            foreach (var corner in corners) corner.Bottom = corner.Point + Offset(corner.Normals, thickness);
            foreach (var region in regions)
            {
                var normal = region.Item1;
                var loops = region.Item2;
                var outer = loops.Where(loop => loop.IsCounterclockwise(normal)).ToList();
                var holes = loops.Where(loop => !loop.IsCounterclockwise(normal)).ToList();
                if (outer.Count == 0 || (outer.Count > 1 && holes.Count > 0))
                    throw new InvalidOperationException("Не удалось однозначно определить внешние контуры и отверстия слоя.");
                foreach (var loop in outer)
                {
                    Solid part = Blend(loop, normal, thickness, shortEdge, find);
                    try
                    {
                        foreach (var hole in holes)
                        using (var cut = Blend(hole, normal, thickness, shortEdge, find))
                        {
                            var next = BooleanOperationsUtils.ExecuteBooleanOperation(part, cut, BooleanOperationsType.Difference);
                            double error = Math.Abs(part.Volume - cut.Volume - next.Volume);
                            if (error > Math.Max(1e-7, cut.Volume * 1e-5))
                            {
                                next.Dispose();
                                throw new InvalidOperationException("Отверстие вышло за границу слоя. Проверьте толщину и контур.");
                            }
                            part.Dispose();
                            part = next;
                        }
                        if (!(part.Volume > 1e-9)) throw new InvalidOperationException("Вырожденный участок слоя.");
                        bodies.Add(part);
                        part = null;
                    }
                    finally { part?.Dispose(); }
                }
            }
        }

        private static Solid Blend(CurveLoop top, XYZ normal, double thickness, double shortEdge, Func<XYZ, Corner> find)
        {
            var bottom = new List<Curve>();
            var edges = top.ToList();
            var vertices = edges.Select(edge => find(edge.GetEndPoint(0)).Bottom).ToArray();
            for (int i = 0; i < edges.Count; i++)
            {
                var edge = edges[i];
                var a = vertices[i];
                var b = vertices[(i + 1) % vertices.Length];
                if (a.DistanceTo(b) <= shortEdge || (b - a).DotProduct(edge.GetEndPoint(1) - edge.GetEndPoint(0)) <= 0)
                    throw new InvalidOperationException("При такой толщине одно из рёбер слоя исчезает или меняет направление.");
                if (edge is Line) bottom.Add(Line.CreateBound(a, b));
                else bottom.Add(Arc.Create(a, b, edge.Evaluate(0.5, true) + normal * thickness));
            }
            using (var profile = CurveLoop.Create(bottom))
            {
                var pairs = Enumerable.Range(0, bottom.Count).Select(i => new VertexPair(i, i)).ToList();
                return GeometryCreationUtilities.CreateBlendGeometry(top, profile, pairs);
            }
        }
    }
}
