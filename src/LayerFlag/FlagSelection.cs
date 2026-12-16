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
using Autodesk.Revit.UI;
using Autodesk.Revit.UI.Selection;
namespace ARV.LayerFlag
{
    internal sealed class HostFilter : ISelectionFilter
    {
        private readonly ArvId? categoryId;
        private readonly bool horizontal;
        private readonly View view;
        private readonly Dictionary<ArvId,bool> cut=new Dictionary<ArvId,bool>();
        public HostFilter(View active,Element first=null):this(first?.Category?.Id.GetIdValue()){view=active;horizontal=first is Floor||first is RoofBase;}
        public HostFilter(ArvId? lockedCategory = null) { categoryId = lockedCategory; }
        public HostFilter(Element first) { categoryId = first.Category.Id.GetIdValue(); horizontal = first is Floor || first is RoofBase; }
        public static bool SameGroup(Element first, Element next) => (first is Floor || first is RoofBase) ? next is Floor || next is RoofBase : first is Wall ? next is Wall : first is Ceiling && next is Ceiling;
        public bool AllowElement(Element element) => !(element is RevitLinkInstance) && LayerGeometry.Supported(element) && element.Category != null
            && (!categoryId.HasValue || (horizontal ? element is Floor || element is RoofBase : element.Category.Id.GetIdValue() == categoryId.Value))&&IsCut(element);
        private bool IsCut(Element element)
        {if(view==null)return true;bool value;if(!cut.TryGetValue(element.Id.GetIdValue(),out value)){value=FlagCutVisibility.IsCut(element,view);cut[element.Id.GetIdValue()]=value;}return value;}
        // ObjectType.Element проверяет AllowElement. Грани и элементы связей не выбираются.
        public bool AllowReference(Reference reference, XYZ point) => false;
    }
    internal static class FlagSelection
    {
        public static List<FlagSource> Pick(UIDocument ui)
        {
            ui.Selection.SetElementIds(new ElementId[0]);
            try
            {
                var firstFilter=new HostFilter(ui.Document.ActiveView);
                var first = ui.Selection.PickObject(ObjectType.Element, firstFilter, "Выберите элемент, пересекаемый плоскостью текущего вида");
                var element = ui.Document.GetElement(first.ElementId);
                if (!firstFilter.AllowElement(element)) throw new InvalidOperationException("Элемент должен пересекаться плоскостью текущего вида.");
                var filter = new HostFilter(ui.Document.ActiveView,element);
                var references = ui.Selection.PickObjects(ObjectType.Element, filter,
                    "Добавьте элементы текущей модели. «Готово» — подтвердить выбор, Esc — отменить", new List<Reference> { first });
                var result = new List<FlagSource>();
                foreach (var reference in references)
                {
                    var selected = ui.Document.GetElement(reference.ElementId);
                    if (!filter.AllowElement(selected) || !HostFilter.SameGroup(element, selected))
                        throw new InvalidOperationException("Можно объединять кровли с перекрытиями, отдельно стены или отдельно потолки текущей модели.");
                    var source = new FlagSource(ui.Document, selected);
                    if (!result.Any(existing => existing.Key == source.Key)) result.Add(source);
                }
                return result;
            }
            catch (Autodesk.Revit.Exceptions.OperationCanceledException) { return new List<FlagSource>(); }
        }
    }
}
