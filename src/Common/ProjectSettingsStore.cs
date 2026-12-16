using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.ExtensibleStorage;
namespace ARV.Common
{
    internal static class ProjectSettingsStore
    {
        private static readonly Guid Id=new Guid("3510cb63-9a52-4676-b9be-e4f8a7a0612f");
        internal static Dictionary<string,string> Read(Document doc,string tool)
        {
            var schema=Schema.Lookup(Id);if(schema==null)return new Dictionary<string,string>();
            var entity=doc.ProjectInformation.GetEntity(schema);if(!entity.IsValid())return new Dictionary<string,string>();
            string prefix=tool+"/";
            return entity.Get<IDictionary<string,string>>(schema.GetField("Values")).Where(p=>p.Key.StartsWith(prefix,StringComparison.Ordinal)).ToDictionary(p=>p.Key.Substring(prefix.Length),p=>p.Value);
        }
        internal static void Save(Document doc,string tool,IDictionary<string,string> values)
        {
            using(var tx=new Transaction(doc,"ARV — сохранить настройки "+tool))
            {
                tx.Start();var schema=Schema.Lookup(Id);
                if(schema==null){var builder=new SchemaBuilder(Id);builder.SetSchemaName("ARV_ProjectToolSettings_v1");builder.SetReadAccessLevel(AccessLevel.Public);builder.SetWriteAccessLevel(AccessLevel.Public);builder.AddMapField("Values",typeof(string),typeof(string));schema=builder.Finish();}
                var old=doc.ProjectInformation.GetEntity(schema);var field=schema.GetField("Values");
                var all=old.IsValid()?new Dictionary<string,string>(old.Get<IDictionary<string,string>>(field)):new Dictionary<string,string>();
                string prefix=tool+"/";foreach(var key in all.Keys.Where(k=>k.StartsWith(prefix,StringComparison.Ordinal)).ToList())all.Remove(key);
                foreach(var pair in values)all[prefix+pair.Key]=pair.Value??"";
                var entity=new Entity(schema);entity.Set<IDictionary<string,string>>(field,all);doc.ProjectInformation.SetEntity(entity);RevitSupport.Commit(tx);
            }
        }
        internal static double Number(IDictionary<string,string> values,string key,double fallback,double min,double max)
        {string text;double value;return values.TryGetValue(key,out text)&&double.TryParse(text,NumberStyles.Float,CultureInfo.InvariantCulture,out value)&&!double.IsNaN(value)&&!double.IsInfinity(value)&&value>=min&&value<=max?value:fallback;}
        internal static string Text(IDictionary<string,string> values,string key,string fallback="")
        {string value;return values.TryGetValue(key,out value)?value:fallback;}
        internal static string Format(double value)=>value.ToString("R",CultureInfo.InvariantCulture);
    }
}
