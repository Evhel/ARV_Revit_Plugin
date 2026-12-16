using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
namespace ARV.LayerFlag
{
    internal sealed class SelectionFrame
    {
        public string Key { get; private set; }
        public XYZ[] Corners { get; private set; }
        private SelectionFrame(string key, XYZ[] corners) { Key=key; Corners=corners; }
        public static SelectionFrame Create(FlagSource source, View view)
        {
            var box=source.Element.get_BoundingBox(null); if (box==null) return null;
            var transform=source.Transform.Multiply(box.Transform); var points=new List<XYZ>();
            foreach(double x in new[]{box.Min.X,box.Max.X}) foreach(double y in new[]{box.Min.Y,box.Max.Y}) foreach(double z in new[]{box.Min.Z,box.Max.Z}) points.Add(transform.OfPoint(new XYZ(x,y,z)));
            double minX=points.Min(p=>(p-view.Origin).DotProduct(view.RightDirection)), maxX=points.Max(p=>(p-view.Origin).DotProduct(view.RightDirection));
            double minY=points.Min(p=>(p-view.Origin).DotProduct(view.UpDirection)), maxY=points.Max(p=>(p-view.Origin).DotProduct(view.UpDirection));
            // Рамка охватывает весь элемент, включая все слои. Это временная
            // графика в плоскости вида, она не создаёт линии в документе.
            var origin=view.Origin+view.ViewDirection*UnitUtils.ConvertToInternalUnits(0.1,UnitTypeId.Millimeters);
            return new SelectionFrame(source.Key,new[]{origin+view.RightDirection*minX+view.UpDirection*minY,origin+view.RightDirection*maxX+view.UpDirection*minY,origin+view.RightDirection*maxX+view.UpDirection*maxY,origin+view.RightDirection*minX+view.UpDirection*maxY});
        }
    }
}
