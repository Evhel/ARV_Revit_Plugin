using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;

namespace ARV.RoofLayerHost
{
    internal static class LayerBottomFace
    {
        internal static PlanarFace Find(IEnumerable<PlanarFace> faces, double thickness)
        {
            var planes = faces.ToList();
            // Mitred side walls can also point down. The real bottom cap has an
            // opposite parallel top cap exactly one layer thickness away.
            var bottoms = planes.Where(bottom => bottom.FaceNormal.Z < -1e-8 &&
                planes.Any(top => top.FaceNormal.DotProduct(bottom.FaceNormal) < -1 + 1e-9 &&
                    Math.Abs((bottom.Origin - top.Origin).DotProduct(bottom.FaceNormal) - thickness) <= 0.01 / 304.8)).ToList();
            if (bottoms.Count != 1)
                throw new InvalidOperationException("Не удалось однозначно определить нижнюю поверхность для окраски. Семейство не создано.");
            return bottoms[0];
        }
    }
}
