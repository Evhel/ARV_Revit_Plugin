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

        internal static Solid Build(Solid source)
        {
            var bottoms = WaterproofingFaceSelection.SelectBottoms(source);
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
                foreach (var face in bottoms)
                    using (var column = GeometryCreationUtilities.CreateExtrusionGeometry(face.GetEdgesAsCurveLoops(), XYZ.BasisZ, height))
                    {
                        if (closure == null) closure = SolidUtils.CreateTransformed(column, Transform.Identity);
                        else
                        {
                            var next = BooleanOperationsUtils.ExecuteBooleanOperation(closure, column, BooleanOperationsType.Union);
                            closure.Dispose(); closure = next;
                        }
                    }
                return Extract(closure);
            }
            finally { closure?.Dispose(); }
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
                        var planar = face as PlanarFace;
                        if (planar == null || planar.FaceNormal.Z >= -NormalTolerance)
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

        private static Solid Extract(Solid closure)
        {
            using (var builder = new BRepBuilder(BRepType.OpenShell))
            {
                var edges = new Dictionary<string, RegisteredEdge>();
                int count = 0;
                foreach (Face face in closure.Faces)
                {
                    var planar = face as PlanarFace;
                    if (planar == null || planar.FaceNormal.Z >= -NormalTolerance) continue;
                    var faceId = builder.AddFace(BRepBuilderSurfaceGeometry.Create(face.GetSurface(), null),
                        !face.OrientationMatchesSurfaceOrientation);
                    foreach (EdgeArray loop in face.EdgeLoops)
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
                    var planar = face as PlanarFace;
                    if (planar == null || planar.FaceNormal.Z >= -NormalTolerance)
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
