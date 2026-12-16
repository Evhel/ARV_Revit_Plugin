using System;
using System.Linq;
using System.Windows.Interop;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using ARV.Common;
namespace ARV.Productivity
{
    [Transaction(TransactionMode.Manual)]
    public sealed class DeleteFiltersCommand:ToolCommand
    {
        protected override Result Run()
        {
            var filters=new FilteredElementCollector(Doc).OfClass(typeof(FilterElement)).Cast<FilterElement>()
                .OrderBy(f=>f.Name,Algorithms.NameComparer).ThenBy(f=>f.Id.GetIdValue()).ToList();
            var window=new DeleteFiltersWindow(filters.Select(f=>new FilterChoice{Id=f.Id.GetIdValue(),Name=f.Name}).ToList());
            new WindowInteropHelper(window){Owner=Owner};
            if(window.ShowDialog()!=true)return Result.Cancelled;
            var selected=filters.Where(f=>window.SelectedIds.Contains(f.Id.GetIdValue())).Cast<Element>().ToList();
            return Batch("Удалить фильтры",selected,e=>{
                var id=e.Id;Doc.Delete(id);
                if(Doc.GetElement(id)!=null)throw new InvalidOperationException("Фильтр не удалён.");
            });
        }
    }
}
