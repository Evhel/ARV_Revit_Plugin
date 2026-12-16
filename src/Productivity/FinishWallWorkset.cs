using System;
using System.Linq;
using Autodesk.Revit.DB;

namespace ARV.Productivity
{
    internal static class FinishWallWorkset
    {
        internal const string Name = "##_Отделка стен";

        internal static WorksetId Find(Document document)
        {
            if (!document.IsWorkshared)
                return null;
            using (var collector = new FilteredWorksetCollector(document))
            {
                var workset = collector.OfKind(WorksetKind.UserWorkset).ToWorksets()
                    .FirstOrDefault(w => string.Equals(w.Name, Name, StringComparison.Ordinal));
                return workset?.Id;
            }
        }

        internal static void Assign(Wall wall, WorksetId workset)
        {
            if (workset == null) return;
            var parameter = wall.get_Parameter(BuiltInParameter.ELEM_PARTITION_PARAM);
            if (parameter == null || parameter.IsReadOnly || parameter.StorageType != StorageType.Integer)
                throw new InvalidOperationException("Не удалось назначить рабочий набор «" + Name + "»: параметр стены недоступен.");
            if (parameter.AsInteger() != workset.IntegerValue && !parameter.Set(workset.IntegerValue))
                throw new InvalidOperationException("Не удалось записать рабочий набор «" + Name + "».");
            if (wall.WorksetId.IntegerValue != workset.IntegerValue)
                throw new InvalidOperationException("Стена не перешла в рабочий набор «" + Name + "».");
        }
    }
}
