using System;
using Autodesk.Revit.DB;
namespace ARV.LayerFlag
{
    internal static class FlagCutVisibility
    {
        internal static bool IsCut(Element element,View view)
        {
            try
            {
                var geometry=element.get_Geometry(new Options{DetailLevel=ViewDetailLevel.Fine,IncludeNonVisibleObjects=false});
                if(geometry==null)return false;
                using(var plane=Plane.CreateByNormalAndOrigin(view.ViewDirection,view.Origin))return Intersects(geometry,plane);
            }
            catch(Autodesk.Revit.Exceptions.RegenerationFailedException){throw;}
            catch(Autodesk.Revit.Exceptions.InvalidOperationException){return false;}
            catch(Autodesk.Revit.Exceptions.ArgumentException){return false;}
        }
        private static bool Intersects(GeometryElement geometry,Plane plane)
        {
            foreach(var item in geometry)
            {
                if(item is GeometryInstance instance){using(var nested=instance.GetInstanceGeometry())if(nested!=null&&Intersects(nested,plane))return true;}
                else if(item is Solid solid&&solid.Volume>1e-9)
                {
                    double minimum=double.PositiveInfinity,maximum=double.NegativeInfinity;
                    foreach(Face face in solid.Faces)foreach(var p in face.Triangulate().Vertices)
                    {double distance=(p-plane.Origin).DotProduct(plane.Normal);minimum=Math.Min(minimum,distance);maximum=Math.Max(maximum,distance);}
                    // Tangency and projection behind the section plane are not a cut.
                    if(minimum>=-LayerGeometry.Tolerance||maximum<=LayerGeometry.Tolerance)continue;
                    try
                    {
                        using(var half=BooleanOperationsUtils.CutWithHalfSpace(solid,plane))
                        {double tolerance=Math.Max(1e-9,solid.Volume*1e-8);if(half!=null&&half.Volume>tolerance&&solid.Volume-half.Volume>tolerance)return true;}
                    }
                    catch(Autodesk.Revit.Exceptions.InvalidOperationException){/* Cannot confirm a cut: exclude the element. */}
                }
            }
            return false;
        }
    }
}
