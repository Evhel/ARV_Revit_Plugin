using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.ExtensibleStorage;
namespace ARV.LayerFlag
{
    internal static class SettingsStore
    {
        private static readonly Guid SchemaId = new Guid("4f1cbd31-4c3e-4da4-adc5-a274ee3cdd12");
        private static readonly Guid Version2Id = new Guid("CB46C9F5-CCDD-434F-B483-C2A477B661D2");
        private static readonly Guid LegacySchemaId = new Guid("CD3318B4-D79A-43A5-AF02-99DDE9751649");
        private static readonly Guid NewerSchemaId = new Guid("975c6e43-781a-42cf-a4dc-56d00ad90fe9");
        private static Schema GetSchema()
        {
            var schema = Schema.Lookup(SchemaId);
            if (schema != null) return schema;
            var builder = new SchemaBuilder(SchemaId);
            builder.SetSchemaName("ARV_LayerFlag_Settings_v4");
            builder.SetReadAccessLevel(AccessLevel.Public); builder.SetWriteAccessLevel(AccessLevel.Public);
            builder.AddSimpleField("ParameterKey", typeof(string)); builder.AddArrayField("ExcludedMaterials", typeof(string));
            builder.AddSimpleField("CompactText", typeof(bool));
            return builder.Finish();
        }
        private static DataStorage Find(Document doc, Schema schema)
        {
            if (schema == null) return null;
            var stores = new FilteredElementCollector(doc).OfClass(typeof(DataStorage)).Cast<DataStorage>().Where(d => d.GetEntity(schema).IsValid()).ToList();
            if (stores.Count > 1) throw new InvalidOperationException("В проекте несколько записей настроек флажка. Устраните дубли настроек перед продолжением.");
            return stores.FirstOrDefault();
        }
        public static FlagSettings Read(Document doc)
        {
            var schema = GetSchema(); var storage = Find(doc, schema); bool current = storage != null;
            if (storage == null) { schema = Schema.Lookup(Version2Id); storage = Find(doc, schema); }
            if (storage == null) { schema = Schema.Lookup(NewerSchemaId); storage = Find(doc, schema); }
            bool legacy = storage == null;
            if (legacy) { schema = Schema.Lookup(LegacySchemaId); storage = Find(doc, schema); }
            if (storage == null) return new FlagSettings { ParameterKey = MaterialCatalog.DefaultKey(doc) };
            var entity = storage.GetEntity(schema);
            string key = entity.Get<string>(schema.GetField("ParameterKey"));
            // Старое значение по умолчанию переносится на ADSK. После сохранения v2 явный выбор имени материала сохраняется.
            if (legacy && key == "name") key = MaterialCatalog.DefaultKey(doc);
            return new FlagSettings { CompactText = current && entity.Get<bool>(schema.GetField("CompactText")), ParameterKey = key, Excluded = new HashSet<string>(entity.Get<IList<string>>(schema.GetField("ExcludedMaterials")), StringComparer.Ordinal) };
        }
        public static void Write(Document doc, FlagSettings settings)
        {
            var schema = GetSchema(); var legacy = Schema.Lookup(LegacySchemaId); var newer = Schema.Lookup(NewerSchemaId); var v2 = Schema.Lookup(Version2Id);
            var storage = Find(doc, schema) ?? Find(doc, v2) ?? Find(doc, newer) ?? Find(doc, legacy) ?? DataStorage.Create(doc);
            var entity = new Entity(schema); entity.Set(schema.GetField("ParameterKey"), settings.ParameterKey);
            entity.Set<IList<string>>(schema.GetField("ExcludedMaterials"), settings.Excluded.OrderBy(s => s, StringComparer.Ordinal).ToList());
            entity.Set(schema.GetField("CompactText"), settings.CompactText);
            storage.SetEntity(entity);
            if (v2 != null) storage.DeleteEntity(v2);
            if (legacy != null) storage.DeleteEntity(legacy);
            if (newer != null) storage.DeleteEntity(newer);
        }
    }
}
