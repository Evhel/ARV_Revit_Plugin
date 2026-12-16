#if REVIT2024
using ArvId = System.Int64;
#else
using ArvId = System.Int32;
#endif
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
    public sealed class FloorScheduleCommand:ToolCommand
    {
        private static bool IsFloor(Element e)=>e is Floor&&e.Category?.Id.GetIdValue()==(int)BuiltInCategory.OST_Floors;
        protected override Result Run()
        {
            var floors=new FilteredElementCollector(Doc).OfClass(typeof(Floor)).OfCategory(BuiltInCategory.OST_Floors).Cast<Floor>().ToList();
            if(floors.Count==0){Report("ВО_Полы","В проекте нет перекрытий.");return Result.Cancelled;}
            var sources=new Dictionary<string,WFParameter>();var targets=new Dictionary<string,WFParameter>();
            var descriptors=new Dictionary<ArvId,WFParameter>();
            foreach(var floor in floors)foreach(Parameter p in floor.Parameters)
            {
                if(!(p.Element is Floor)||p.Definition==null||p.StorageType==StorageType.None)continue;
                WFParameter choice;
                if(!descriptors.TryGetValue(p.Id.GetIdValue(),out choice))
                {
                    choice=new WFParameter{Key=WallFinishParameters.Key(p),Name=p.Definition.Name};
                    descriptors.Add(p.Id.GetIdValue(),choice);
                }
                sources[choice.Key]=choice;
                // Eligibility is checked across instances, not assumed from a sample floor.
                if(p.StorageType==StorageType.String&&!targets.ContainsKey(choice.Key)&&!p.IsReadOnly)targets[choice.Key]=choice;
            }
            var levels=new FilteredElementCollector(Doc).OfClass(typeof(Level)).Cast<Level>().OrderBy(l=>l.Elevation).ToList();
            var catalog=new FloorScheduleCatalog{Sources=sources.Values.OrderBy(p=>p.Name,StringComparer.CurrentCultureIgnoreCase).ToList(),Targets=targets.Values.OrderBy(p=>p.Name,StringComparer.CurrentCultureIgnoreCase).ToList(),Levels=levels.Select(l=>new WFChoice{Uid=l.UniqueId,Name=l.Name}).ToList()};
            var window=new FloorScheduleWindow(catalog);if(!window.Show(Owner))return Result.Cancelled;var options=window.Options;
            var levelId=levels.FirstOrDefault(l=>l.UniqueId==options.LevelUid)?.Id;
            var selected=options.Scope==1?Selected(IsFloor,"Выберите перекрытия и нажмите «Готово»."):floors.Where(f=>options.Scope==0||levelId!=null&&f.LevelId==levelId).Cast<Element>().ToList();
            var inputs=selected.Select(e=>new FloorNumberItem{Id=e.UniqueId,Type=e.GetTypeId().GetIdValue().ToString(),Number=RevitSupport.Text(WallFinishParameters.Find(e,options.Source.Key,options.Source.Name))}).ToList();
            var lists=FloorNumberLists.Build(inputs);
            // Empty sources are outside the operation, even when other floors of this type have numbers.
            selected=selected.Where(e=>lists.ContainsKey(e.UniqueId)).ToList();
            if(selected.Count==0)return Result.Succeeded;
            return Batch("ВО_Полы",selected,e=>
            {
                string text=lists[e.UniqueId];
                var target=WallFinishParameters.Find(e,options.Target.Key,options.Target.Name);
                if(target==null||target.IsReadOnly||target.StorageType!=StorageType.String)throw new InvalidOperationException("Целевой параметр экземпляра отсутствует, заблокирован или не является текстовым.");
                if(target.AsString()!=text&&!target.Set(text))throw new InvalidOperationException("Не удалось записать список номеров.");
                if(target.AsString()!=text)throw new InvalidOperationException("Revit не сохранил список номеров.");
                // Only text parameters are changed; outer Transaction.Commit regenerates the model once.
            },regenerateAfterItem:false);
        }
    }
}