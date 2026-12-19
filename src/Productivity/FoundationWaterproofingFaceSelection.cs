using System;
using System.Collections.Generic;
using Autodesk.Revit.DB;

namespace ARV.Productivity
{
    internal static class WaterproofingFaceSelection
    {
        private const double NormalTolerance = 1e-8;
        // Angular classification of non-planar side walls ONLY. No point, edge or
        // surface is moved. Tiny negative Z normals on a near-vertical ruled wall
        // must not be mistaken for a curved bottom requiring a roof.
        private static readonly double SideNormalTolerance = Math.Sin(0.1 * Math.PI / 180.0);

        internal static List<Face> SelectBottoms(Solid source)
        {
            var bottoms = new List<Face>();
            foreach (Face face in source.Faces)
            {
                var planar = face as PlanarFace;
                if (planar != null)
                {
                    if (planar.FaceNormal.Z < -NormalTolerance) bottoms.Add(planar);
                    continue;
                }
                // A vertical cylindrical wall has no downward component anywhere.
                var cylinder = face as CylindricalFace;
                if (cylinder != null)
                {
                    var axis = cylinder.Axis.Normalize();
                    if (Math.Sqrt(axis.X * axis.X + axis.Y * axis.Y) <= NormalTolerance) continue;
                }
                if (HasDownwardPart(face))
                {
                    string reason;
                    if (IsDownwardBilinear(face, out reason)) { bottoms.Add(face); continue; }
                    throw new InvalidOperationException("Обнаружена неподдерживаемая НИЖНЯЯ поверхность (" + face.GetType().Name + "). " +
                        reason + " Нижние поверхности не пропущены, исходная геометрия не изменена.");
                }
            }
            if (bottoms.Count == 0) throw new InvalidOperationException("Нет нижних плоских граней для гидроизоляции.");
            return bottoms;
        }

        // A ruled patch between two bounded segments is bilinear. Its unnormalised
        // normal is affine in UV; one consistent sign at all four corners proves
        // that the whole patch faces down, including the unsampled interior.
        internal static bool IsDownwardBilinear(Face face, out string reason)
        {
            reason = "Поддержаны плоские грани и RuledFace с двумя прямыми образующими, полностью направленные вниз.";
            var ruled = face as RuledFace;
            if (ruled == null) return false;
            using (var first = ruled.get_Curve(0))
            using (var second = ruled.get_Curve(1))
            {
                if (!(first is Line) || !(second is Line) || !first.IsBound || !second.IsBound)
                {
                    reason = "Образующие RuledFace: " + (first?.GetType().Name ?? "точка") + ", " + (second?.GetType().Name ?? "точка") + ". Требуются два ограниченных отрезка.";
                    return false;
                }
                var a = first.GetEndPoint(0); var b = first.GetEndPoint(1);
                var c = second.GetEndPoint(0); var d = second.GetEndPoint(1);
                Func<double, double, XYZ> normal = (u, v) =>
                    ((b - a) * (1 - v) + (d - c) * v).CrossProduct((c - a) * (1 - u) + (d - b) * u);
                using (var domain = face.GetBoundingBox())
                {
                    double midU = (domain.Min.U + domain.Max.U) / 2, midV = (domain.Min.V + domain.Max.V) / 2;
                    var middle = normal(midU, midV);
                    var native = face.ComputeNormal(new UV(midU, midV));
                    double dot = middle.DotProduct(native);
                    if (double.IsNaN(dot) || double.IsInfinity(dot) || dot == 0 ||
                        Math.Abs(dot) < (1 - 1e-8) * middle.GetLength() * native.GetLength()) return false;
                    double sign = Math.Sign(dot);
                    foreach (double u in new[] { domain.Min.U, domain.Max.U })
                        foreach (double v in new[] { domain.Min.V, domain.Max.V })
                        {
                            var n = normal(u, v); double length = n.GetLength();
                            if (length == 0 || double.IsNaN(length) || double.IsInfinity(length) || sign * n.Z >= -NormalTolerance * length)
                            { reason = "RuledFace содержит вертикальную, верхнюю или вырожденную часть."; return false; }
                        }
                    reason = null;
                    return true;
                }
            }
        }

        // Output verification only: a native NURBS copy can be returned as HermiteFace.
        // Its source patch was certified above; inspect actual normals after Revit's
        // conversion rather than rejecting a different native representation by name.
        internal static bool IsDownwardOnly(Face face)
        {
            var planar = face as PlanarFace;
            if (planar != null) return planar.FaceNormal.Z < -NormalTolerance;
            using (var mesh = face.Triangulate())
            {
                if (mesh == null || mesh.NumTriangles == 0) return false;
                foreach (XYZ vertex in mesh.Vertices)
                    if (NormalZAt(face, vertex, true) >= -NormalTolerance) return false;
                for (int i = 0; i < mesh.NumTriangles; i++)
                {
                    var t = mesh.get_Triangle(i);
                    if (NormalZAt(face, (t.get_Vertex(0) + t.get_Vertex(1) + t.get_Vertex(2)) / 3.0, true) >= -NormalTolerance) return false;
                }
            }
            return true;
        }

        private static bool HasDownwardPart(Face face)
        {
            // Tessellation supplies sample locations ONLY. Neither its triangles nor its
            // chord normals are used to rebuild/flatten geometry. Evaluate native face normals.
            using (var mesh = face.Triangulate())
            {
                if (mesh == null || mesh.NumTriangles == 0) throw CannotInspect(face);
                foreach (XYZ vertex in mesh.Vertices)
                    if (NormalZAt(face, vertex) < -SideNormalTolerance) return true;
                for (int i = 0; i < mesh.NumTriangles; i++)
                {
                    var triangle = mesh.get_Triangle(i);
                    var center = (triangle.get_Vertex(0) + triangle.get_Vertex(1) + triangle.get_Vertex(2)) / 3.0;
                    if (NormalZAt(face, center) < -SideNormalTolerance) return true;
                }
            }
            return false;
        }

        private static double NormalZAt(Face face, XYZ point, bool allowUntrimmed = false)
        {
            using (var projection = face.Project(point))
            {
                UV uv = projection?.UVPoint;
                if (uv == null && allowUntrimmed)
                {
                    // A tessellation vertex can project just outside a trimmed edge.
                    // For a known copied patch, query its original support surface;
                    // this only locates a validation sample and changes no geometry.
                    using (var surface = face.GetSurface())
                    {
                        double distance;
                        surface.Project(point, out uv, out distance);
                    }
                }
                if (uv == null) throw CannotInspect(face);
                var normal = face.ComputeNormal(uv);
                if (normal == null || double.IsNaN(normal.Z) || double.IsInfinity(normal.Z)) throw CannotInspect(face);
                return normal.Z;
            }
        }

        private static InvalidOperationException CannotInspect(Face face)
        {
            return new InvalidOperationException("Не удалось определить направление неплоской поверхности (" + face.GetType().Name + "). " +
                "Создание остановлено, чтобы не потерять участок нижней оболочки. Исходная геометрия не изменена.");
        }
    }
}
