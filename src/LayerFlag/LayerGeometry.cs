using ARV.Common;
using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
namespace ARV.LayerFlag
{
    internal static class LayerGeometry
    {
        internal static readonly double Tolerance = UnitUtils.ConvertToInternalUnits(0.5, UnitTypeId.Millimeters);
        internal static bool Supported(Element e) => e is Wall || e is Floor || e is Ceiling || e is RoofBase;
        // Состав не зависит от успешного пересечения или чтения поверхностей.
        public static List<LayerRow> Composition(Document doc, Element element, FlagSettings settings, double elevation, string linkId = null)
        {
            var type = doc.GetElement(element.GetTypeId()) as HostObjAttributes;
            if (type == null) throw new InvalidOperationException(element.Id + ": нет типа со слоистой конструкцией.");
            using (var structure = type.GetCompoundStructure())
            {
                if (structure == null || structure.LayerCount == 0) throw new InvalidOperationException(element.Id + ": в типе не задан состав слоёв.");
                CompoundStructure local = null;
                try
                {
                    var wall = element as Wall;
                    if (wall != null && structure.IsVerticallyCompound)
                    {
                        try { local = WallSection(doc, wall, structure, elevation); }
                        catch (Autodesk.Revit.Exceptions.RegenerationFailedException) { throw; }
                        catch (InvalidOperationException) { /* При недоступном местном составе читаем исходный тип. */ }
                        catch (Autodesk.Revit.Exceptions.InvalidOperationException) { }
                        catch (Autodesk.Revit.Exceptions.ArgumentException) { }
                    }
                    var layers = (local ?? structure).GetLayers();
                    var rows = layers.Select(l => MaterialCatalog.Row(doc, element, l, settings, linkId)).ToList();
                    int variable = structure.VariableLayerIndex;
                    if (wall == null && variable >= 0 && variable < rows.Count)
                    {
                        rows[variable].NominalVariableThickness = true;
                        VariableRange range = null;
                        try { range = VariableThickness((HostObject)element, structure, element.Name + " [" + element.Id.GetIdValue() + "]"); }
                        catch (Autodesk.Revit.Exceptions.RegenerationFailedException) { throw; }
                        catch (InvalidOperationException) { /* Геометрия нужна только для диапазона, а не для создания. */ }
                        catch (Autodesk.Revit.Exceptions.ArgumentException) { /* Нет пригодных поверхностей — показываем толщину типа. */ }
                        catch (Autodesk.Revit.Exceptions.InvalidOperationException) { /* Диапазон недоступен. */ }
                        if (range != null)
                        {
                            rows[variable].ThicknessMm = UnitUtils.ConvertFromInternalUnits(range.Minimum, UnitTypeId.Millimeters);
                            rows[variable].MaximumThicknessMm = UnitUtils.ConvertFromInternalUnits(range.Maximum, UnitTypeId.Millimeters);
                            rows[variable].NominalVariableThickness = false;
                        }
                    }
                    return rows;
                }
                finally { local?.Dispose(); }
            }
        }
        public static bool TryInterval(Element element, XYZ start, XYZ end, out SliceInterval interval)
        {
            interval = default(SliceInterval);
            try
            {
                using (var options = new Options { DetailLevel = ViewDetailLevel.Fine, IncludeNonVisibleObjects = false })
                using (var geometry = element.get_Geometry(options))
                {
                    if (geometry == null) return false;
                    interval = ReadInterval(geometry, start, end, element.Id.ToString()); return true;
                }
            }
            catch (Autodesk.Revit.Exceptions.RegenerationFailedException) { throw; }
            catch (InvalidOperationException) { return false; }
            catch (Autodesk.Revit.Exceptions.ArgumentException) { return false; }
            catch (Autodesk.Revit.Exceptions.InvalidOperationException) { return false; }
        }
        private static CompoundStructure WallSection(Document doc, Wall wall, CompoundStructure cs, double elevation)
        {
            var level = doc.GetElement(wall.LevelId) as Level;
            if (level == null) throw new InvalidOperationException(wall.Id + ": не найден базовый уровень стены для чтения состава на выбранной отметке.");
            double baseZ = level.ProjectElevation + (wall.get_Parameter(BuiltInParameter.WALL_BASE_OFFSET)?.AsDouble() ?? 0);
            var topId = wall.get_Parameter(BuiltInParameter.WALL_HEIGHT_TYPE)?.AsElementId();
            var topLevel = topId != null ? doc.GetElement(topId) as Level : null;
            double height = topLevel != null
                ? topLevel.ProjectElevation + (wall.get_Parameter(BuiltInParameter.WALL_TOP_OFFSET)?.AsDouble() ?? 0) - baseZ
                : wall.get_Parameter(BuiltInParameter.WALL_USER_HEIGHT_PARAM)?.AsDouble() ?? 0;
            if (double.IsNaN(height) || double.IsInfinity(height) || height <= Tolerance)
                throw new InvalidOperationException(wall.Id + ": не удалось определить высоту стены для чтения состава.");
            // GetSimpleCompoundStructure сам масштабирует сетку образца под высоту экземпляра.
            // ProjectElevation не зависит от выбранной пользователем базы отметок уровня.
            var section = cs.GetSimpleCompoundStructure(height, Math.Max(0, Math.Min(height, elevation - baseZ)));
            if (section == null) throw new InvalidOperationException(wall.Id + ": Revit не вернул состав стены на выбранной отметке.");
            return section;
        }
        private sealed class VariableRange
        {
            public double Minimum, Maximum;
        }
        private static List<XYZ> FaceVertices(HostObject host, IList<Reference> references, string label)
        {
            var vertices = new List<XYZ>();
            foreach (var reference in references)
            {
                var face = host.GetGeometryObjectFromReference(reference) as Face;
                if (face == null) throw new InvalidOperationException(label + ": не удалось прочитать поверхность переменного слоя.");
                // Revit может возвращать плоские/уклонообразующие участки кровли
                // как HermiteFace. Тип класса не определяет пригодность поверхности.
                using (var mesh = face.Triangulate(1.0)) vertices.AddRange(mesh.Vertices);
            }
            if (vertices.Count < 3) throw new InvalidOperationException(label + ": недостаточно геометрии для диапазона толщины.");
            return vertices;
        }
        private static bool Plane(IList<XYZ> vertices, out XYZ normal)
        {
            normal = null; var origin = vertices[0];
            for (int i = 1; i < vertices.Count && normal == null; i++)
                for (int j = i + 1; j < vertices.Count; j++)
                {
                    var cross = (vertices[i] - origin).CrossProduct(vertices[j] - origin);
                    if (cross.GetLength() > 1e-10) { normal = cross.Normalize(); break; }
                }
            if (normal == null || Math.Abs(normal.Z) < 1e-8) return false;
            if (normal.Z < 0) normal = normal * -1;
            var n = normal;
            return vertices.All(p => Math.Abs((p - origin).DotProduct(n)) <= Tolerance / 10);
        }
        private static VariableRange VariableThickness(HostObject host, CompoundStructure cs, string label)
        {
            var layers = cs.GetLayers();
            if (cs.VariableLayerIndex >= layers.Count) throw new InvalidOperationException(label + ": неверный индекс переменного слоя.");
            var top = FaceVertices(host, HostObjectUtils.GetTopFaces(host), label);
            var bottom = FaceVertices(host, HostObjectUtils.GetBottomFaces(host), label);
            XYZ normal;
            bool fromBottom = Plane(bottom, out normal);
            if (!fromBottom && !Plane(top, out normal))
                throw new InvalidOperationException(label + ": для диапазона переменного слоя нужна общая опорная плоскость сверху или снизу; обе стороны искривлены.");
            var origin = (fromBottom ? bottom : top)[0];
            var away = normal * (fromBottom ? 1 : -1);
            var distances = (fromBottom ? top : bottom).Select(p => (p - origin).DotProduct(away)).ToList();
            double minimum = distances.Min(), maximum = distances.Max();
            double fixedThickness = layers.Where((l, i) => i != cs.VariableLayerIndex).Sum(l => l.Width);
            minimum -= fixedThickness; maximum -= fixedThickness;
            if (double.IsInfinity(minimum) || double.IsInfinity(maximum) || double.IsNaN(minimum) || double.IsNaN(maximum) || minimum < -Tolerance || maximum < -Tolerance)
                throw new InvalidOperationException(label + ": геометрия не позволяет получить неотрицательную толщину переменного слоя с сохранением остальных слоёв.");
            return new VariableRange { Minimum = Math.Max(0, minimum), Maximum = Math.Max(0, maximum) };
        }
        private static SliceInterval ReadInterval(GeometryElement geometry, XYZ start, XYZ end, string label)
        {
            XYZ direction = (end - start).Normalize();
            var intervals = new List<SliceInterval>();
            using (var line = Line.CreateBound(start, end)) Intersections(geometry, line, start, direction, intervals);
            var merged = LayerOrder.Merge(intervals, Tolerance / 10);
            if (merged.Count != 1) throw new InvalidOperationException(label + ": в выбранном месте не удалось получить цельное сечение элемента. Разместите флажок напротив участка без проёмов и разрывов, где присутствуют все выбранные элементы.");
            var interval = merged[0];
            if (interval.Start < Tolerance || interval.End > start.DistanceTo(end) - Tolerance)
                throw new InvalidOperationException(label + ": не удалось получить полное сечение элемента в выбранном месте.");
            return interval;
        }
        private static void Intersections(GeometryElement geometry, Line line, XYZ origin, XYZ direction, List<SliceInterval> intervals)
        {
            foreach (var item in geometry)
            {
                var solid = item as Solid;
                if (solid != null && solid.Faces.Size > 0 && solid.Volume > 1e-12)
                {
                    using (var options = new SolidCurveIntersectionOptions())
                    using (var intersection = solid.IntersectWithCurve(line, options))
                        for (int i = 0; i < intersection.SegmentCount; i++)
                            using (var segment = intersection.GetCurveSegment(i))
                                intervals.Add(new SliceInterval((segment.GetEndPoint(0) - origin).DotProduct(direction), (segment.GetEndPoint(1) - origin).DotProduct(direction)));
                }
                var instance = item as GeometryInstance;
                if (instance != null)
                    using (var nested = instance.GetInstanceGeometry()) Intersections(nested, line, origin, direction, intervals);
            }
        }
    }
}
