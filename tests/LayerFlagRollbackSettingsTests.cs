using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.ExtensibleStorage;
using ARV.LayerFlag;
internal static class LayerFlagRollbackSettingsTests
{
    public static void Run(Action<bool,string> check)
    {
        var id=new Guid("975c6e43-781a-42cf-a4dc-56d00ad90fe9");var schema=Schema.Lookup(id);
        if(schema==null){var builder=new SchemaBuilder(id);builder.SetSchemaName("ARV_LayerFlag_Settings_v3");builder.SetReadAccessLevel(AccessLevel.Public);builder.SetWriteAccessLevel(AccessLevel.Public);builder.AddSimpleField("ParameterKey",typeof(string));builder.AddArrayField("ExcludedMaterials",typeof(string));builder.AddSimpleField("Layout",typeof(string));schema=builder.Finish();}
        var doc=new Document();var store=DataStorage.Create(doc);var entity=new Entity(schema);
        entity.Set(schema.GetField("ParameterKey"),"name");entity.Set<IList<string>>(schema.GetField("ExcludedMaterials"),new List<string>{"material-1","material-2"});entity.Set(schema.GetField("Layout"),"wrap;80;old-text-type");store.SetEntity(entity);
        var settings=SettingsStore.Read(doc);
        check(settings.ParameterKey=="name" && settings.Excluded.SetEquals(new[]{"material-1","material-2"}),"rollback reads material parameter and exclusions from later v3 settings without requiring new layout");
        check(!settings.CompactText,"old settings migrate to the normal format");
        settings.CompactText=true;settings.Excluded.Remove("material-2");SettingsStore.Write(doc,settings);
        var reloaded=SettingsStore.Read(doc);
        check(reloaded.ParameterKey=="name" && reloaded.Excluded.SetEquals(new[]{"material-1"}),"saving restored settings preserves edits after rollback");
        check(!store.GetEntity(schema).IsValid() && doc.Elements.Values.OfType<DataStorage>().Count()==1,"rollback reuses settings storage and removes obsolete v3 entity instead of leaving conflicting settings");
        check(reloaded.CompactText,"compact placement option persists with material settings");
        reloaded.CompactText=false;SettingsStore.Write(doc,reloaded);
        check(!SettingsStore.Read(doc).CompactText,"switching back to normal persists without changing existing flags");
        var empty=SettingsStore.Read(new Document());
        check(empty.ParameterKey==FlagDefaults.MaterialParameterKey && empty.Excluded.Count==0,"new project retains ADSK GUID defaults without creating fictitious exclusions");
    }
}
