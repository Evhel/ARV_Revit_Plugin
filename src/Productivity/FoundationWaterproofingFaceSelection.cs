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

        internal static List<PlanarFace> SelectBottoms(Solid source)
        {
            var bottoms = new List<PlanarFace>();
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
                    throw new InvalidOperationException("Обнаружена неплоская НИЖНЯЯ поверхность (" + face.GetType().Name + "). " +
                        "Эта версия поддерживает только плоское дно и плоские скаты. Криволинейный низ нельзя пропустить без потери гидроизоляции. Исходная геометрия не изменена.");
            }
            if (bottoms.Count == 0) throw new InvalidOperationException("Нет нижних плоских граней для гидроизоляции.");
            return bottoms;
        }

        private static bool HasDownwardPart(Face face)
        {
            // Tessellation supplies sample locations ONLY. Neither its triangles nor its
            // chord normals are used to rebuild/flatten geometry. Evaluate native face normals.
            using (var mesh = face.Triangulate())
            {
                if (mesh == null || mesh.NumTriangles == 0) throw CannotInspect(face);
                foreach (XYZ vertex in mesh.Vertices)
                    if (IsDownwardAt(face, vertex)) return true;
                for (int i = 0; i < mesh.NumTriangles; i++)
                {
                    var triangle = mesh.get_Triangle(i);
                    var center = (triangle.get_Vertex(0) + triangle.get_Vertex(1) + triangle.get_Vertex(2)) / 3.0;
                    if (IsDownwardAt(face, center)) return true;
                }
            }
            return false;
        }

        private static bool IsDownwardAt(Face face, XYZ point)
        {
            using (var projection = face.Project(point))
            {
                if (projection == null) throw CannotInspect(face);
                var normal = face.ComputeNormal(projection.UVPoint);
                if (normal == null || double.IsNaN(normal.Z) || double.IsInfinity(normal.Z)) throw CannotInspect(face);
                return normal.Z < -SideNormalTolerance;
            }
        }

        private static InvalidOperationException CannotInspect(Face face)
        {
            return new InvalidOperationException("Не удалось определить направление неплоской поверхности (" + face.GetType().Name + "). " +
                "Создание остановлено, чтобы не потерять участок нижней оболочки. Исходная геометрия не изменена.");
        }
    }
}
