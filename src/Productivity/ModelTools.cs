#if REVIT2024
using ArvId = System.Int64;
#else
using ArvId = System.Int32;
#endif
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Structure;
using Autodesk.Revit.UI;
using Autodesk.Revit.UI.Selection;
using ARV.Common;

namespace ARV.Productivity
{
    [Transaction(TransactionMode.Manual)]
    public abstract class AnalyticalCommand : ToolCommand
    {
        protected abstract bool Enabled {get;}
        protected override Result Run()
        {
            var elements=new FilteredElementCollector(Doc).WhereElementIsNotElementType().Where(e=>e.get_Parameter(BuiltInParameter.STRUCTURAL_ANALYTICAL_MODEL)!=null).ToList();
            return Batch(Enabled?"Вкл аналитику":"Откл аналитику",elements,e=>Set(e.get_Parameter(BuiltInParameter.STRUCTURAL_ANALYTICAL_MODEL),Enabled?1:0),true);
        }
    }
    [Transaction(TransactionMode.Manual)]
    public abstract class RebarConstraintsCommand : ToolCommand
    {
        protected abstract bool Reset {get;}
        protected override Result Run()
        {
            int scope=ChooseScope(Reset?"Зависимости арматуры: по умолчанию":"Зависимости арматуры: снять");if(scope<0)return Result.Cancelled;
            var bars=Scope(scope,e=>e is Rebar);
            return Batch("Зависимости арматуры",bars,e=>
            {
                var bar=(Rebar)e;if(!bar.ConstraintsCanBeEdited())throw new InvalidOperationException("Зависимости этого стержня не редактируются.");
                var before=GeometryKey.Create(bar);using(var manager=bar.GetRebarConstraintsManager())
                {
                    int changed=0;foreach(var handle in manager.GetAllHandles())
                    {
                        if(Reset){if(manager.GetPreferredConstraintOnHandle(handle)!=null){manager.RemovePreferredConstraintFromHandle(handle);changed++;}continue;}
                        var current=manager.GetCurrentConstraintOnHandle(handle);if(current==null||!current.IsToOtherRebar())continue;
                        var target=manager.GetConstraintCandidatesForHandle(handle).FirstOrDefault(c=>c.IsFixedDistanceToHostFace());
                        if(target==null)throw new InvalidOperationException("Нет фиксированной зависимости от грани основы для безопасной замены.");
                        manager.SetPreferredConstraintForHandle(handle,target);changed++;
                    }
                    if(changed==0)throw new InvalidOperationException("Подходящих зависимостей нет.");
                    Doc.Regenerate();
                    if(!Reset)
                    {
                        if(before==null||GeometryKey.Create(bar)!=before)throw new InvalidOperationException("Замена меняет геометрию стержня; изменение отменено.");
                        if(manager.GetAllHandles().Any(h=>manager.GetCurrentConstraintOnHandle(h)?.IsToOtherRebar()==true))throw new InvalidOperationException("Revit сохранил связь с арматурой; изменение отменено.");
                    }
                }
            });
        }
    }
    [Transaction(TransactionMode.Manual)]
    internal sealed class SelectionFilterCommand : ToolCommand
    {
        protected override Result Run()
        {
            var all=new FilteredElementCollector(Doc).WhereElementIsNotElementType().Where(e=>e.Category!=null&&!(e is RevitLinkInstance)).ToList();
            var categories=all.Select(e=>e.Category).GroupBy(c=>c.Id.GetIdValue()).Select(g=>new Pick(g.Key,g.First().Name)).OrderBy(p=>p.Name).ToList();
            string path=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"ARV","selection-categories.txt");
            var saved=new HashSet<ArvId>();if(File.Exists(path))foreach(var line in File.ReadAllLines(path))if(ArvId.TryParse(line,out ArvId id))saved.Add(id);
            var w=new ToolWindow("Фильтр выбора","Выберите нужные категории. Набор сохраняется для следующего запуска.");var scope=ScopeOptions(w,1);
            var favorites=w.Check("Показать только сохранённые категории",saved.Count>0);
            var checks=w.Checks("Категории",categories,saved);
            if(saved.Count>0)foreach(var c in checks)c.Visibility=saved.Contains(((Pick)c.Tag).Id)?System.Windows.Visibility.Visible:System.Windows.Visibility.Collapsed;
            favorites.Checked+=(s,e)=>{foreach(var c in checks)c.Visibility=saved.Contains(((Pick)c.Tag).Id)?System.Windows.Visibility.Visible:System.Windows.Visibility.Collapsed;};
            favorites.Unchecked+=(s,e)=>{foreach(var c in checks)c.Visibility=System.Windows.Visibility.Visible;};
            w.Validate=()=>{if(ToolWindow.Checked(checks).Count==0)throw new ArgumentException("Выберите хотя бы одну категорию.");};if(!w.Show(Owner))return Result.Cancelled;
            var ids=new HashSet<ArvId>(ToolWindow.Checked(checks));string saveIssue=null;
            try{Directory.CreateDirectory(Path.GetDirectoryName(path));File.WriteAllLines(path,ids.Select(id=>id.ToString()));}catch(IOException ex){saveIssue=ex.Message;}catch(UnauthorizedAccessException ex){saveIssue=ex.Message;}
            var selected=Scope(scope.Value,e=>e.Category!=null&&ids.Contains(e.Category.Id.GetIdValue()));Ui.Selection.SetElementIds(selected.Select(e=>e.Id).ToList());
            if(saveIssue!=null)Report("Фильтр выбора","Выбрано: "+selected.Count+". Настройки не сохранены.",new[]{saveIssue});return Result.Succeeded;
        }
    }
    [Transaction(TransactionMode.Manual)]
    public sealed class ParameterBrushCommand : ToolCommand
    {
        protected override void ConfigureFailures(Transaction transaction)
        {transaction.SetFailureHandlingOptions(transaction.GetFailureHandlingOptions().SetFailuresPreprocessor(new BrushDuplicateMarkWarnings()));}

        protected override Result Run()
        {
            var source=Doc.GetElement(Ui.Selection.PickObject(ObjectType.Element,new ElementFilter(e=>Model(e)&&e.GetTypeId()!=ElementId.InvalidElementId),"Выберите образец для кисточки."));
            var parameters=source.Parameters.Cast<Parameter>().Where(p=>p.Definition!=null&&!p.IsReadOnly&&p.StorageType!=StorageType.None&&
                p.Id.GetIdValue()!=(int)BuiltInParameter.ELEM_TYPE_PARAM&&p.Id.GetIdValue()!=(int)BuiltInParameter.ELEM_FAMILY_AND_TYPE_PARAM&&
                !(source is Wall&&p.Id.GetIdValue()==(int)BuiltInParameter.WALL_KEY_REF_PARAM)).OrderBy(p=>p.Definition.Name).ToList();
            var targets=Ui.Selection.PickObjects(ObjectType.Element,new ElementFilter(e=>e.Id!=source.Id&&Model(e)&&e.Category?.Id==source.Category.Id),"Выберите элементы той же категории. Готово — применить кисточку.").Select(Doc.GetElement).GroupBy(e=>e.Id.GetIdValue()).Select(g=>g.First()).ToList();
            return Batch("Супер-кисточка",targets,e=>
            {
                if(e.Category?.Id!=source.Category.Id)throw new InvalidOperationException("Другая категория.");
                int? wallReference=(e is Wall)?(int?)e.get_Parameter(BuiltInParameter.WALL_KEY_REF_PARAM)?.AsInteger():null;
                if(e.GetTypeId()!=source.GetTypeId())
                {
                    if(!e.IsValidType(source.GetTypeId()))throw new InvalidOperationException("Тип образца несовместим с элементом.");
                    var replacement=e.ChangeTypeId(source.GetTypeId());if(replacement!=ElementId.InvalidElementId)e=Doc.GetElement(replacement);
                    Doc.Regenerate();if(e==null||e.GetTypeId()!=source.GetTypeId())throw new InvalidOperationException("Тип не изменён.");
                }
                var skipped=new List<string>();
                foreach(var p in parameters)
                {
                    var target=p.IsShared?e.get_Parameter(p.GUID):p.Id.GetIdValue()<0?e.get_Parameter((BuiltInParameter)p.Id.GetIdValue()):e.get_Parameter(p.Definition);
                    if(target==null||target.IsReadOnly||target.StorageType!=p.StorageType||target.Definition.GetDataType()!=p.Definition.GetDataType())
                    {skipped.Add(p.Definition.Name+" — отсутствует или недоступен");continue;}
                    using(var item=new SubTransaction(Doc))
                    {
                        item.Start();
                        try
                        {
                            bool ok;
                            if(!p.HasValue&&p.StorageType!=StorageType.String)
                            {if(!target.HasValue)ok=true;else ok=target.ClearValue();}
                            else
                            {switch(p.StorageType){case StorageType.String:ok=target.Set(p.AsString()??"");break;case StorageType.Integer:ok=target.Set(p.AsInteger());break;case StorageType.Double:ok=target.Set(p.AsDouble());break;case StorageType.ElementId:ok=target.Set(p.AsElementId());break;default:ok=false;break;}}
                            if(!ok&&!ParameterEqual(p,target))throw new InvalidOperationException("Revit отклонил значение.");
                            if(item.Commit()!=TransactionStatus.Committed)throw new InvalidOperationException("Изменение отменено Revit.");
                        }
                        catch(Autodesk.Revit.Exceptions.RegenerationFailedException){throw;}
                        catch(Exception ex){if(item.GetStatus()==TransactionStatus.Started)item.RollBack();skipped.Add(p.Definition.Name+" — "+ex.Message);}
                    }
                }
                if(wallReference.HasValue)
                {var reference=e.get_Parameter(BuiltInParameter.WALL_KEY_REF_PARAM);if(reference==null)throw new InvalidOperationException("Не удалось сохранить линию привязки стены.");if(reference.AsInteger()!=wallReference.Value)Set(reference,wallReference.Value);}
                if(skipped.Count>0)Warnings.Add("ID "+e.Id+": не скопированы параметры: "+string.Join("; ",skipped));
            },silentSuccess:true);
        }
        private static bool ParameterEqual(Parameter a,Parameter b)
        {if(a.StorageType!=StorageType.String&&a.HasValue!=b.HasValue)return false;switch(a.StorageType){case StorageType.String:return (a.AsString()??"")==(b.AsString()??"");case StorageType.Integer:return a.AsInteger()==b.AsInteger();case StorageType.Double:return Math.Abs(a.AsDouble()-b.AsDouble())<1e-9;case StorageType.ElementId:return a.AsElementId()==b.AsElementId();default:return false;}}
    }
    internal sealed class DuplicateRow
    {public string Group{get;set;}public ArvId Id{get;set;}public string Name{get;set;}public bool Delete{get;set;}}
    internal static class GeometryKey
    {
        private static string Point(XYZ p)=>ToolMath.Coordinate(p.X)+","+ToolMath.Coordinate(p.Y)+","+ToolMath.Coordinate(p.Z);
        internal static string Create(Element e)
        {
            var tokens=new List<string>();var geometry=e.get_Geometry(new Options{DetailLevel=ViewDetailLevel.Fine,IncludeNonVisibleObjects=false});if(geometry==null)return null;
            Collect(geometry,tokens);if(tokens.Count==0)return null;tokens.Sort(StringComparer.Ordinal);
            using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(string.Join("|",tokens))));
        }
        private static void Collect(GeometryElement geometry,List<string> tokens)
        {
            foreach(GeometryObject item in geometry)
            {
                if(item is GeometryInstance instance){Collect(instance.GetInstanceGeometry(),tokens);continue;}
                if(item is Solid solid&&solid.Volume>1e-10)
                {
                    foreach(Face face in solid.Faces){var mesh=face.Triangulate();for(int n=0;n<mesh.NumTriangles;n++){var triangle=mesh.get_Triangle(n);tokens.Add("F:"+string.Join(";",Enumerable.Range(0,3).Select(i=>Point(triangle.get_Vertex(i))).OrderBy(p=>p,StringComparer.Ordinal)));}}
                }
                else if(item is Mesh mesh){for(int n=0;n<mesh.NumTriangles;n++){var triangle=mesh.get_Triangle(n);tokens.Add("M:"+string.Join(";",Enumerable.Range(0,3).Select(i=>Point(triangle.get_Vertex(i))).OrderBy(p=>p,StringComparer.Ordinal)));}}
                else if(item is Curve curve)tokens.Add("C:"+string.Join(";",curve.Tessellate().Select(Point).OrderBy(p=>p,StringComparer.Ordinal)));
            }
        }
    }
    [Transaction(TransactionMode.Manual)]
    public sealed class DuplicatesCommand : ToolCommand
    {
        protected override Result Run()
        {
            int scope=ChooseScope("Найти дубли");if(scope<0)return Result.Cancelled;
            var groups=new Dictionary<string,List<Element>>();var issues=new List<string>();int scanned=0;
            foreach(var e in Scope(scope,e=>Model(e)&&e.GetTypeId()!=ElementId.InvalidElementId))
            {
                try
                {
                    var key=GeometryKey.Create(e);if(key==null)continue;
                    key=e.Category.Id+"/"+e.GetTypeId()+"/"+e.CreatedPhaseId+"/"+e.DemolishedPhaseId+"/"+(e.DesignOption?.Id.GetIdValue()??-1)+"/"+key;
                    if(!groups.ContainsKey(key))groups[key]=new List<Element>();groups[key].Add(e);scanned++;
                }
                catch(Exception ex){issues.Add(e.Id+": "+ex.Message);}
            }
            var duplicates=groups.Values.Where(g=>g.Count>1).ToList();if(duplicates.Count==0){Report("Дубли","Дубли не найдены. Проверено: "+scanned+".",issues);return Result.Succeeded;}
            var w=new ToolWindow("Дубли — выбор удаления","В каждой группе оставьте хотя бы один экземпляр. По умолчанию сохраняется экземпляр с меньшим ID."){Width=740,Height=540};
            var rows=new List<DuplicateRow>();var candidateIds=new HashSet<ArvId>(ToolMath.DeleteCandidates(duplicates.Select(g=>g.Select(e=>e.Id.GetIdValue()))));int groupNumber=0;
            foreach(var group in duplicates){groupNumber++;foreach(var element in group.OrderBy(e=>e.Id.GetIdValue()))rows.Add(new DuplicateRow{Group="Группа "+groupNumber+" · "+group.Count+" элемента",Id=element.Id.GetIdValue(),Name=element.Category?.Name+" · "+element.Name,Delete=candidateIds.Contains(element.Id.GetIdValue())});}
            var table=new System.Windows.Controls.DataGrid{Style=(System.Windows.Style)w.FindResource("Arv.DataGrid"),IsReadOnly=false,Height=280,RowHeight=28};
            table.Columns.Add(new System.Windows.Controls.DataGridCheckBoxColumn{Header="Удалить",Binding=new System.Windows.Data.Binding("Delete"){Mode=System.Windows.Data.BindingMode.TwoWay,UpdateSourceTrigger=System.Windows.Data.UpdateSourceTrigger.PropertyChanged},Width=new System.Windows.Controls.DataGridLength(70)});
            table.Columns.Add(new System.Windows.Controls.DataGridTextColumn{Header="ID",Binding=new System.Windows.Data.Binding("Id"),IsReadOnly=true,Width=new System.Windows.Controls.DataGridLength(80)});
            var nameColumn=new System.Windows.Controls.DataGridTextColumn{Header="Элемент",Binding=new System.Windows.Data.Binding("Name"),IsReadOnly=true,Width=new System.Windows.Controls.DataGridLength(450)};table.Columns.Add(nameColumn);table.SizeChanged+=(sender,args)=>nameColumn.Width=new System.Windows.Controls.DataGridLength(Math.Max(140,table.ActualWidth-174));
            var view=System.Windows.Data.CollectionViewSource.GetDefaultView(rows);view.GroupDescriptions.Add(new System.Windows.Data.PropertyGroupDescription("Group"));table.ItemsSource=view;
            var header=new System.Windows.FrameworkElementFactory(typeof(System.Windows.Controls.TextBlock));header.SetBinding(System.Windows.Controls.TextBlock.TextProperty,new System.Windows.Data.Binding("Name"));header.SetValue(System.Windows.Controls.TextBlock.FontWeightProperty,System.Windows.FontWeights.SemiBold);header.SetValue(System.Windows.FrameworkElement.MarginProperty,new System.Windows.Thickness(6,6,6,4));table.GroupStyle.Add(new System.Windows.Controls.GroupStyle{HeaderTemplate=new System.Windows.DataTemplate{VisualTree=header}});
            w.Fields.Children.Add(table);UiSupport.LimitList(table,w.BodyScroll,24);
            w.Validate=()=>{table.CommitEdit(System.Windows.Controls.DataGridEditingUnit.Cell,true);table.CommitEdit(System.Windows.Controls.DataGridEditingUnit.Row,true);var chosen=new HashSet<ArvId>(rows.Where(r=>r.Delete).Select(r=>r.Id));if(chosen.Count==0)throw new ArgumentException("Не выбраны элементы для удаления.");if(duplicates.Any(g=>g.All(e=>chosen.Contains(e.Id.GetIdValue()))))throw new ArgumentException("В каждой группе должен остаться хотя бы один элемент.");};
            w.RunButton.Content="Проверить удаление";if(!w.Show(Owner))return Result.Cancelled;
            var ids=rows.Where(r=>r.Delete).Select(r=>ARV.Common.ElementIds.Create(r.Id)).ToList();HashSet<ArvId> affected;
            var retained=new HashSet<ArvId>(duplicates.SelectMany(g=>g).Select(e=>e.Id.GetIdValue()).Except(ids.Select(id=>id.GetIdValue())));
            using(var probe=new Transaction(Doc,"ARV — проверка удаления"))
            {probe.Start();affected=new HashSet<ArvId>(Doc.Delete(ids).Select(id=>id.GetIdValue()));probe.RollBack();}
            if(affected.Overlaps(retained))throw new InvalidOperationException("Удаление затрагивает экземпляр, который должен остаться. Измените выбор дублей.");
            var confirmation=new ToolWindow("Подтверждение удаления","Выбрано дублей: "+ids.Count+". Всего Revit удалит элементов: "+affected.Count+". Список включает зависимые марки и размеры."){Width=680,Height=460};
            var affectedList=new System.Windows.Controls.ListBox{Height=240,ItemsSource=affected.OrderBy(id=>id).Select(id=>{var element=Doc.GetElement(ARV.Common.ElementIds.Create(id));return "ID "+id+" · "+element?.Category?.Name+" · "+element?.Name;}).ToList()};confirmation.Fields.Children.Add(affectedList);UiSupport.LimitList(affectedList,confirmation.BodyScroll,24);confirmation.RunButton.Content="Удалить";
            if(!confirmation.Show(Owner))return Result.Cancelled;
            using(var t=new Transaction(Doc,"ARV — удалить дубли"))
            {t.Start();var deleted=new HashSet<ArvId>(Doc.Delete(ids).Select(id=>id.GetIdValue()));if(!deleted.SetEquals(affected))throw new InvalidOperationException("Состав зависимого удаления изменился. Изменения отменены.");RevitSupport.Commit(t);}
            Report("Дубли","Удалено дублей: "+ids.Count+". Всего элементов: "+affected.Count+".",issues);return Result.Succeeded;
        }
    }
    [Transaction(TransactionMode.Manual)]
    public abstract class SignaturesCommand : ToolCommand
    {
        protected abstract bool Visible {get;}
        protected override Result Run()
        {
            var category=Category.GetCategory(Doc,BuiltInCategory.OST_GenericAnnotation)?.SubCategories.Cast<Category>().FirstOrDefault(c=>c.Name=="Подписи");
            if(category==null){Report("Подписи","В категории «Типовые аннотации» нет подкатегории «Подписи».");return Result.Cancelled;}
            var views=new Dictionary<ArvId,View>();foreach(var sheet in new FilteredElementCollector(Doc).OfClass(typeof(ViewSheet)).Cast<ViewSheet>().Where(s=>!s.IsPlaceholder))
            {views[sheet.Id.GetIdValue()]=sheet;foreach(var id in sheet.GetAllPlacedViews()){var v=Doc.GetElement(id) as View;if(v!=null)views[id.GetIdValue()]=v;}}
            var nonTemplates=views.Values.ToList();foreach(var view in nonTemplates)if(view.ViewTemplateId!=ElementId.InvalidElementId){var template=Doc.GetElement(view.ViewTemplateId) as View;if(template!=null)views[template.Id.GetIdValue()]=template;}
            return Batch("Подписи на листах",views.Values.OrderBy(v=>v.IsTemplate?0:1).Cast<Element>(),e=>
            {var view=(View)e;if(!view.CanCategoryBeHidden(category.Id))throw new InvalidOperationException("Вид не поддерживает подкатегорию.");view.SetCategoryHidden(category.Id,!Visible);},true);
        }
    }
    [Transaction(TransactionMode.Manual)] public sealed class AnalyticalOnCommand:AnalyticalCommand {protected override bool Enabled=>true;}
    [Transaction(TransactionMode.Manual)] public sealed class AnalyticalOffCommand:AnalyticalCommand {protected override bool Enabled=>false;}
    [Transaction(TransactionMode.Manual)] public sealed class RebarReleaseCommand:RebarConstraintsCommand {protected override bool Reset=>false;}
    [Transaction(TransactionMode.Manual)] public sealed class RebarResetCommand:RebarConstraintsCommand {protected override bool Reset=>true;}
    [Transaction(TransactionMode.Manual)] public sealed class SignaturesShowCommand:SignaturesCommand {protected override bool Visible=>true;}
    [Transaction(TransactionMode.Manual)] public sealed class SignaturesHideCommand:SignaturesCommand {protected override bool Visible=>false;}
}
