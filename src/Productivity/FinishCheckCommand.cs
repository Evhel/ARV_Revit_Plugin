using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using ARV.Common;
namespace ARV.Productivity
{
    [Transaction(TransactionMode.Manual)]
    public sealed class FinishCheckCommand:ColoringBase
    {
        private const string ParameterName="ADSK_Группирование";
        private const string Prefix="_ARV_finish_";
        protected override Result Run()
        {
            CheckView();
            var applied=Active.GetFilters().Select(Doc.GetElement).OfType<ParameterFilterElement>().ToList();
            if(applied.Any(f=>FinishFilterOwnership.IsFinishCheck(f)))return AlreadyExists();
            var categories=new[]{BuiltInCategory.OST_Walls,BuiltInCategory.OST_Floors,BuiltInCategory.OST_Ceilings}.Select(c=>ARV.Common.ElementIds.Create(c)).ToList();
            var visible=new FilteredElementCollector(Doc,Active.Id).WhereElementIsNotElementType().Where(e=>e.Category!=null&&categories.Contains(e.Category.Id)).ToList();
            if(visible.Count==0){TaskDialog.Show("Проверка отделки","На активном виде нет стен, перекрытий или потолков.");return Result.Cancelled;}
            var activeCategories=visible.Select(e=>e.Category.Id).Distinct().ToList();
            var common=ParameterFilterUtilities.GetFilterableParametersInCommon(Doc,activeCategories);
            var parameters=common.Select(Doc.GetElement).OfType<ParameterElement>().Where(p=>p.Name==ParameterName).ToList();
            if(parameters.Count!=1)throw new InvalidOperationException("Для показанных категорий нужен однозначный фильтруемый параметр экземпляра «"+ParameterName+"». Проверьте его привязку к стенам, перекрытиям и потолкам.");
            var parameter=parameters[0];
            if(applied.Any(f=>f.GetCategories().Any(activeCategories.Contains)&&UsesParameter(f.GetElementFilter(),parameter.Id)))return AlreadyExists();
            var source=new List<string>();
            foreach(var element in visible)
            {
                var p=element.Parameters.Cast<Parameter>().FirstOrDefault(value=>value.Id==parameter.Id);
                if(p==null||p.StorageType!=StorageType.String)throw new InvalidOperationException("Элемент "+element.Id+": параметр «"+ParameterName+"» должен быть текстовым параметром экземпляра.");
                source.Add(p.HasValue?p.AsString()??"":"");
            }
            var values=ToolMath.FinishValues(source);
            if(values.Count==0)return Result.Succeeded;
            // Include all three categories when the parameter is bound to all of them.
            var allCommon=ParameterFilterUtilities.GetFilterableParametersInCommon(Doc,categories);
            var filterCategories=allCommon.Contains(parameter.Id)?categories:activeCategories;
            using(var transaction=new Transaction(Doc,"ARV — проверка отделки"))
            {
                transaction.Start();
                for(int i=0;i<values.Count;i++)
                {
                    string value=values[i];
                    var rule=new ElementParameterFilter(ElementIds.StringEquals(parameter.Id,value,false));
                    string label=ToolMath.FilterToken(value);
                    if(label.Length>120)label=label.Substring(0,120);
                    var created=AddFilter(Prefix+Active.Id.GetIdValue()+"_",label+"_"+Hash(value),filterCategories,rule,i);
                    FinishFilterOwnership.Mark(created,"finish-values");
                }
                RevitSupport.Commit(transaction);
            }
            return Result.Succeeded;
        }
        private Result AlreadyExists()
        {TaskDialog.Show("Проверка отделки","На активном виде уже есть фильтры проверки отделки или раскраски по «"+ParameterName+"». Новые фильтры не добавлены.");return Result.Cancelled;}
        private static bool UsesParameter(Autodesk.Revit.DB.ElementFilter filter,ElementId parameter)
        {
            if(filter is ElementParameterFilter rules)return rules.GetRules().Any(r=>r.GetRuleParameter()==parameter);
            if(filter is LogicalAndFilter and)return and.GetFilters().Any(f=>UsesParameter(f,parameter));
            if(filter is LogicalOrFilter or)return or.GetFilters().Any(f=>UsesParameter(f,parameter));
            return false;
        }
    }
}