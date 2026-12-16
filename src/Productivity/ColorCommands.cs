#if REVIT2024
using ArvId = System.Int64;
#else
using ArvId = System.Int32;
#endif
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using ARV.Common;
using MediaColor=System.Windows.Media.Color;
using DbColor=Autodesk.Revit.DB.Color;
using Grid=System.Windows.Controls.Grid;

namespace ARV.Productivity
{
    internal sealed class ColorRow
    {internal ColorValue Value;internal byte[] RGB;}
    [Transaction(TransactionMode.Manual)]
    public sealed class ColorParametersCommand:ColoringBase
    {
        protected override Result Run()
        {
            Active=Doc.ActiveView;if(Active.IsTemplate||!Active.AreGraphicsOverridesAllowed())throw new InvalidOperationException("Откройте графический вид модели.");
            var allowed=new HashSet<ArvId>(ParameterFilterUtilities.GetAllFilterableCategories().Select(id=>id.GetIdValue()));
            var elements=new FilteredElementCollector(Doc,Active.Id).WhereElementIsNotElementType().Where(e=>Model(e)&&allowed.Contains(e.Category.Id.GetIdValue())).ToList();
            var categories=elements.GroupBy(e=>e.Category.Id.GetIdValue()).Select(g=>new Pick(g.Key,g.First().Category.Name)).OrderBy(p=>p.Name).ToList();
            var bounds=new[]{new byte[]{87,0,127},new byte[]{240,90,160},new byte[]{255,216,0}};
            var w=new ColorParametersWindow(categories,bounds);var search=w.Search;var parameter=w.Parameter;var checks=w.Categories;var prefix=w.Prefix;var temporary=w.Temporary;var scheme=w.Scheme;var boundButtons=w.Bounds;var values=w.Values;var regenerate=w.Regenerate;
            bool clearAll=false;w.Clear.Click+=(s,e)=>{clearAll=true;w.DialogResult=true;};
            var rows=new List<ColorRow>();int paletteRevision=0;bool updating=false;Action<bool> update=null;
            update=reload=>
            {
                if(updating)return;updating=true;
                try
                {
                    var ids=ToolWindow.Checked(checks).Select(id=>ARV.Common.ElementIds.Create(id)).ToList();
                    var relevant=elements.Where(e=>ids.Contains(e.Category.Id)).ToList();
                    if(reload)
                    {
                        ArvId old=parameter.SelectedItem is Pick previous?previous.Id:int.MinValue;
                        var common=ids.Count==0?new HashSet<ArvId>():new HashSet<ArvId>(ParameterFilterUtilities.GetFilterableParametersInCommon(Doc,ids).Select(id=>id.GetIdValue()));
                        var choices=relevant.SelectMany(e=>e.Parameters.Cast<Parameter>().Concat(Doc.GetElement(e.GetTypeId())?.Parameters.Cast<Parameter>()??Enumerable.Empty<Parameter>())).Where(p=>p.Definition!=null&&common.Contains(p.Id.GetIdValue())&&p.Definition.Name.IndexOf(search.Text,StringComparison.CurrentCultureIgnoreCase)>=0).GroupBy(p=>p.Id.GetIdValue()).Select(g=>new Pick(g.Key,g.First().Definition.Name)).OrderBy(p=>p.Name).ToList();
                        parameter.ItemsSource=choices;parameter.SelectedItem=choices.FirstOrDefault(p=>p.Id==old)??choices.FirstOrDefault(p=>p.Id==(int)BuiltInParameter.ALL_MODEL_MARK)??choices.FirstOrDefault();
                    }
                    rows.Clear();values.Children.Clear();if(!(parameter.SelectedItem is Pick choice))return;
                    int length=ToolMath.Whole(ToolWindow.Number(prefix,"Первые символы",0,1000));
                    var data=relevant.Select(e=>ColorValue.Read(ParameterOn(e,choice.Id),length)).Where(v=>v!=null).GroupBy(v=>v.Key).Select(g=>g.First()).ToList();
                    if(length>0&&data.Any(v=>v.Parameter.StorageType!=StorageType.String))throw new ArgumentException("Первые символы доступны только для текстового параметра.");
                    data.Sort((a,b)=>ToolMath.CompareValues(a.Label,b.Label));if(data.Count>256)throw new ArgumentException("Больше 256 значений. Сузьте категории или используйте первые символы.");
                    for(int k=0;k<data.Count;k++)
                    {
                        int mode=(int)ToolWindow.Id(scheme);var color=mode==0?ToolMath.Color(k,paletteRevision):ToolMath.Gradient(k,data.Count,mode==1?new[]{bounds[0],bounds[2]}:bounds);
                        var row=new ColorRow{Value=data[k],RGB=color};rows.Add(row);var button=new Button{Content=string.IsNullOrEmpty(row.Value.Label)?"(пусто)":row.Value.Label,Background=Brush(row.RGB),Foreground=Contrast(row.RGB),HorizontalContentAlignment=HorizontalAlignment.Left,Padding=new Thickness(8,6,8,6),Margin=new Thickness(0,0,0,3),ToolTip="Нажмите, чтобы изменить цвет"};
                        button.Click+=(s,e)=>{var color2=ChooseColor(Owner,row.RGB);if(color2!=null){row.RGB=color2;button.Background=Brush(color2);button.Foreground=Contrast(color2);}};values.Children.Add(button);
                    }
                    boundButtons[0].IsEnabled=boundButtons[2].IsEnabled=ToolWindow.Id(scheme)>0;boundButtons[1].IsEnabled=ToolWindow.Id(scheme)==2;for(int j=0;j<3;j++){boundButtons[j].Background=boundButtons[j].IsEnabled?Brush(bounds[j]):(System.Windows.Media.Brush)w.FindResource("Arv.DisabledBackground");boundButtons[j].Foreground=boundButtons[j].IsEnabled?Brushes.White:(System.Windows.Media.Brush)w.FindResource("Arv.DisabledText");}w.ErrorText.Text="";
                }
                catch(Exception ex){w.ErrorText.Text=ex.Message;}
                finally{updating=false;}
            };
            foreach(var check in checks){check.Checked+=(s,e)=>update(true);check.Unchecked+=(s,e)=>update(true);}
            for(int k=0;k<3;k++){int index=k;boundButtons[k].Click+=(s,e)=>{var c=ChooseColor(Owner,bounds[index]);if(c!=null){bounds[index]=c;boundButtons[index].Background=Brush(c);update(false);}};}
            search.TextChanged+=(s,e)=>update(true);parameter.SelectionChanged+=(s,e)=>update(false);scheme.SelectionChanged+=(s,e)=>update(false);prefix.TextChanged+=(s,e)=>update(false);regenerate.Click+=(s,e)=>{if(ToolWindow.Id(scheme)==0)paletteRevision=(paletteRevision+1)%1000000;update(false);};
            w.Validate=()=>{if(rows.Count==0||!(parameter.SelectedItem is Pick))throw new ArgumentException("Выберите параметр и категории с доступными значениями.");};update(true);
            if(!w.Show(Owner))return Result.Cancelled;
            if(clearAll){CheckView();using(var t=new Transaction(Doc,"ARV — очистить раскраску")){t.Start();ClearOwned("_ARV_p_");RevitSupport.Commit(t);}return Result.Succeeded;}
            var chosen=(Pick)parameter.SelectedItem;int countPrefix=ToolMath.Whole(ToolWindow.Number(prefix,"Первые символы",0,1000));var categoryIds=ToolWindow.Checked(checks);var created=new List<ElementId>();var promote=new List<ElementId>();
            if(!temporary.IsChecked.GetValueOrDefault()){if(Active.IsInTemporaryViewMode(TemporaryViewMode.TemporaryViewProperties))throw new InvalidOperationException("Для постоянной раскраски сначала снимите временный вид.");CheckView();}else SessionServices.Ensure(App);
            using(var t=new Transaction(Doc,"ARV — раскрасить по параметрам"))
            {
                t.Start();if(temporary.IsChecked==true&&!Active.IsInTemporaryViewMode(TemporaryViewMode.TemporaryViewProperties))Active.EnableTemporaryViewPropertiesMode(Active.Id);
                foreach(ArvId categoryId in categoryIds)
                {
                    var cat=categories.First(c=>c.Id==categoryId);
                    var categoryValues=new HashSet<string>(elements.Where(e=>e.Category.Id.GetIdValue()==categoryId).Select(e=>ColorValue.Read(ParameterOn(e,chosen.Id),countPrefix)?.Key).Where(k=>k!=null));
                    foreach(var row in rows.Where(r=>categoryValues.Contains(r.Value.Key)))
                    {
                        string name=ToolMath.ColorFilterName(chosen.Name,cat.Name,row.Value.Label);
                        var rule=row.Value.Rule(countPrefix>0&&row.Value.StringValue?.Length==countPrefix);var filter=FindOrCreate(name,ARV.Common.ElementIds.Create(categoryId),rule,out bool isNew);if(isNew)created.Add(filter.Id);else if(temporary.IsChecked!=true)promote.Add(filter.Id);
                        if(!Active.GetFilters().Contains(filter.Id))Active.AddFilter(filter.Id);Paint(Active,filter.Id,row.RGB);
                    }
                }
                RevitSupport.Commit(t);
            }
            if(temporary.IsChecked==true)SessionServices.Track(Doc,Active,created);
            else foreach(var id in promote)SessionServices.PromoteFilter(Doc,id);
            return Result.Succeeded;
        }
        private ParameterFilterElement FindOrCreate(string name,ElementId category,FilterRule rule,out bool created)
        {
            var existing=new FilteredElementCollector(Doc).OfClass(typeof(ParameterFilterElement)).Cast<ParameterFilterElement>().FirstOrDefault(f=>f.Name.Equals(name,StringComparison.OrdinalIgnoreCase));created=existing==null;
            if(existing!=null)
            {
                var filter=existing.GetElementFilter() as ElementParameterFilter;
                if(existing.GetCategories().Count!=1||!existing.GetCategories().Contains(category)||filter==null||filter.GetRules().Count!=1||RuleKey(filter.GetRules()[0])!=RuleKey(rule))throw new InvalidOperationException("Фильтр «"+name+"» уже существует с другими правилами. Удалите или переименуйте его.");return existing;
            }
            return ParameterFilterElement.Create(Doc,name,new[]{category},new ElementParameterFilter(rule));
        }
        private static string RuleKey(FilterRule rule)
        {string value=rule is FilterStringRule s?s.RuleString:rule is FilterIntegerRule i?i.RuleValue.ToString():rule is FilterDoubleRule d?d.RuleValue.ToString("R",CultureInfo.InvariantCulture)+"/"+d.Epsilon.ToString("R",CultureInfo.InvariantCulture):rule is FilterElementIdRule id?id.RuleValue.ToString():"";string evaluator=rule is FilterStringRule sr?sr.GetEvaluator().GetType().FullName:rule is FilterIntegerRule ir?ir.GetEvaluator().GetType().FullName:rule is FilterDoubleRule dr?dr.GetEvaluator().GetType().FullName:rule is FilterElementIdRule er?er.GetEvaluator().GetType().FullName:"";return rule.GetType().FullName+"/"+rule.GetRuleParameter()+"/"+value+"/"+evaluator;}
        internal static void Paint(View view,ElementId filter,byte[] rgb)
        {
            var c=new DbColor(rgb[0],rgb[1],rgb[2]);var settings=new OverrideGraphicSettings();settings.SetProjectionLineColor(c);settings.SetCutLineColor(c);
            var solid=new FilteredElementCollector(view.Document).OfClass(typeof(FillPatternElement)).Cast<FillPatternElement>().FirstOrDefault(p=>p.GetFillPattern().IsSolidFill);
            if(solid!=null){settings.SetSurfaceForegroundPatternId(solid.Id);settings.SetSurfaceForegroundPatternColor(c);settings.SetSurfaceForegroundPatternVisible(true);settings.SetCutForegroundPatternId(solid.Id);settings.SetCutForegroundPatternColor(c);settings.SetCutForegroundPatternVisible(true);}
            view.SetFilterOverrides(filter,settings);view.SetFilterVisibility(filter,true);
        }
        private static SolidColorBrush Brush(byte[] c)=>new SolidColorBrush(MediaColor.FromRgb(c[0],c[1],c[2]));
        private static System.Windows.Media.Brush Contrast(byte[] c)=>(c[0]*.299+c[1]*.587+c[2]*.114)>150?Brushes.Black:Brushes.White;
        private static byte[] ChooseColor(IntPtr owner,byte[] c)
        {using(var picker=new System.Windows.Forms.ColorDialog{Color=System.Drawing.Color.FromArgb(c[0],c[1],c[2]),FullOpen=true}){return picker.ShowDialog(new NativeOwner(owner))==System.Windows.Forms.DialogResult.OK?new[]{picker.Color.R,picker.Color.G,picker.Color.B}:null;}}
        private sealed class NativeOwner:System.Windows.Forms.IWin32Window {public IntPtr Handle{get;}internal NativeOwner(IntPtr handle){Handle=handle;}}
    }
    [Transaction(TransactionMode.Manual)]
    public sealed class RebarHostColorCommand:ColoringBase
    {
        protected override Result Run()
        {
            CheckView();string prefix="_ARV_rh_Вид "+ToolMath.FilterToken(Active.Name)+"_";
            if(new FilteredElementCollector(Doc).OfClass(typeof(ParameterFilterElement)).Cast<ParameterFilterElement>().Any(f=>f.Name.StartsWith(prefix,StringComparison.OrdinalIgnoreCase)))throw new InvalidOperationException("Фильтры проверки основы для вида «"+Active.Name+"» уже существуют. Удалите эти фильтры в проекте и запустите команду снова.");
            var hostCats=new[]{BuiltInCategory.OST_StructuralFraming,BuiltInCategory.OST_StructuralColumns,BuiltInCategory.OST_Floors,BuiltInCategory.OST_Walls,BuiltInCategory.OST_StructuralFoundation}.Select(c=>ARV.Common.ElementIds.Create(c)).ToList();
            var armCats=new[]{BuiltInCategory.OST_AreaRein,BuiltInCategory.OST_PathRein,BuiltInCategory.OST_Rebar}.Select(c=>ARV.Common.ElementIds.Create(c)).ToList();
            var common=ParameterFilterUtilities.GetFilterableParametersInCommon(Doc,armCats);
            var family=FindParameter("Арм.ВыполненаСемейством",common);var componentMark=FindParameter("Мрк.МаркаКонструкции",common);var hostMark=ARV.Common.ElementIds.Create(BuiltInParameter.REBAR_ELEM_HOST_MARK);
            if(!common.Contains(hostMark))throw new InvalidOperationException("Штатная «Метка основы» недоступна для фильтрации категорий арматуры в этом проекте.");
            bool customAvailable=family!=null&&componentMark!=null;
            var marks=new FilteredElementCollector(Doc,Active.Id).WhereElementIsNotElementType().Where(e=>e.Category!=null&&hostCats.Contains(e.Category.Id)).Select(e=>e.get_Parameter(BuiltInParameter.ALL_MODEL_MARK)?.AsString()).Where(s=>!string.IsNullOrWhiteSpace(s)).Distinct().OrderBy(s=>s,StringComparer.CurrentCulture).ToList();
            if(marks.Count==0){Report("Проверка основы арматуры","На активном виде нет конструкций с заполненной «Маркой».");return Result.Cancelled;}
            using(var t=new Transaction(Doc,"ARV — проверка основы арматуры"))
            {
                t.Start();int i=0;foreach(var mark in marks)
                {
                    var arm=ParameterFilterElement.Create(Doc,ToolMath.HostFilterName(Active.Name,mark,false),armCats,RebarRule(family,componentMark,hostMark,mark));
                    var host=ParameterFilterElement.Create(Doc,ToolMath.HostFilterName(Active.Name,mark,true),hostCats,new ElementParameterFilter(ElementIds.StringEquals(ARV.Common.ElementIds.Create(BuiltInParameter.ALL_MODEL_MARK),mark,true)));
                    FinishFilterOwnership.Mark(arm,"rebar-host");FinishFilterOwnership.Mark(host,"rebar-host");
                    var color=ToolMath.Color(i++);foreach(var filter in new[]{arm,host}){Active.AddFilter(filter.Id);ColorParametersCommand.Paint(Active,filter.Id,color);}
                }
                RevitSupport.Commit(t);
            }
            if(!customAvailable)Report("Проверка основы арматуры","Раскраска выполнена по штатной «Метке основы».\n\nДополнительная проверка по «Мрк.МаркаКонструкции» не применена: параметры «Арм.ВыполненаСемейством» и «Мрк.МаркаКонструкции» отсутствуют, неоднозначны или недоступны для фильтрации всех категорий арматуры.");
            return Result.Succeeded;
        }
        private ElementId FindParameter(string name,ICollection<ElementId> common)
        {var found=new FilteredElementCollector(Doc).OfClass(typeof(ParameterElement)).Cast<ParameterElement>().Where(p=>p.Name==name&&common.Contains(p.Id)).ToList();return found.Count==1?found[0].Id:null;}
        private static Autodesk.Revit.DB.ElementFilter RebarRule(ElementId family,ElementId componentMark,ElementId hostMark,string mark)
        {
            var nativeRule=ElementIds.StringEquals(hostMark,mark,true);
            // Project-specific family markers are optional; native reinforcement works without them.
            if(family==null||componentMark==null)return new ElementParameterFilter(nativeRule);
            var native=new ElementParameterFilter(new List<FilterRule>{ParameterFilterRuleFactory.CreateEqualsRule(family,0),nativeRule});
            var custom=new ElementParameterFilter(new List<FilterRule>{ParameterFilterRuleFactory.CreateEqualsRule(family,1),ElementIds.StringEquals(componentMark,mark,true)});
            return new LogicalOrFilter(native,custom);
        }
    }
}
