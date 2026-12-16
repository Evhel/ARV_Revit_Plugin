using System;
using System.Globalization;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.ExtensibleStorage;
namespace WallStartSchedule
{
    internal sealed class RoughSettings
    {internal string Group="";internal double Reserve;internal string[] Types=new string[5];}
    internal static class RoughSettingsStore
    {
        private static readonly Guid Id=new Guid("ab95f3eb-d174-4679-b2ee-40a0fa922783");
        internal static RoughSettings Read(Document doc)
        {
            var schema=Schema.Lookup(Id);if(schema==null)return null;var entity=doc.ProjectInformation.GetEntity(schema);if(!entity.IsValid())return null;
            var settings=new RoughSettings{Group=entity.Get<string>(schema.GetField("Group"))};
            double value;if(double.TryParse(entity.Get<string>(schema.GetField("Reserve")),NumberStyles.Float,CultureInfo.InvariantCulture,out value)&&value>=0&&value<=100)settings.Reserve=value;
            for(int i=0;i<5;i++)settings.Types[i]=entity.Get<string>(schema.GetField("Type"+i));return settings;
        }
        internal static void Save(Document doc,RoughSettings settings)
        {
            using(var tx=new Transaction(doc,"ARV — сохранить ВО_Черновая отделка"))
            {
                tx.Start();var schema=Schema.Lookup(Id);
                if(schema==null){var b=new SchemaBuilder(Id);b.SetSchemaName("ARV_RoughFinishSettings_v1");b.SetReadAccessLevel(AccessLevel.Public);b.SetWriteAccessLevel(AccessLevel.Public);b.AddSimpleField("Group",typeof(string));b.AddSimpleField("Reserve",typeof(string));for(int i=0;i<5;i++)b.AddSimpleField("Type"+i,typeof(string));schema=b.Finish();}
                var entity=new Entity(schema);entity.Set(schema.GetField("Group"),settings.Group??"");entity.Set(schema.GetField("Reserve"),settings.Reserve.ToString("R",CultureInfo.InvariantCulture));
                for(int i=0;i<5;i++)entity.Set(schema.GetField("Type"+i),settings.Types[i]??"");doc.ProjectInformation.SetEntity(entity);ARV.Common.RevitSupport.Commit(tx);
            }
        }
    }
}