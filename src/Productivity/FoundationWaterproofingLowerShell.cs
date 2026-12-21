using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Autodesk.Revit.DB;

namespace ARV.Productivity
{
    internal static class WaterproofingLowerShell
    {
        private const double NormalTolerance = 1e-8;

        internal static Solid Build(Solid source, double shortEdge, out string endReport, bool alignEnds = true)
        {
            var bottoms = WaterproofingFaceSelection.SelectBottoms(source);
            // A ready roof often already has a single lower envelope. Re-unioning
            // tangent columns adds no geometry and can fail in Revit's Boolean kernel.
            // Bypass only after checking the complete projected regions, including holes.
            if (CanUseDirectFaces(bottoms))
            {
                var direct = Extract(bottoms, shortEdge, alignEnds, out endReport);
                endReport = "Нижняя оболочка: исходные грани без повторного Boolean.\n" + endReport;
                return direct;
            }
            if (bottoms.Any(f => !(f is PlanarFace)))
                throw new InvalidOperationException("Неплоские нижние скаты перекрываются в плане либо имеют неподдерживаемые границы. " +
                    "Их нельзя передать плоскому восходящему замыканию без изменения геометрии. Сохраните JSON ошибки.");
            double minimum = double.PositiveInfinity, maximum = double.NegativeInfinity;
            using (var box = source.GetBoundingBox())
                for (int mask = 0; mask < 8; mask++)
                {
                    var point = box.Transform.OfPoint(new XYZ((mask & 1) == 0 ? box.Min.X : box.Max.X,
                        (mask & 2) == 0 ? box.Min.Y : box.Max.Y, (mask & 4) == 0 ? box.Min.Z : box.Max.Z));
                    minimum = Math.Min(minimum, point.Z); maximum = Math.Max(maximum, point.Z);
                }
            double height = maximum - minimum + 1.0;
            Solid closure = null;
            try
            {
                // Upward closure fills the cavities above all lower faces. Union then removes
                // every surface hidden above a deeper pit. No face-area or selection-order priority.
                int index = 0;
                foreach (var face in bottoms)
                    using (var column = GeometryCreationUtilities.CreateExtrusionGeometry(face.GetEdgesAsCurveLoops(), XYZ.BasisZ, height))
                    {
                        index++;
                        if (closure == null) closure = SolidUtils.CreateTransformed(column, Transform.Identity);
                        else
                        {
                            var next = WaterproofingUnion.Unite(closure, column,
                                "Нижняя оболочка: объединение участка " + index + " из " + bottoms.Count + ".");
                            closure.Dispose(); closure = next;
                        }
                    }
                return Extract(closure.Faces.Cast<Face>().Where(f => f is PlanarFace && ((PlanarFace)f).FaceNormal.Z < -NormalTolerance).ToList(), shortEdge, alignEnds, out endReport);
            }
            finally { closure?.Dispose(); }
        }

        private static bool CanUseDirectFaces(IList<Face> faces)
        {
            var regions = new List<IList<WaterproofingProjection.Boundary>>();
            foreach (var face in faces)
            {
                var region = new List<WaterproofingProjection.Boundary>();
                foreach (var loop in face.GetEdgesAsCurveLoops())
                    foreach (var curve in loop)
                    {
                        if (!curve.IsBound) return false;
                        var first = curve.GetEndPoint(0); var last = curve.GetEndPoint(1);
                        if (curve is Line)
                            region.Add(WaterproofingProjection.Boundary.Line(first.X, first.Y, last.X, last.Y));
                        else
                        {
                            var arc = curve as Arc;
                            // A tilted circular arc projects to an ellipse. Unsupported
                            // projections deliberately retain the original Boolean path.
                            if (arc == null || Math.Abs(arc.Normal.X) > 1e-12 || Math.Abs(arc.Normal.Y) > 1e-12) return false;
                            double start = Math.Atan2(first.Y - arc.Center.Y, first.X - arc.Center.X);
                            double sweep = (arc.GetEndParameter(1) - arc.GetEndParameter(0)) * Math.Sign(arc.Normal.Z);
                            region.Add(WaterproofingProjection.Boundary.Arc(arc.Center.X, arc.Center.Y, arc.Radius, start, sweep));
                        }
                    }
                regions.Add(region);
            }
            return WaterproofingProjection.AreDisjoint(regions);
        }

        internal static void ValidateCreatedElement(Element element)
        {
            var solids = new List<Solid>();
            try
            {
                using (var options = new Options { DetailLevel = ViewDetailLevel.Fine })
                    WaterproofingUnion.Collect(element.get_Geometry(options), Transform.Identity, solids, true);
                int faces = 0;
                foreach (var solid in solids)
                    foreach (Face face in solid.Faces)
                    {
                        if (!WaterproofingFaceSelection.IsDownwardOnly(face))
                            throw new InvalidOperationException("Revit изменил нижнюю оболочку: появились лишние грани. Основа не загружена в проект.");
                        faces++;
                    }
                if (faces == 0) throw new InvalidOperationException("Revit не сохранил поверхности открытой оболочки. Основа не загружена в проект.");
            }
            finally { foreach (var solid in solids) solid.Dispose(); }
        }
        private sealed class RegisteredEdge
        {
            internal BRepBuilderGeometryId Id;
            internal bool Reversed;
        }

        private static Solid Extract(IList<Face> lowerFaces, double shortEdge, bool alignEnds, out string endReport)
        {
            using (var builder = new BRepBuilder(BRepType.OpenShell))
            {
                var edges = new Dictionary<string, RegisteredEdge>();
                int count = 0;
                var planarFaces = lowerFaces.OfType<PlanarFace>().ToList();
                Func<Curve, string> curveKey = c => { bool reverse; return EdgeKey(c, out reverse); };
                // Non-planar neighbours must still protect shared boundaries against
                // local end edits even though they are not candidates for that edit.
                var protectedEdges = lowerFaces.Where(f => !(f is PlanarFace))
                    .SelectMany(f => f.GetEdgesAsCurveLoops()).SelectMany(l => l).Select(curveKey).ToList();
                var ends = alignEnds ? WaterproofingEnds.Create(planarFaces, curveKey, shortEdge, protectedEdges)
                    : new WaterproofingEnds.Change();
                endReport = "Торцы перепадов: обработано " + ends.Steps + "; максимальная правка " + (ends.MaxMove * 304.8).ToString("0.###") + " мм (предел 5 мм).";
                if (ends.RoundedEnds > 0) endReport += " Спрямлено локальных дуг торцов: " + ends.RoundedEnds + ".";
                if (ends.Merged.Count > 0) endReport += " Убрано внутренних швов ската: " + ends.Merged.Count + ".";
                if (ends.Skipped > 0) endReport += " Пропущено несовместимых или превышающих допуск участков: " + ends.Skipped + ".";
                for (int faceIndex = 0; faceIndex < lowerFaces.Count; faceIndex++)
                {
                    Face face = lowerFaces[faceIndex]; var planar = face as PlanarFace;
                    int planarIndex = planar == null ? -1 : planarFaces.IndexOf(planar);
                    if (ends.Merged.Contains(planarIndex)) continue;
                    BRepBuilderGeometryId faceId;
                    using (var surface = WaterproofingSurfaceCopy.Create(face))
                        faceId = builder.AddFace(surface, !face.OrientationMatchesSurfaceOrientation);
                    IList<CurveLoop> corrected;
                    if (ends.Loops.TryGetValue(planarIndex, out corrected))
                    {
                        foreach (var boundary in corrected)
                        {
                            var loopId = builder.AddLoop(faceId);
                            foreach (var curve in boundary)
                            {
                                bool reversed; string key = EdgeKey(curve, out reversed); RegisteredEdge shared;
                                if (!edges.TryGetValue(key, out shared))
                                {
                                    shared = new RegisteredEdge { Id = builder.AddEdge(BRepBuilderEdgeGeometry.Create(curve)), Reversed = reversed };
                                    edges.Add(key, shared);
                                }
                                builder.AddCoEdge(loopId, shared.Id, reversed != shared.Reversed);
                            }
                            builder.FinishLoop(loopId);
                        }
                    }
                    else foreach (EdgeArray loop in face.EdgeLoops)
                    {
                        var loopId = builder.AddLoop(faceId);
                        foreach (Edge edge in loop)
                        {
                            var curve = edge.AsCurve();
                            bool reversed;
                            string key = EdgeKey(curve, out reversed);
                            RegisteredEdge shared;
                            if (!edges.TryGetValue(key, out shared))
                            {
                                shared = new RegisteredEdge { Id = builder.AddEdge(BRepBuilderEdgeGeometry.Create(curve)), Reversed = reversed };
                                edges.Add(key, shared);
                            }
                            builder.AddCoEdge(loopId, shared.Id, edge.IsFlippedOnFace(face) ^ (reversed != shared.Reversed));
                        }
                        builder.FinishLoop(loopId);
                    }
                    builder.FinishFace(faceId);
                    count++;
                }
                if (count == 0 || builder.Finish() != BRepBuilderOutcome.Success || !builder.IsResultAvailable())
                    throw new InvalidOperationException("Не удалось сшить нижнюю оболочку. Закрытый объём с лишними стенками вместо неё не создаётся.");
                var result = builder.GetResult();
                foreach (Face face in result.Faces)
                {
                    if (!WaterproofingFaceSelection.IsDownwardOnly(face))
                    {
                        result.Dispose();
                        throw new InvalidOperationException("В оболочке появились верхние или вертикальные грани. Создание отменено.");
                    }
                }
                return result;
            }
        }

        private static string EdgeKey(Curve curve, out bool reversed)
        {
            // Sampling identifies the same edge from adjacent face wrappers; it is NOT used
            // to create geometry. BRep receives the original analytical curves, including arcs.
            // The quantisation is 1e-9 feet (~0.3 nm), not a modelling/snapping tolerance.
            var points = curve.Tessellate().Select(p => string.Join(",", new[] { p.X, p.Y, p.Z }
                .Select(v => Math.Round(v, 9).ToString("F9", CultureInfo.InvariantCulture)))).ToList();
            string forward = string.Join(";", points), backward = string.Join(";", points.AsEnumerable().Reverse());
            reversed = string.CompareOrdinal(forward, backward) > 0;
            return curve.GetType().FullName + ":" + (reversed ? backward : forward);
        }
    }
}
