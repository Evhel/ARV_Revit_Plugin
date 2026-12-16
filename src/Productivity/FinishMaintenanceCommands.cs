using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
using Autodesk.Revit.UI;
using ARV.Common;
namespace ARV.Productivity
{
    [Transaction(TransactionMode.Manual)]
    public sealed class ResetRebarHostCheckCommand:ToolCommand
    {
        protected override Result Run()
        {
            var filters=new FilteredElementCollector(Doc).OfClass(typeof(ParameterFilterElement)).Cast<ParameterFilterElement>().Where(FinishFilterOwnership.IsRebarHostCheck).Cast<Element>().ToList();
            if(filters.Count==0)return Result.Succeeded;
            return Batch("Сбросить фильтры проверки основы",filters,e=>Doc.Delete(e.Id),silentSuccess:true);
        }
    }
    [Transaction(TransactionMode.Manual)]
    public sealed class ResetFinishCheckCommand:ToolCommand
    {
        protected override Result Run()
        {
            var filters=new FilteredElementCollector(Doc).OfClass(typeof(ParameterFilterElement)).Cast<ParameterFilterElement>().Where(FinishFilterOwnership.IsFinishCheck).Cast<Element>().ToList();
            if(filters.Count==0)return Result.Succeeded;
            // Deleting the filter definition also removes its assignments on views and templates.
            return Batch("Сбросить фильтры проверки отделки",filters,e=>Doc.Delete(e.Id),silentSuccess:true);
        }
    }
    internal sealed class FinishContourWindow:ToolWindow
    {
        internal CheckBox Floors,Ceilings;
        internal System.Windows.Controls.ComboBox Area;
        internal FinishContourWindow():base("Обновить контуры отделки","")
        {
            Width=520;MinWidth=520;Height=420;MinHeight=420;ResizeMode=ResizeMode.NoResize;
            Floors=Check("Обновить полы",true);Ceilings=Check("Обновить потолки",true);
            Area=Choice("Область обработки",new[]{new Pick(2,"Все объекты в проекте"),new Pick(1,"На активном виде"),new Pick(0,"Выбранные")},2);
            Note("Ручные изменения контура пропадут. Новый контур будет полностью соответствовать границам связанного помещения.");
            RunButton.Content="Обновить";
            Validate=()=>{if(Floors.IsChecked!=true&&Ceilings.IsChecked!=true)throw new ArgumentException("Выберите полы или потолки.");};
        }
    }
    [Transaction(TransactionMode.Manual)]
    public sealed class UpdateFinishContoursCommand:ToolCommand
    {
        protected override Result Run()
        {
            var window=new FinishContourWindow();if(!window.Show(Owner))return Result.Cancelled;
            bool floors=window.Floors.IsChecked==true,ceilings=window.Ceilings.IsChecked==true;
            Func<Element,bool> eligible=e=>floors&&e is Floor&&FinishOwnership.ReadKind(e)=="Floor"||ceilings&&e is Ceiling&&FinishOwnership.ReadKind(e)=="Ceiling";
            int scope=(int)ToolWindow.Id(window.Area);
            if(scope==1&&!FilteredElementCollector.IsViewValidForElementIteration(Doc,Doc.ActiveView.Id))throw new InvalidOperationException("На этом виде нельзя получить элементы модели.");
            var elements=scope==0?Selected(eligible,"Выберите полы и потолки, созданные плагином."):Scope(scope,eligible);
            var issues=new List<string>();int changed=0,same=0;
            foreach(var element in elements)
            {
                try
                {
                    var room=FinishGeometry.RoomFor(element);var id=element is Floor floor?floor.SketchId:((Ceiling)element).SketchId;
                    var sketch=Doc.GetElement(id) as Sketch;if(sketch==null)throw new InvalidOperationException("Эскиз элемента отсутствует.");
                    var plane=sketch.SketchPlane.GetPlane();if(Math.Abs(plane.Normal.Z)<1-1e-9)throw new InvalidOperationException("Наклонный эскиз не поддерживается.");
                    var desired=FinishGeometry.RoomLoops(room,plane.Origin.Z);
                    if(sketch.Profile.Size==desired.Count&&FinishGeometry.Same(Profile(sketch),desired.SelectMany(l=>l))){same++;continue;}
                    if(element is Floor shape&&ElementIds.ShapeEditor(shape)!=null&&ElementIds.ShapeEditor(shape).IsEnabled)throw new InvalidOperationException("У пола изменена форма поверхности. Контур пропущен.");
                    Replace(element,sketch,desired);changed++;
                }
                catch(Autodesk.Revit.Exceptions.RegenerationFailedException){throw;}
                catch(Exception ex){issues.Add("ID "+element.Id.GetIdValue()+" · "+element.Name+": "+ex.Message);}
            }
            Report("Обновить контуры отделки","Обновлено: "+changed+". Контур уже актуален: "+same+". Пропущено: "+issues.Count+".",issues);return Result.Succeeded;
        }
        private static List<Curve> Profile(Sketch sketch)=>sketch.Profile.Cast<CurveArray>().SelectMany(a=>a.Cast<Curve>()).ToList();
        private void Replace(Element element,Sketch sketch,IList<CurveLoop> desired)
        {
            var old=Profile(sketch);var ids=old.Select(c=>c.Reference?.ElementId??ElementId.InvalidElementId).Distinct().ToList();
            if(ids.Count==0||ids.Any(id=>!(Doc.GetElement(id) is ModelCurve)))throw new InvalidOperationException("Не удалось определить линии эскиза.");
            if(sketch.GetAllElements().Select(Doc.GetElement).OfType<ModelCurve>().Any(c=>!ids.Contains(c.Id)))throw new InvalidOperationException("Эскиз содержит дополнительные линии или уклон. Требуется ручная правка.");
            using(var group=new TransactionGroup(Doc,"ARV — обновить контур "+element.Id))
            {
                group.Start();
                using(var scope=new SketchEditScope(Doc,"ARV — контур отделки"))
                {
                    if(!scope.IsSketchEditingSupported(sketch.Id))throw new InvalidOperationException("Revit не разрешает изменение этого эскиза.");
                    scope.Start(sketch.Id);
                    try
                    {
                        using(var transaction=new Transaction(Doc,"ARV — линии контура"))
                        {
                            transaction.Start();var removed=Doc.Delete(ids);
                            if(removed.Contains(element.Id))throw new InvalidOperationException("Замена линий затрагивает сам элемент. Изменения отменены.");
                            foreach(var curve in desired.SelectMany(l=>l))Doc.Create.NewModelCurve(curve,sketch.SketchPlane);
                            Doc.Regenerate();RevitSupport.Commit(transaction);
                        }
                        var failures=new SketchFailures();scope.Commit(failures);
                        if(failures.Errors.Count>0)throw new InvalidOperationException(string.Join("; ",failures.Errors));
                    }
                    catch{if(scope.IsActive)scope.Cancel();throw;}
                }
                var current=Doc.GetElement(sketch.Id) as Sketch;
                if(current==null||current.Profile.Size!=desired.Count||!FinishGeometry.Same(Profile(current),desired.SelectMany(l=>l)))throw new InvalidOperationException("Revit не подтвердил новый контур.");
                if(group.Assimilate()!=TransactionStatus.Committed)throw new InvalidOperationException("Обновление контура отменено Revit.");
            }
        }
        private sealed class SketchFailures:IFailuresPreprocessor
        {
            internal readonly List<string> Errors=new List<string>();
            public FailureProcessingResult PreprocessFailures(FailuresAccessor accessor)
            {
                foreach(var failure in accessor.GetFailureMessages())if(failure.GetSeverity()==FailureSeverity.Error)Errors.Add(failure.GetDescriptionText());
                return Errors.Count>0?FailureProcessingResult.ProceedWithRollBack:FailureProcessingResult.Continue;
            }
        }
    }
    [Transaction(TransactionMode.Manual)]
    public sealed class CheckFinishWallsCommand:ColoringBase
    {
        protected override Result Run()
        {
            Active=Doc.ActiveView;if(Active.IsTemplate||!Active.AreGraphicsOverridesAllowed()||!FilteredElementCollector.IsViewValidForElementIteration(Doc,Active.Id))throw new InvalidOperationException("Откройте графический вид модели.");
            var walls=new FilteredElementCollector(Doc,Active.Id).OfClass(typeof(Wall)).Cast<Wall>().Where(w=>new[]{"Wall","Wall.Rough","Plinth"}.Contains(FinishOwnership.ReadKind(w))).ToList();
            var bad=new List<ElementId>();var rows=new List<FinishWallIssue>();int checkedCount=0;
            foreach(var wall in walls)
            {
                Room room=null;string issue=null;
                try{room=FinishGeometry.RoomFor(wall);if(!FinishGeometry.WallMatches(wall,room))issue="Не соответствует границе помещения.";checkedCount++;}
                catch(Exception ex){issue=ex.Message;}
                if(issue==null)continue;
                if(room!=null&&issue=="Не соответствует границе помещения.")bad.Add(wall.Id);
                string key=room==null?"Помещение недоступно":"Помещение "+room.Number+" · "+room.Name+" · ID "+room.Id.GetIdValue();
                rows.Add(new FinishWallIssue{RoomLabel=key,ElementId=wall.Id.GetIdValue(),ElementName=wall.Name,Reason=issue});
            }
            string purpose="wall-outlines:"+Active.UniqueId;
            var legacy=Active.GetFilters().Select(Doc.GetElement).OfType<SelectionFilterElement>().Where(f=>FinishFilterOwnership.HasPurpose(f,purpose)).ToList();
            using(var transaction=new Transaction(Doc,"ARV — проверка стен и плинтусов"))
            {
                transaction.Start();
                foreach(var filter in legacy)Active.RemoveFilter(filter.Id);
                FinishWallGraphics.Apply(Active,bad);
                RevitSupport.Commit(transaction);
            }
            var summary="Проверено: "+checkedCount+". Не соответствует: "+bad.Count+". Проблемных элементов: "+rows.Count+". Допуск: 1 мм.";
            new FinishWallsReportWindow(summary,rows).Show(Owner);return Result.Succeeded;
        }
    }
}
