using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;

namespace ARV.Productivity
{
    // Port of the supplied Dynamo chain: Element.Solids -> Flatten -> remove nulls
    // -> Solid.ByUnion -> FamilyType.ByGeometry -> FamilyInstance.ByPoint.
    // All geometry remains in Revit's internal feet: no DesignScript/SAT unit scaling.
    internal sealed class WaterproofingUnion : IDisposable
    {
        internal Solid Body;
        internal XYZ Origin;
        internal int SolidCount;
        public void Dispose() { Body?.Dispose(); }

        internal static bool CanSelect(Element element) => element != null && !(element is ElementType) &&
            !element.ViewSpecific && element.Category != null && element.Category.CategoryType == CategoryType.Model &&
            !(element is RevitLinkInstance) && !(element is ImportInstance);

        internal static WaterproofingUnion Build(IList<Element> elements, IList<string> warnings)
        {
            var sources = new List<Solid>();
            Solid joined = null;
            try
            {
                foreach (var element in elements.GroupBy(e => e.Id).Select(g => g.First()))
                {
                    int before = sources.Count;
                    // Read full, joined model geometry, not a crop/section-box representation.
                    using (var options = new Options { DetailLevel = ViewDetailLevel.Fine, IncludeNonVisibleObjects = false })
                        Collect(element.get_Geometry(options), Transform.Identity, sources);
                    if (sources.Count == before) warnings.Add("Элемент " + element.Id + ": нет объёмных тел, пропущен.");
                }
                if (sources.Count == 0) throw new InvalidOperationException("В выбранных элементах нет объёмных тел.");
                double x = double.PositiveInfinity, y = x, z = x;
                foreach (var source in sources)
                    using (var box = source.GetBoundingBox())
                        for (int mask = 0; mask < 8; mask++)
                        {
                            var point = box.Transform.OfPoint(new XYZ((mask & 1) == 0 ? box.Min.X : box.Max.X,
                                (mask & 2) == 0 ? box.Min.Y : box.Max.Y, (mask & 4) == 0 ? box.Min.Z : box.Max.Z));
                            x = Math.Min(x, point.X); y = Math.Min(y, point.Y); z = Math.Min(z, point.Z);
                        }
                var origin = new XYZ(x, y, z);
                var move = Transform.CreateTranslation(-origin);
                int index = 0;
                foreach (var source in sources)
                    using (var local = SolidUtils.CreateTransformed(source, move))
                    {
                        index++;
                        if (joined == null) joined = SolidUtils.CreateTransformed(local, Transform.Identity);
                        else
                        {
                            var next = Unite(joined, local, "Объединение исходных тел: " + index + " из " + sources.Count + ".");
                            joined.Dispose();
                            joined = next;
                        }
                    }
                var result = new WaterproofingUnion { Body = joined, Origin = origin, SolidCount = sources.Count };
                joined = null;
                return result;
            }
            finally
            {
                joined?.Dispose();
                foreach (var source in sources) source.Dispose();
            }
        }

        // Revit's InvalidOperationException is not System.InvalidOperationException.
        // Preserve the native cause, but add the stage before it reaches the export dialog.
        internal static Solid Unite(Solid first, Solid second, string stage)
        {
            try { return BooleanOperationsUtils.ExecuteBooleanOperation(first, second, BooleanOperationsType.Union); }
            catch (Autodesk.Revit.Exceptions.InvalidOperationException ex)
            { throw new InvalidOperationException(stage + "\n\n" + ex.Message, ex); }
            catch (InvalidOperationException ex)
            { throw new InvalidOperationException(stage + "\n\n" + ex.Message, ex); }
        }

        internal static void Collect(GeometryElement geometry, Transform transform, IList<Solid> solids, bool includeSheets = false)
        {
            if (geometry == null) return;
            foreach (var item in geometry)
            {
                var instance = item as GeometryInstance;
                if (instance != null)
                    Collect(instance.GetSymbolGeometry(), transform.Multiply(instance.Transform), solids, includeSheets);
                var solid = item as Solid;
                if (solid != null && ((includeSheets && solid.Faces.Size > 0) || solid.Volume > 1e-9))
                    solids.Add(SolidUtils.CreateTransformed(solid, transform));
            }
        }
    }
}
