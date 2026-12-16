using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using Autodesk.Revit.UI.Selection;
using ARV.Common;

namespace ARV.Productivity
{
    internal sealed class ElementFilter : ISelectionFilter
    {
        private readonly Func<Element,bool> predicate;
        internal ElementFilter(Func<Element,bool> p){predicate=p;}
        public bool AllowElement(Element e)=>predicate(e);
        public bool AllowReference(Reference r,XYZ p)=>false;
    }
    public abstract class ToolCommand : IExternalCommand
    {
        protected UIDocument Ui;protected Document Doc;protected IntPtr Owner;protected UIApplication App;
        protected readonly List<string> Warnings=new List<string>();
        public Result Execute(ExternalCommandData data,ref string message,ElementSet elements)
        {
            try {if(!RevitSupport.TryProject(data,out Ui,out Doc))return Result.Cancelled;App=data.Application;Owner=App.MainWindowHandle;return Run();}
            catch(Autodesk.Revit.Exceptions.OperationCanceledException){return Result.Cancelled;}
            catch(Exception ex){message=ex.Message;return Result.Failed;}
        }
        protected abstract Result Run();
        protected List<Element> Selected(Func<Element,bool> predicate,string prompt)
        {
            var selected=Ui.Selection.GetElementIds().Select(Doc.GetElement).Where(e=>e!=null&&predicate(e)).ToList();
            return selected.Count>0?selected:Ui.Selection.PickObjects(ObjectType.Element,new ElementFilter(predicate),prompt).Select(Doc.GetElement).ToList();
        }
        protected List<Element> Scope(int scope,Func<Element,bool> predicate)
        {
            if(scope==0)return Ui.Selection.GetElementIds().Select(Doc.GetElement).Where(e=>e!=null&&predicate(e)).ToList();
            var collector=scope==1?new FilteredElementCollector(Doc,Doc.ActiveView.Id):new FilteredElementCollector(Doc);
            return collector.WhereElementIsNotElementType().Where(e=>predicate(e)).OrderBy(e=>e.Id.GetIdValue()).ToList();
        }
        protected ComboScope ScopeOptions(ToolWindow window,int defaultScope=1)
        {return new ComboScope(window.Choice("Область обработки",new[]{new Pick(0,"Выбранные элементы"),new Pick(1,"Активный вид"),new Pick(2,"Весь проект")},defaultScope));}
        protected int ChooseScope(string title)
        {
            var dialog=new TaskDialog(title){MainInstruction="Область обработки",CommonButtons=TaskDialogCommonButtons.Cancel};
            dialog.AddCommandLink(TaskDialogCommandLinkId.CommandLink1,"Выбранные элементы");dialog.AddCommandLink(TaskDialogCommandLinkId.CommandLink2,"Активный вид");dialog.AddCommandLink(TaskDialogCommandLinkId.CommandLink3,"Весь проект");
            var result=dialog.Show();return result==TaskDialogResult.CommandLink1?0:result==TaskDialogResult.CommandLink2?1:result==TaskDialogResult.CommandLink3?2:-1;
        }
        protected virtual void ConfigureFailures(Transaction transaction){}
        protected Result Batch(string title,IEnumerable<Element> elements,Action<Element> action,bool silentSuccess=false,bool regenerateAfterItem=true)
        {
            if(!elements.Any()){Report(title,"В выбранной области нет подходящих элементов.");return Result.Cancelled;}
            var report=new List<string>();int count=0;
            using(var transaction=new Transaction(Doc,"ARV — "+title))
            {
                transaction.Start();ConfigureFailures(transaction);
                foreach(var e in elements)
                {
                    string label=e.Id+" · "+e.Name;
                    using(var item=new SubTransaction(Doc))
                    {
                        item.Start();
                        try {action(e);if(regenerateAfterItem)Doc.Regenerate();if(item.Commit()!=TransactionStatus.Committed)throw new InvalidOperationException("Revit отклонил операцию.");count++;}
                        catch(Autodesk.Revit.Exceptions.RegenerationFailedException){throw;}
                        catch(Exception ex){if(item.GetStatus()==TransactionStatus.Started)item.RollBack();report.Add(label+": "+ex.Message);}
                    }
                }
                RevitSupport.Commit(transaction);
            }
            if(!silentSuccess||report.Count>0||Warnings.Count>0)Report(title,"Обработано: "+count+". Пропущено: "+report.Count+".",report.Concat(Warnings));return Result.Succeeded;
        }
        protected void Report(string title,string summary,IEnumerable<string> rows=null)
        {
            ReportUi.Show(Owner,title,summary,rows);
        }
        protected static List<Pick> Types<T>(Document doc,Func<T,bool> predicate=null) where T:Element
        {return new FilteredElementCollector(doc).OfClass(typeof(T)).Cast<T>().Where(e=>predicate==null||predicate(e)).OrderBy(e=>e.Name,StringComparer.CurrentCultureIgnoreCase).Select(e=>new Pick(e.Id.GetIdValue(),e is FamilySymbol f?f.FamilyName+" : "+f.Name:e.Name)).ToList();}
        protected static bool Model(Element e)=>!(e is ElementType)&&!e.ViewSpecific&&e.Category?.CategoryType==CategoryType.Model&&!(e is RevitLinkInstance);
        protected static void Set(Parameter p,int value){if(p==null||p.IsReadOnly||p.StorageType!=StorageType.Integer)throw new InvalidOperationException("Параметр недоступен.");if(p.AsInteger()!=value&&!p.Set(value))throw new InvalidOperationException("Параметр не записан.");}
        protected static void Set(Parameter p,double value){if(p==null||p.IsReadOnly||p.StorageType!=StorageType.Double)throw new InvalidOperationException("Параметр недоступен.");if(Math.Abs(p.AsDouble()-value)>1e-8&&!p.Set(value))throw new InvalidOperationException("Параметр не записан.");}
        protected static double Feet(double mm)=>mm/304.8;
        protected static IList<CurveLoop> RoomLoops(Autodesk.Revit.DB.Architecture.Room room)
        {
            using(var options=new SpatialElementBoundaryOptions{SpatialElementBoundaryLocation=SpatialElementBoundaryLocation.Finish})
            {
                var boundaries=room.GetBoundarySegments(options);if(boundaries==null||boundaries.Count==0)throw new InvalidOperationException("У помещения нет замкнутых границ.");
                return boundaries.Select(b=>CurveLoop.Create(b.Select(s=>s.GetCurve()).ToList())).ToList();
            }
        }
        protected static string UniqueName(string wanted,HashSet<string> names)
        {string name=wanted;for(int n=2;!names.Add(name);n++)name=wanted+" ("+n+")";return name;}
    }
    public sealed class ComboScope
    {
        private readonly System.Windows.Controls.ComboBox box;internal ComboScope(System.Windows.Controls.ComboBox b){box=b;}
        internal int Value=>(int)ToolWindow.Id(box);
    }
}
