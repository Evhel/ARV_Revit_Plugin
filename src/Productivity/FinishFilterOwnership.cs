#if REVIT2024
using ArvId = System.Int64;
#else
using ArvId = System.Int32;
#endif
using ARV.Common;
using System;
using System.Linq;
using System.Text.RegularExpressions;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.ExtensibleStorage;
namespace ARV.Productivity
{
    internal static class FinishFilterOwnership
    {
        private static readonly Guid Id=new Guid("5b9839b5-ab3b-4c95-8ad8-fbe0f8aa9846");
        internal static void Mark(Element element,string purpose)
        {
            var schema=Schema.Lookup(Id);
            if(schema==null){var builder=new SchemaBuilder(Id);builder.SetSchemaName("ARV_FinishFilterOwner_v1");builder.SetReadAccessLevel(AccessLevel.Public);builder.SetWriteAccessLevel(AccessLevel.Public);builder.AddSimpleField("Purpose",typeof(string));schema=builder.Finish();}
            var entity=new Entity(schema);entity.Set(schema.GetField("Purpose"),purpose);element.SetEntity(entity);
        }
        internal static bool HasPurpose(Element element,string purpose)
        {var schema=Schema.Lookup(Id);if(schema==null)return false;var entity=element.GetEntity(schema);return entity.IsValid()&&entity.Get<string>(schema.GetField("Purpose"))==purpose;}
        internal static bool LegacyName(string name)=>Regex.IsMatch(name??"",@"^_ARV_finish_[0-9]+_.+_[A-F0-9]{12}( \([0-9]+\))?$");
        internal static bool IsRebarHostCheck(ParameterFilterElement filter)
        {
            if(HasPurpose(filter,"rebar-host"))return true;
            // Older releases have no ownership marker. Require name, categories and a native rule.
            if(!filter.Name.StartsWith("_ARV_rh_Вид ",StringComparison.Ordinal))return false;
            bool host=filter.Name.EndsWith("_Основа",StringComparison.Ordinal);
            if(!host&&!filter.Name.EndsWith("_Арм",StringComparison.Ordinal))return false;
            var allowed=host?new[]{BuiltInCategory.OST_StructuralFraming,BuiltInCategory.OST_StructuralColumns,BuiltInCategory.OST_Floors,BuiltInCategory.OST_Walls,BuiltInCategory.OST_StructuralFoundation}:new[]{BuiltInCategory.OST_AreaRein,BuiltInCategory.OST_PathRein,BuiltInCategory.OST_Rebar};
            var categories=filter.GetCategories();
            return categories.Count>0&&categories.All(id=>allowed.Any(c=>(int)c==id.GetIdValue()))&&ContainsRuleParameter(filter.GetElementFilter(),ARV.Common.ElementIds.Create(host?BuiltInParameter.ALL_MODEL_MARK:BuiltInParameter.REBAR_ELEM_HOST_MARK));
        }
        private static bool ContainsRuleParameter(Autodesk.Revit.DB.ElementFilter filter,ElementId parameter)
        {
            if(filter is ElementParameterFilter rules)return rules.GetRules().Any(r=>r.GetRuleParameter().Equals(parameter));
            if(filter is LogicalAndFilter and)return and.GetFilters().Any(f=>ContainsRuleParameter(f,parameter));
            if(filter is LogicalOrFilter or)return or.GetFilters().Any(f=>ContainsRuleParameter(f,parameter));
            return false;
        }
        internal static bool IsFinishCheck(ParameterFilterElement filter)
        {
            if(HasPurpose(filter,"finish-values"))return true;
            if(!LegacyName(filter.Name))return false;
            var categories=filter.GetCategories();var allowed=new ArvId[]{(int)BuiltInCategory.OST_Walls,(int)BuiltInCategory.OST_Floors,(int)BuiltInCategory.OST_Ceilings};
            return categories.Count>0&&categories.All(id=>allowed.Contains(id.GetIdValue()))&&OnlyGrouping(filter.Document,filter.GetElementFilter());
        }
        private static bool OnlyGrouping(Document doc,Autodesk.Revit.DB.ElementFilter filter)
        {
            if(filter is ElementParameterFilter parameters){var rules=parameters.GetRules();return rules.Count>0&&rules.All(r=>(doc.GetElement(r.GetRuleParameter()) as ParameterElement)?.Name=="ADSK_Группирование");}
            if(filter is LogicalAndFilter and)return and.GetFilters().Count>0&&and.GetFilters().All(f=>OnlyGrouping(doc,f));
            if(filter is LogicalOrFilter or)return or.GetFilters().Count>0&&or.GetFilters().All(f=>OnlyGrouping(doc,f));
            return false;
        }
    }
}
