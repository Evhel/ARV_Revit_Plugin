using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.ExtensibleStorage;
namespace ARV.LayerFlag
{
    internal sealed class FlagBinding
    {
        public IList<string> SourceIds;
        public XYZ LocalAnchor;
    }
    internal static class FlagBindings
    {
        private static readonly Guid SchemaId = new Guid("d50d5031-0244-4af7-a42a-72820740de06");
        private static Schema Schema(bool create)
        {
            var schema = Autodesk.Revit.DB.ExtensibleStorage.Schema.Lookup(SchemaId);
            if (schema != null || !create) return schema;
            var builder = new SchemaBuilder(SchemaId);
            builder.SetSchemaName("ARV_LayerFlag_Sources_v1");
            builder.SetReadAccessLevel(AccessLevel.Public); builder.SetWriteAccessLevel(AccessLevel.Public);
            builder.AddArrayField("Sources", typeof(string)); builder.AddSimpleField("LocalAnchor", typeof(string));
            return builder.Finish();
        }
        public static bool Has(FamilyInstance flag)
        {
            var schema = Schema(false); return schema != null && flag.GetEntity(schema).IsValid();
        }
        public static FlagBinding Read(FamilyInstance flag)
        {
            var schema = Schema(false); if (schema == null) return null;
            var entity = flag.GetEntity(schema); if (!entity.IsValid()) return null;
            var values = (entity.Get<string>(schema.GetField("LocalAnchor")) ?? "").Split(';');
            var sources = entity.Get<IList<string>>(schema.GetField("Sources"));
            double x,y,z;
            if (sources.Count == 0 || values.Length != 3 || !Number(values[0],out x) || !Number(values[1],out y) || !Number(values[2],out z))
                throw new InvalidOperationException("Повреждена связь флажка с исходными элементами.");
            return new FlagBinding { SourceIds=sources, LocalAnchor=new XYZ(x,y,z) };
        }
        private static bool Number(string value,out double number) => double.TryParse(value,NumberStyles.Float,CultureInfo.InvariantCulture,out number) && !double.IsNaN(number) && !double.IsInfinity(number);
        public static List<FlagSource> Sources(Document doc,FlagBinding binding)
        {
            return binding.SourceIds.Select(id => FlagSource.Resolve(doc, id)).ToList();
        }
        public static XYZ Anchor(FamilyInstance flag,FlagBinding binding) => flag.GetTransform().OfPoint(binding.LocalAnchor);
        public static void Write(FamilyInstance flag,IEnumerable<Element> sources,XYZ anchor)
        {
            WriteKeys(flag, sources.Select(e => e.UniqueId), anchor);
        }
        public static void Write(FamilyInstance flag,IEnumerable<FlagSource> sources,XYZ anchor)
        {
            WriteKeys(flag, sources.Select(s => s.Key), anchor);
        }
        private static void WriteKeys(FamilyInstance flag,IEnumerable<string> keys,XYZ anchor)
        {
            var schema = Schema(true); var entity = new Entity(schema);
            entity.Set<IList<string>>(schema.GetField("Sources"),keys.Distinct(StringComparer.Ordinal).ToList());
            var local = flag.GetTransform().Inverse.OfPoint(anchor);
            string value = string.Join(";",new[]{local.X,local.Y,local.Z}.Select(n=>n.ToString("R",CultureInfo.InvariantCulture)));
            entity.Set(schema.GetField("LocalAnchor"),value); flag.SetEntity(entity);
        }
    }
}
