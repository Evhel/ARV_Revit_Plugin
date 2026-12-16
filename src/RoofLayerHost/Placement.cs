using System;
using Autodesk.Revit.DB;
namespace ARV.RoofLayerHost
{
    internal static class Placement
    {
        private const double Tolerance=1e-7;
        internal static XYZ Align(Document doc,FamilyInstance instance,XYZ expectedOrigin)
        {
            var transform=instance.GetTransform();
            // Coordinates of the copied geometry use the unrotated family axes.
            if(transform.BasisX.DistanceTo(XYZ.BasisX)>Tolerance||transform.BasisY.DistanceTo(XYZ.BasisY)>Tolerance||transform.BasisZ.DistanceTo(XYZ.BasisZ)>Tolerance)
                throw new InvalidOperationException("Неожиданный поворот или отражение новой основы. Размещение отменено.");
            var delta=expectedOrigin-transform.Origin;
            if(delta.GetLength()>Tolerance)
            {
                ElementTransformUtils.MoveElement(doc,instance.Id,delta);
                doc.Regenerate();
            }
            var placed=instance.GetTransform();
            if(placed.Origin.DistanceTo(expectedOrigin)>Tolerance||placed.BasisX.DistanceTo(XYZ.BasisX)>Tolerance||placed.BasisY.DistanceTo(XYZ.BasisY)>Tolerance||placed.BasisZ.DistanceTo(XYZ.BasisZ)>Tolerance)
                throw new InvalidOperationException("Revit не подтвердил совмещение точки и осей новой основы с исходным слоем.");
            return delta;
        }
    }
}
