using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using ARV.Common;
namespace ARV.LayerFlag
{
    internal static class MaterialCatalog
    {
        public const string Unassigned = "unassigned";
        public static string Key(Parameter p) { return p.IsShared ? "guid:" + p.GUID.ToString("D") : "id:" + p.Id.GetIdValue(); }
        public static string DefaultKey(Document doc)
        {
            return FlagDefaults.MaterialParameterKey;
        }
        private static IEnumerable<KeyValuePair<RevitLinkInstance,Document>> Documents(Document doc)
        {
            yield return new KeyValuePair<RevitLinkInstance,Document>(null, doc);

        }
        public static List<ParameterChoice> Parameters(Document doc)
        {
            var values = new Dictionary<string, ParameterChoice>();
            foreach (var scope in Documents(doc))
            foreach (var material in new FilteredElementCollector(scope.Value).OfClass(typeof(Material)).Cast<Material>())
                foreach (Parameter p in material.Parameters)
                {
                    if (p.StorageType == StorageType.None || (scope.Key != null && !p.IsShared && p.Id.GetIdValue() > 0)) continue;
                    string key = Key(p);
                    if (!values.ContainsKey(key)) values[key] = new ParameterChoice { Key = key, Name = p.Definition.Name };
                }
            if (!values.ContainsKey(FlagDefaults.MaterialParameterKey)) values[FlagDefaults.MaterialParameterKey] = new ParameterChoice { Key = FlagDefaults.MaterialParameterKey, Name = "ADSK_Материал наименование" };
            return new[] { new ParameterChoice { Key = "name", Name = "Имя материала" } }
                .Concat(values.Values.OrderBy(p => p.Name, Algorithms.NameComparer)).ToList();
        }
        public static List<MaterialChoice> Materials(Document doc, FlagSettings settings)
        {
            return new[] { new MaterialChoice { Key = Unassigned, Name = "(Материал не задан)" } }
                .Concat(Documents(doc).SelectMany(scope => new FilteredElementCollector(scope.Value).OfClass(typeof(Material)).Cast<Material>()
                    .Select(m => new MaterialChoice { Key = scope.Key == null ? m.UniqueId : FlagSource.LinkedKey(scope.Key.UniqueId, m.UniqueId), Name = m.Name + (scope.Key == null ? "" : " — " + scope.Key.Name) }))
                    .OrderBy(m => m.Name, Algorithms.NameComparer))
                .Select(m => { m.Excluded = settings.Excluded.Contains(m.Key); return m; }).ToList();
        }
        public static LayerRow Row(Document doc, Element host, CompoundStructureLayer layer, FlagSettings settings, string linkId = null)
        {
            var material = doc.GetElement(layer.MaterialId) as Material;
            if (material == null && layer.MaterialId == ElementId.InvalidElementId) material = host.Category?.Material;
            string key = material == null ? Unassigned : linkId == null ? material.UniqueId : FlagSource.LinkedKey(linkId, material.UniqueId);
            string name = settings.ParameterKey == "name" ? material?.Name ?? "-" : "-";
            if (!settings.Excluded.Contains(key) && settings.ParameterKey != "name" && material != null)
            {
                Parameter selected = null; Guid guid;
                if (settings.ParameterKey.StartsWith("guid:", StringComparison.Ordinal) && Guid.TryParse(settings.ParameterKey.Substring(5), out guid)) selected = material.get_Parameter(guid);
                else selected = material.Parameters.Cast<Parameter>().SingleOrDefault(p => Key(p) == settings.ParameterKey && (linkId == null || p.IsShared || p.Id.GetIdValue() < 0));
                string value = selected == null ? null : LayerOrder.SingleLine(RevitSupport.Text(selected));
                if (!string.IsNullOrWhiteSpace(value)) name = value;
            }
            return MakeRow(host, layer, key, name);
        }

        private static LayerRow MakeRow(Element host, CompoundStructureLayer layer, string key, string name)
        {
            return new LayerRow { MaterialKey = key, Name = LayerOrder.SingleLine(name), ThicknessMm = UnitUtils.ConvertFromInternalUnits(layer.Width, UnitTypeId.Millimeters), Source = host.Name + " [" + host.Id.GetIdValue() + "]" };
        }
    }
}
