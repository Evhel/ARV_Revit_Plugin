using System;
using Autodesk.Revit.DB;

namespace ARV.Productivity
{
    internal static class WaterproofingSurfaceCopy
    {
        // Revit 2022/2024 expose the native NURBS data for Ruled/Hermite surfaces.
        // Copy degrees, knots, weights and orientation verbatim, not a sampled mesh.
        internal static BRepBuilderSurfaceGeometry Create(Face face)
        {
            using (var surface = face.GetSurface())
            {
                if (face is PlanarFace) return BRepBuilderSurfaceGeometry.Create(surface, null);
                using (var data = ExportUtils.GetNurbsSurfaceDataForSurface(surface))
                {
                    if (!data.IsValid()) throw new InvalidOperationException("Revit не выдал корректную NURBS-поверхность нижнего ската.");
                    if (data.IsRational)
                        return BRepBuilderSurfaceGeometry.CreateNURBSSurface(data.DegreeU, data.DegreeV,
                            data.GetKnotsU(), data.GetKnotsV(), data.GetControlPoints(), data.GetWeights(), data.ReverseOrientation, null);
                    return BRepBuilderSurfaceGeometry.CreateNURBSSurface(data.DegreeU, data.DegreeV,
                        data.GetKnotsU(), data.GetKnotsV(), data.GetControlPoints(), data.ReverseOrientation, null);
                }
            }
        }

    }
}
