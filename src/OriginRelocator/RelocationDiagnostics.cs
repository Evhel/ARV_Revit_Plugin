using ARV.Common;
#if REVIT2024
using ArvId = System.Int64;
#else
using ArvId = System.Int32;
#endif
using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
namespace Arv.OriginRelocator
{
    internal sealed partial class RelocationReport
    {
        public readonly List<string> Issues = new List<string>();
        private readonly HashSet<string> issueKeys = new HashSet<string>();
        private Dictionary<ArvId,string> sheetNumbers = new Dictionary<ArvId,string>();
        public string SheetNumber(ElementId id) { string number; return sheetNumbers.TryGetValue(id.GetIdValue(), out number) ? number : "не определён (ID " + id.GetIdValue() + ")"; }
        private readonly Dictionary<ArvId,string> contexts = new Dictionary<ArvId,string>();
        public readonly List<string> CommittedStages = new List<string>();
        public string CurrentStage;
        public bool KeptChanges = false;
        public void AddIssue(ElementId id, string stage, string message)
        {
            string key = (id == null ? stage : id.GetIdValue().ToString()) + "|" + message;
            if (!issueKeys.Add(key)) return;
            string context;
            if (id == null || !contexts.TryGetValue(id.GetIdValue(), out context)) context = id == null ? "" : "ID: " + id.GetIdValue();
            string line = stage + (context.Length == 0 ? "" : " / " + context) + ": " + message;
            Issues.Add(line); Lines.Add("ОШИБКА / " + line);
        }
        public void CaptureContexts(Document doc, RelocationPlan plan)
        {
            var sheets = new FilteredElementCollector(doc).OfClass(typeof(ViewSheet)).Cast<ViewSheet>().ToDictionary(s => s.Id.GetIdValue(), s => s.SheetNumber);
            sheetNumbers = sheets;
            var placed = new Dictionary<ArvId,HashSet<string>>();
            foreach (var port in new FilteredElementCollector(doc).OfClass(typeof(Viewport)).Cast<Viewport>())
            {
                string number;
                if (!sheets.TryGetValue(port.SheetId.GetIdValue(), out number)) continue;
                HashSet<string> numbers;
                if (!placed.TryGetValue(port.ViewId.GetIdValue(), out numbers)) placed[port.ViewId.GetIdValue()] = numbers = new HashSet<string>();
                numbers.Add(number);
            }
            // An annotation in a primary view can also appear in placed dependent views.
            foreach (var entry in placed.ToList())
            {
                var view = doc.GetElement(ARV.Common.ElementIds.Create(entry.Key)) as View;
                if (view == null) continue;
                var parent = view.GetPrimaryViewId();
                if (parent == ElementId.InvalidElementId) continue;
                HashSet<string> numbers;
                if (!placed.TryGetValue(parent.GetIdValue(), out numbers)) placed[parent.GetIdValue()] = numbers = new HashSet<string>();
                numbers.UnionWith(entry.Value);
            }
            foreach (ArvId id in plan.OriginalIds.Concat(new FilteredElementCollector(doc).WhereElementIsNotElementType().Cast<Element>().Where(e => e.ViewSpecific).Select(e => e.Id.GetIdValue())).Distinct())
            {
                var element = doc.GetElement(ARV.Common.ElementIds.Create(id));
                if (element == null) continue;
                string context = RelocationReport.Describe(element);
                var port = element as Viewport;
                ArvId owner = port != null ? port.SheetId.GetIdValue() : element is View ? id : element.OwnerViewId.GetIdValue();
                string number;
                if (sheets.TryGetValue(owner, out number)) context += "; лист № " + number;
                else
                {
                    var view = doc.GetElement(ARV.Common.ElementIds.Create(owner)) as View;
                    if (view != null) context += "; вид «" + view.Name + "»";
                    HashSet<string> numbers;
                    if (placed.TryGetValue(owner, out numbers)) context += "; листы № " + string.Join(", ", numbers.OrderBy(n => n, StringComparer.CurrentCultureIgnoreCase));
                }
                contexts[id] = context;
            }
        }
        public string IssueList() { return string.Join("\n\n", Issues.Select((text,index) => (index+1) + ". " + text)); }
    }
}
