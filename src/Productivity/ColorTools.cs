#if REVIT2024
using ArvId = System.Int64;
#else
using ArvId = System.Int32;
#endif
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using ARV.Common;

namespace ARV.Productivity
{
    internal sealed class ColorValue
    {
        internal string Key,Label;internal Parameter Parameter;internal string StringValue;internal int IntegerValue;internal double DoubleValue;internal ElementId ElementValue;
        internal static ColorValue Read(Parameter p,int prefix)
        {
            if(p==null||!p.HasValue)return null;var v=new ColorValue{Parameter=p,Label=RevitSupport.Text(p)};
            switch(p.StorageType)
            {
                case StorageType.String:v.StringValue=ToolMath.Prefix(p.AsString()??"",prefix);v.Key="S:"+v.StringValue;v.Label=v.StringValue;break;
                case StorageType.Integer:v.IntegerValue=p.AsInteger();v.Key="I:"+v.IntegerValue;break;
                case StorageType.Double:v.DoubleValue=p.AsDouble();v.Key="D:"+v.DoubleValue.ToString("R",CultureInfo.InvariantCulture);break;
                case StorageType.ElementId:v.ElementValue=p.AsElementId();v.Key="E:"+v.ElementValue.GetIdValue();break;
                default:return null;
            }return v;
        }
        internal FilterRule Rule(bool prefix)
        {
            var id=Parameter.Id;switch(Parameter.StorageType)
            {
                case StorageType.String:return prefix?ElementIds.StringBegins(id,StringValue,true):ElementIds.StringEquals(id,StringValue,true);
                case StorageType.Integer:return ParameterFilterRuleFactory.CreateEqualsRule(id,IntegerValue);
                case StorageType.Double:return ParameterFilterRuleFactory.CreateEqualsRule(id,DoubleValue,1e-9);
                case StorageType.ElementId:return ParameterFilterRuleFactory.CreateEqualsRule(id,ElementValue);
                default:throw new InvalidOperationException("Этот параметр не поддерживает фильтр.");
            }
        }
    }
    public abstract class ColoringBase : ToolCommand
    {
        protected View Active;
        protected void CheckView()
        {
            Active=Doc.ActiveView;if(Active.IsTemplate||!Active.AreGraphicsOverridesAllowed())throw new InvalidOperationException("Откройте графический вид модели.");
            if(Active.ViewTemplateId!=ElementId.InvalidElementId)
            {
                var template=(View)Doc.GetElement(Active.ViewTemplateId);var id=ARV.Common.ElementIds.Create(BuiltInParameter.VIS_GRAPHICS_FILTERS);
                if(template.GetTemplateParameterIds().Contains(id)&&!template.GetNonControlledTemplateParameterIds().Contains(id))throw new InvalidOperationException("Фильтрами управляет шаблон вида. Освободите «Переопределения В/Г: фильтры» в шаблоне и повторите команду.");
            }
        }
        protected void ClearOwned(string prefix)
        {
            var own=new FilteredElementCollector(Doc).OfClass(typeof(ParameterFilterElement)).Cast<ParameterFilterElement>().Where(f=>f.Name.StartsWith(prefix,StringComparison.Ordinal)).ToList();
            foreach(var f in own)
            {
                if(Active.GetFilters().Contains(f.Id))Active.RemoveFilter(f.Id);
                bool used=new FilteredElementCollector(Doc).OfClass(typeof(View)).Cast<View>().Where(v=>v.AreGraphicsOverridesAllowed()).Any(v=>v.GetFilters().Contains(f.Id));
                if(!used)Doc.Delete(f.Id);
            }
        }
        protected ParameterFilterElement AddFilter(string prefix,string suffix,ICollection<ElementId> categories,Autodesk.Revit.DB.ElementFilter filter,int color)
        {
            // View-specific names prevent changing filters on another view.
            string name=prefix+suffix;var existing=new FilteredElementCollector(Doc).OfClass(typeof(ParameterFilterElement)).Cast<ParameterFilterElement>().Select(f=>f.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
            name=UniqueName(name,existing);var element=ParameterFilterElement.Create(Doc,name,categories,filter);
            Active.AddFilter(element.Id);var rgb=ToolMath.Color(color);var c=new Color(rgb[0],rgb[1],rgb[2]);
            var graphics=new OverrideGraphicSettings();graphics.SetProjectionLineColor(c);graphics.SetCutLineColor(c);
            var solid=new FilteredElementCollector(Doc).OfClass(typeof(FillPatternElement)).Cast<FillPatternElement>().FirstOrDefault(p=>p.GetFillPattern().IsSolidFill);
            if(solid!=null){graphics.SetSurfaceForegroundPatternId(solid.Id);graphics.SetSurfaceForegroundPatternColor(c);graphics.SetSurfaceForegroundPatternVisible(true);graphics.SetCutForegroundPatternId(solid.Id);graphics.SetCutForegroundPatternColor(c);graphics.SetCutForegroundPatternVisible(true);}
            Active.SetFilterOverrides(element.Id,graphics);Active.SetFilterVisibility(element.Id,true);return element;
        }
        protected static string Hash(string text)
        {using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(text))).Replace("-","").Substring(0,12);}
        protected static Parameter ParameterOn(Element e,ArvId id)
        {var p=e.Parameters.Cast<Parameter>().FirstOrDefault(q=>q.Id.GetIdValue()==id);if(p!=null)return p;return e.Document.GetElement(e.GetTypeId())?.Parameters.Cast<Parameter>().FirstOrDefault(q=>q.Id.GetIdValue()==id);}
    }
}
