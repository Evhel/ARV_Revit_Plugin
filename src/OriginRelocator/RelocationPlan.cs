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
using Autodesk.Revit.DB.Architecture;

namespace Arv.OriginRelocator
{
    internal sealed class RelocationPlan
    {
        public readonly List<ElementState> Models = new List<ElementState>();
        public readonly List<ElementId> ModelRoots = new List<ElementId>();
        public readonly List<ElementState> Annotations = new List<ElementState>();
        public readonly List<ViewState> Views = new List<ViewState>();
        public readonly List<ElementId> ElevationMarkers = new List<ElementId>();
        public readonly Dictionary<ArvId, ArvId> Parent = new Dictionary<ArvId, ArvId>();
        public readonly Dictionary<ArvId, bool> Pins = new Dictionary<ArvId, bool>();
        public readonly List<ElementState> Stationary = new List<ElementState>();
        public readonly Dictionary<ArvId, Transform> LinkTransforms = new Dictionary<ArvId, Transform>();
        public readonly HashSet<ArvId> OriginalIds = new HashSet<ArvId>();
        public readonly Dictionary<ArvId, string> OriginalDescriptions = new Dictionary<ArvId, string>();
        public readonly HashSet<ArvId> AnnotationViewIds = new HashSet<ArvId>();
        public readonly List<ElementId> SectionBoxes = new List<ElementId>();
        public readonly Dictionary<ArvId, BoundingBoxXYZ> BoxesBefore = new Dictionary<ArvId, BoundingBoxXYZ>();
        public readonly Dictionary<ArvId, ElementState> MarkerStates = new Dictionary<ArvId, ElementState>();
        public readonly Dictionary<ArvId, XYZ> ViewportCenters = new Dictionary<ArvId, XYZ>();
        public readonly List<ElementState> SheetStates = new List<ElementState>();
        public readonly Dictionary<ArvId, ViewportLabelState> ViewportLabels = new Dictionary<ArvId, ViewportLabelState>();
        public readonly List<ViewGraphicState> ViewGraphics = new List<ViewGraphicState>();
        public readonly List<ArvId> BlockedLinkGroups = new List<ArvId>();
        public readonly HashSet<ArvId> Excluded = new HashSet<ArvId>();
        public readonly Dictionary<ArvId, ElementId> SectionViewElements = new Dictionary<ArvId, ElementId>();
        public readonly Dictionary<ArvId, double> LevelElevations = new Dictionary<ArvId, double>();
        public readonly Dictionary<ArvId, bool> LevelPins = new Dictionary<ArvId, bool>();

        public static bool IsModelView(View v)
        { return !v.IsTemplate && (v is ViewPlan || v is ViewSection); }

        public static RelocationPlan Create(Document doc, RelocationReport report)
        {
            RelocationPlan plan = new RelocationPlan();
            List<Element> all = CollectProjectElements(doc, report);
            foreach (Element e in all)
            {
                Workset workset = doc.GetWorksetTable().GetWorkset(e.WorksetId);
                plan.OriginalIds.Add(e.Id.GetIdValue());
                plan.OriginalDescriptions[e.Id.GetIdValue()] = DescribeOriginal(e, workset);
            }
            foreach (Level level in all.OfType<Level>())
            {
                plan.LevelElevations[level.Id.GetIdValue()] = level.ProjectElevation;
                plan.LevelPins[level.Id.GetIdValue()] = level.Pinned;
            }
            HashSet<ArvId> stationary = new HashSet<ArvId>();
            foreach (Element e in all)
            {
                bool link = IsStationaryElement(e);
                if (!link) continue;
                stationary.Add(e.Id.GetIdValue());
                ElementState state = ElementState.Capture(e);
                if (state != null) plan.Stationary.Add(state);
                RevitLinkInstance revit = e as RevitLinkInstance;
                ImportInstance import = e as ImportInstance;
                if (revit != null) plan.LinkTransforms[e.Id.GetIdValue()] = revit.GetTransform();
                if (import != null) plan.LinkTransforms[e.Id.GetIdValue()] = import.GetTransform();
            }

            // Explicit ownership is stronger than the general logical-child API.
            foreach (Element e in all)
            {
                if (e.GroupId != ElementId.InvalidElementId) plan.SetParent(e.Id, e.GroupId);
                Group group = e as Group;
                if (group != null)
                {
                    foreach (ElementId member in group.GetMemberIds()) plan.SetParent(member, group.Id);
                    if (group.IsAttached) plan.SetParent(group.Id, group.AttachedParentId);
                }
                if (e.AssemblyInstanceId != ElementId.InvalidElementId) plan.SetParent(e.Id, e.AssemblyInstanceId);
                FamilyInstance family = e as FamilyInstance;
                if (family != null)
                {
                    if (family.SuperComponent != null) plan.SetParent(e.Id, family.SuperComponent.Id);
                    else if (family.Host != null && !(family.Host is Level) && !stationary.Contains(family.Host.Id.GetIdValue()))
                        plan.SetParent(e.Id, family.Host.Id);
                }
                MultiSegmentGrid chain = e as MultiSegmentGrid;
                if (chain != null) foreach (ElementId child in chain.GetGridIds()) plan.SetParent(child, chain.Id);
                Sketch sketch = e as Sketch;
                if (sketch != null)
                {
                    foreach (ElementId child in sketch.GetAllElements()) plan.SetParent(child, sketch.OwnerId);
                    plan.Excluded.Add(sketch.Id.GetIdValue());
                }
                Stairs stairs = e as Stairs;
                if (stairs != null)
                {
                    if (stairs.MultistoryStairsId != ElementId.InvalidElementId) plan.SetParent(stairs.Id, stairs.MultistoryStairsId);
                    foreach (ElementId child in stairs.GetStairsRuns().Concat(stairs.GetStairsLandings())
                        .Concat(stairs.GetStairsSupports()).Concat(stairs.GetAssociatedRailings())) plan.SetParent(child, stairs.Id);
                }
                MultistoryStairs multi = e as MultistoryStairs;
                if (multi != null) foreach (ElementId child in multi.GetAllStairsIds()) plan.SetParent(child, multi.Id);
                Railing railing = e as Railing;
                if (railing != null && railing.HasHost) plan.SetParent(railing.Id, railing.HostId);
                Wall wall = e as Wall;
                if (wall != null && wall.CurtainGrid != null)
                    foreach (ElementId child in wall.CurtainGrid.GetPanelIds().Concat(wall.CurtainGrid.GetMullionIds())
                        .Concat(wall.CurtainGrid.GetUGridLineIds()).Concat(wall.CurtainGrid.GetVGridLineIds()))
                        plan.SetParent(child, wall.Id);
                MultiReferenceAnnotation mra = e as MultiReferenceAnnotation;
                if (mra != null) { plan.SetParent(mra.TagId, mra.Id); plan.SetParent(mra.DimensionId, mra.Id); }
            }

            foreach (Element e in all)
            {
                if (stationary.Contains(e.Id.GetIdValue()) && e.GroupId != ElementId.InvalidElementId)
                    plan.BlockedLinkGroups.Add(e.GroupId.GetIdValue());
                if (stationary.Contains(e.Id.GetIdValue()) || !CandidateModel(e, plan.Excluded)) continue;
                ElementState s = ElementState.Capture(e);
                if (s == null)
                { report.Lines.Add("Без размещённой геометрии: " + RelocationReport.Describe(e)); continue; }
                plan.Models.Add(s);
            }
            // Logical children include generated reinforcement, openings, hosted geometry etc.
            // View-specific children are handled separately; analytical models follow their physical hosts.
            HashSet<ArvId> modelIds = new HashSet<ArvId>(plan.Models.Select(x => x.Id.GetIdValue()));
            foreach (ElementState s in plan.Models)
                foreach (ElementId child in doc.GetElement(s.Id).GetDependentElements(null))
                    if (modelIds.Contains(child.GetIdValue()) && child != s.Id &&
                        !plan.Parent.ContainsKey(child.GetIdValue()) && !plan.Ancestors(s.Id.GetIdValue()).Contains(child.GetIdValue()))
                        plan.SetParent(child, s.Id);
            foreach (ElementState s in plan.Models)
                if (!plan.Ancestors(s.Id.GetIdValue()).Any(modelIds.Contains)) plan.ModelRoots.Add(s.Id);

            List<View> views = all.OfType<View>().Where(IsModelView).ToList();
            foreach (View v in views) if (v.CropBox != null) plan.Views.Add(new ViewState(v));
            CollectSectionViewElements(doc, all, views, plan, report);
            CollectViewGraphics(doc, all, views, plan, report);
            foreach (ElevationMarker marker in all.OfType<ElevationMarker>())
                {
                plan.ElevationMarkers.Add(marker.Id);
                ElementState state = ElementState.Capture(marker);
                if (state == null) throw new InvalidOperationException("Не читается положение фасадной марки " + marker.Id.GetIdValue());
                plan.MarkerStates.Add(marker.Id.GetIdValue(), state);
            }

            foreach (Viewport viewport in all.OfType<Viewport>())
            {
                plan.ViewportCenters[viewport.Id.GetIdValue()] = viewport.GetBoxCenter();
                plan.ViewportLabels[viewport.Id.GetIdValue()] = new ViewportLabelState(viewport);
                View v = doc.GetElement(viewport.ViewId) as View;
                if (v == null || v.IsTemplate) continue;
                if (!IsModelView(v))
                {
                    report.Lines.Add("Вид на листе оставлен: " + v.ViewType + " / " + v.Name);
                    // Locked 3D annotation planes require a separate camera workflow: never silently skip annotations.
                    if (v is View3D && all.Any(e => e.ViewSpecific && e.OwnerViewId == v.Id && IsAnnotation(e)))
                        throw new InvalidOperationException("На 3D-виде «" + v.Name +
                            "» есть аннотации. Первая версия переносит оформление планов, разрезов, фасадов и узлов; " +
                            "для аннотаций 3D-вида требуется отдельная поддержка.");
                    continue;
                }
                plan.AnnotationViewIds.Add(v.Id.GetIdValue());
                ElementId primary = v.GetPrimaryViewId();
                if (primary != ElementId.InvalidElementId) plan.AnnotationViewIds.Add(primary.GetIdValue());
            }
            // Ownerview filtering includes hidden annotations and avoids visibility-based omission.
            List<string> annotationIssues = new List<string>();
            foreach (Element e in all)
            {
                if (!IsAnnotation(e) || plan.Excluded.Contains(e.Id.GetIdValue())) continue;
                ElementId ownerId = AnnotationOwner(e);
                if (!plan.AnnotationViewIds.Contains(ownerId.GetIdValue())) continue;
                View owner = doc.GetElement(ownerId) as View;
                ElementState state = ElementState.Capture(e, owner, true);
                if (state != null) plan.Annotations.Add(state);
                else
                {
                    string category = e.Category == null ? "(нет)" :
                        e.Category.Name + " / " + e.Category.Id.GetIdValue() + " / " +
                        (Enum.GetName(typeof(BuiltInCategory), e.Category.Id.GetIdValue()) ?? "(неизвестная категория)");
                    string issue = RelocationReport.Describe(e) + " / категория: " + category +
                        " / вид: " + owner.Name + " (" + owner.Id.GetIdValue() + ")";
                    annotationIssues.Add(issue);
                    report.Lines.Add("НЕ ОПРЕДЕЛЕНО ПОЛОЖЕНИЕ ОФОРМЛЕНИЯ: " + issue);
                }
            }
            foreach (ElementState state in plan.Annotations.Where(s => doc.GetElement(s.Id) is Group))
            {
                Group group = (Group)doc.GetElement(state.Id);
                report.Lines.Add("ГРУППА ОФОРМЛЕНИЯ: " + group.Id.GetIdValue() + " / " + group.Name +
                    " / вид " + state.ViewId.GetIdValue() + " / членов " + group.GetMemberIds().Count +
                    " / присоединена " + group.IsAttached + " / основа " + group.AttachedParentId.GetIdValue());
            }
            if (annotationIssues.Count > 0)
                throw new InvalidOperationException("Не удалось определить положение оформления (" + annotationIssues.Count +
                    " элементов):\n" + string.Join("\n", annotationIssues.Take(5)) +
                    "\nПолный список записан в отчёт.");
            HashSet<ArvId> sheetIds = new HashSet<ArvId>(all.OfType<ViewSheet>().Select(s => s.Id.GetIdValue()));
            foreach (Element e in all.Where(e => e.ViewSpecific && sheetIds.Contains(e.OwnerViewId.GetIdValue()) && IsAnnotation(e)))
            {
                ElementState state = ElementState.Capture(e, doc.GetElement(e.OwnerViewId) as View, true);
                if (state != null) plan.SheetStates.Add(state);
            }
            foreach (View3D v in all.OfType<View3D>().Where(v => !v.IsTemplate && v.IsSectionBoxActive))
            { plan.SectionBoxes.Add(v.Id); plan.BoxesBefore[v.Id.GetIdValue()] = v.GetSectionBox(); }

            HashSet<ArvId> movable = new HashSet<ArvId>(plan.Models.Select(x => x.Id.GetIdValue())
                .Concat(plan.Annotations.Select(x => x.Id.GetIdValue()))
                .Concat(plan.ElevationMarkers.Select(x => x.GetIdValue()))
                .Concat(plan.Views.Select(x => x.Id.GetIdValue())).Concat(plan.ViewportCenters.Keys)
                .Concat(plan.SectionViewElements.Values.Select(x => x.GetIdValue()))
                .Concat(plan.ViewGraphics.Select(x => x.State.Id.GetIdValue())));
            foreach (ArvId id in movable) plan.Pins[id] = doc.GetElement(ARV.Common.ElementIds.Create(id)).Pinned;
            if (plan.BlockedLinkGroups.Any())
                throw new InvalidOperationException("Связь входит в группу: " + string.Join(", ", plan.BlockedLinkGroups.Distinct()) +
                    ". Перенос группы переместил бы связь. Исключите связь из группы перед запуском.");
            if (plan.ModelRoots.Count == 0) throw new InvalidOperationException("Не найдены размещённые элементы модели.");
            report.Lines.Add("Модель: " + plan.Models.Count + "; корни: " + plan.ModelRoots.Count +
                "; виды: " + plan.Views.Count + "; оформление: " + plan.Annotations.Count);
            foreach (ElementState s in plan.Models)
                report.Lines.Add((plan.ModelRoots.Contains(s.Id) ? "ПЕРЕНОС: " : "С ОСНОВОЙ: ") + RelocationReport.Describe(doc.GetElement(s.Id)));
            return plan;
        }

        private static void CollectSectionViewElements(Document doc, IList<Element> all,
            IEnumerable<View> views, RelocationPlan plan, RelocationReport report)
        {
            List<Element> viewers = all.Where(e => !(e is View) && e.Category != null &&
                e.Category.Id.GetIdValue() == (int)BuiltInCategory.OST_Viewers).Where(e =>
                {
                    Parameter reference = e.get_Parameter(BuiltInParameter.VIEWER_IS_REFERENCE);
                    return reference == null || reference.StorageType != StorageType.Integer || reference.AsInteger() == 0;
                }).ToList();
            ElementClassFilter viewFilter = new ElementClassFilter(typeof(View));
            Dictionary<ArvId, IList<ElementId>> dependencies = viewers.ToDictionary(e => e.Id.GetIdValue(),
                e => e.GetDependentElements(viewFilter));
            foreach (ViewSection view in views.OfType<ViewSection>())
            {
                List<Element> candidates = viewers.Where(e => dependencies[e.Id.GetIdValue()].Contains(view.Id)).ToList();
                // The view-name parameter is not localized. Names are never used to skip a view.
                if (candidates.Count != 1)
                {
                    List<Element> named = viewers.Where(e =>
                    {
                        Parameter name = e.get_Parameter(BuiltInParameter.VIEW_NAME);
                        string declared = name != null && name.StorageType == StorageType.String ? name.AsString() : e.Name;
                        return string.Equals(declared, view.Name, StringComparison.Ordinal);
                    }).ToList();
                    List<Element> typed = named.Where(e => e.GetTypeId() == view.GetTypeId()).ToList();
                    candidates = typed.Count > 0 ? typed : named;
                }
                if (candidates.Count == 1)
                {
                    plan.SectionViewElements[view.Id.GetIdValue()] = candidates[0].Id;
                    report.Lines.Add("ОБОЗНАЧЕНИЕ ВИДА: " + view.Id.GetIdValue() + " / " + view.Name +
                        " -> " + candidates[0].Id.GetIdValue());
                }
                else
                    report.Lines.Add("ОБОЗНАЧЕНИЕ ВИДА НЕ ОПРЕДЕЛЕНО: " + view.Id.GetIdValue() + " / " + view.Name +
                        " / кандидаты: " + string.Join(", ", candidates.Select(e => e.Id.GetIdValue())));
            }
        }


        private static void CollectViewGraphics(Document doc, IList<Element> all, IList<View> views,
            RelocationPlan plan, RelocationReport report)
        {
            HashSet<ArvId> allowed = new HashSet<ArvId>(all.Select(e => e.Id.GetIdValue()));
            HashSet<ArvId> canonical = new HashSet<ArvId>(plan.SectionViewElements.Values.Select(id => id.GetIdValue()));
            HashSet<ArvId> references = new HashSet<ArvId>();
            foreach (View owner in views)
            {
                foreach (ElementId id in owner.GetReferenceSections().Concat(owner.GetReferenceCallouts()).Concat(owner.GetReferenceElevations()))
                {
                    if (!allowed.Contains(id.GetIdValue())) continue;
                    Element element = doc.GetElement(id);
                    View actualOwner = doc.GetElement(element.OwnerViewId) as View;
                    View host = actualOwner != null && IsModelView(actualOwner) ? actualOwner : owner;
                    if (!references.Add(id.GetIdValue())) continue;
                    ViewGraphicState state = new ViewGraphicState(element, host, true);
                    plan.ViewGraphics.Add(state);
                    report.Lines.Add("ОПОРНОЕ ОБОЗНАЧЕНИЕ: " + id.GetIdValue() + " / родитель " + host.Id.GetIdValue() +
                        " / целевой вид " + state.ReferencedView.GetIdValue());
                }
                using (FilteredElementCollector visible = new FilteredElementCollector(doc, owner.Id))
                {
                    foreach (ElementId id in visible.OfCategory(BuiltInCategory.OST_Viewers).ToElementIds())
                    {
                        if (!allowed.Contains(id.GetIdValue()) || !canonical.Contains(id.GetIdValue())) continue;
                        Element element = doc.GetElement(id);
                        ViewGraphicState state = new ViewGraphicState(element, owner, false);
                        plan.ViewGraphics.Add(state);
                        report.Lines.Add("ГРАФИКА РАЗРЕЗА: " + id.GetIdValue() + " / родитель " + owner.Id.GetIdValue());
                    }
                }
            }
        }

        internal static bool IsWarningsWorkset(Workset workset)
        {
            if (workset == null) return false;
            string name = (workset.Name ?? "").Trim().Replace("ё", "е").Replace("Ё", "Е");
            return string.Equals(name, "Серьезные предупреждения", StringComparison.OrdinalIgnoreCase);
        }

        internal static List<Element> CollectProjectElements(Document doc, RelocationReport report)
        {
            // Filter by workset records before materializing any Element objects.
            // WorksetKind is intentionally irrelevant: this project's warnings are StandardWorkset.
            using (FilteredWorksetCollector worksets = new FilteredWorksetCollector(doc))
            {
                List<Workset> ignored = worksets.Where(IsWarningsWorkset).ToList();
                using (FilteredElementCollector collector = new FilteredElementCollector(doc))
                {
                    collector.WhereElementIsNotElementType();
                    foreach (Workset workset in ignored)
                    {
                        collector.WherePasses(new ElementWorksetFilter(workset.Id, true));
                        report.Lines.Add("РАБОЧИЙ НАБОР ИСКЛЮЧЁН ДО СБОРА ЭЛЕМЕНТОВ: " + workset.Name +
                            " / " + workset.Kind + " / " + workset.Id.IntegerValue);
                    }
                    return collector.ToElements().ToList();
                }
            }
        }
        private static string DescribeOriginal(Element e, Workset workset)
        {
            string category = e.Category == null ? "(нет)" : e.Category.Name + " / " +
                e.Category.Id.GetIdValue() + " / " + e.Category.CategoryType;
            return RelocationReport.Describe(e) + "; категория " + category +
                "; рабочий набор " + (workset == null ? "(нет)" : workset.Name + " / " + workset.Kind) +
                "; вид " + e.OwnerViewId.GetIdValue() + "; группа " + e.GroupId.GetIdValue() +
                "; тип " + e.GetTypeId().GetIdValue();
        }

        internal static bool IsDetailGroup(Element e)
        {
            return e is Group && e.Category != null &&
                e.Category.Id.GetIdValue() == (int)BuiltInCategory.OST_IOSDetailGroups;
        }

        internal static ElementId AnnotationOwner(Element e)
        {
            if (e == null) return ElementId.InvalidElementId;
            if ((e.ViewSpecific || IsDetailGroup(e)) && e.OwnerViewId != ElementId.InvalidElementId)
                return e.OwnerViewId;
            if (!IsDetailGroup(e)) return ElementId.InvalidElementId;
            Group group = (Group)e;
            List<ElementId> owners = group.GetMemberIds().Select(id => e.Document.GetElement(id))
                .Where(member => member != null && member.ViewSpecific &&
                    member.OwnerViewId != ElementId.InvalidElementId)
                .Select(member => member.OwnerViewId).Distinct().Take(2).ToList();
            return owners.Count == 1 ? owners[0] : ElementId.InvalidElementId;
        }


        internal static bool IsStationaryElement(Element e)
        {
            return e is RevitLinkInstance || (e is ImportInstance && ((ImportInstance)e).IsLinked) ||
                e is PointCloudInstance || e is BasePoint || e is InternalOrigin;
        }

        // Datums and scope boxes may exist in an otherwise empty project template.
        // They remain candidates for the real relocation, especially when they host families.
        internal static bool IsTestProjectDatum(Element e)
        {
            return e is ReferencePlane || e is Grid || e is MultiSegmentGrid ||
                (e.Category != null && e.Category.Id.GetIdValue() == (int)BuiltInCategory.OST_VolumeOfInterest);
        }

        // Document/view definitions can have Model or Annotation categories and an OwnerViewId,
        // but they are settings rather than geometry that can be translated.
        private static readonly HashSet<ArvId> SunGraphicCategories = new HashSet<ArvId>
        {
            (int)BuiltInCategory.OST_SunStudy, (int)BuiltInCategory.OST_Sun,
            (int)BuiltInCategory.OST_SunPath1, (int)BuiltInCategory.OST_SunPath2,
            (int)BuiltInCategory.OST_SunSurface, (int)BuiltInCategory.OST_SunriseText,
            (int)BuiltInCategory.OST_SunsetText, (int)BuiltInCategory.OST_CompassInner,
            (int)BuiltInCategory.OST_CompassOuter, (int)BuiltInCategory.OST_CompassSection,
            (int)BuiltInCategory.OST_CompassSectionFilled, (int)BuiltInCategory.OST_CompassPrimaryMonth,
            (int)BuiltInCategory.OST_CompassSecondaryMonth
        };

        private static bool IsSunPathGraphic(Element e)
        {
            // Native sun-path elements use the generic Element class; identify their category.
            for (Category category = e.Category; category != null; category = category.Parent)
                if (SunGraphicCategories.Contains(category.Id.GetIdValue())) return true;
            return false;
        }

        private static bool IsNonGeometricDefinition(Element e)
        {
            return IsSunPathGraphic(e) || e is SunAndShadowSettings || e is ParameterElement || e is GraphicsStyle ||
                e is Material || e is ViewSheetSet || e is ElementType;
        }

        internal static bool CandidateModel(Element e, HashSet<ArvId> excluded)
        {
            if (IsDetailGroup(e) || IsNonGeometricDefinition(e) || IsStationaryElement(e) || e.ViewSpecific || e is View || e is Level || e is SketchPlane || e is Sketch ||
                e is ElevationMarker || e is CurtainGridLine || excluded.Contains(e.Id.GetIdValue())) return false;
            if (e is Group || e is AssemblyInstance || e is Grid || e is MultiSegmentGrid ||
                e is ReferencePlane || e is Stairs || e is MultistoryStairs) return true;
            if (e.Category == null || e.Category.CategoryType != CategoryType.Model ||
                e.Category.Id.GetIdValue() == (int)BuiltInCategory.OST_Cameras) return false;
            string category = Enum.GetName(typeof(BuiltInCategory), e.Category.Id.GetIdValue()) ?? "";
            if (category.StartsWith("OST_IOS") || category.Contains("Analytical") || category.Contains("Analytic") ||
                category.Contains("Sketch") || category == "OST_Views" || category == "OST_Viewers") return false;
            // System definitions and containers without geometry are rejected by ElementState.Capture.
            return true;
        }
        private static bool IsAnnotation(Element e)
        {
            // Stationary links can be view-specific CAD instances; never treat them as movable detail.
            if (IsStationaryElement(e)) return false;
            // Detail groups have an OST_IOS* category, but are movable annotation containers.
            if (e is Group) return IsDetailGroup(e);
            if (IsNonGeometricDefinition(e) || e is View || e is Viewport || e is SketchPlane || e is Sketch || e is ElevationMarker) return false;
            if (e.Category == null) return e is Group;
            string cat = Enum.GetName(typeof(BuiltInCategory), e.Category.Id.GetIdValue()) ?? "";
            if (cat == "OST_Viewers" || cat == "OST_ReferenceViewer" || cat == "OST_Callouts" ||
                cat == "OST_Cameras" || cat == "OST_Views" || cat == "OST_Levels" || cat == "OST_Grids" ||
                cat.StartsWith("OST_IOS") || cat.Contains("Sketch")) return false;
            return e is Group || e.Category.CategoryType == CategoryType.Annotation ||
                e.Category.CategoryType == CategoryType.Model;
        }
        private void SetParent(ElementId child, ElementId parent)
        {
            if (child == null || parent == null || child == ElementId.InvalidElementId ||
                parent == ElementId.InvalidElementId || child == parent) return;
            if (!Parent.ContainsKey(child.GetIdValue())) Parent.Add(child.GetIdValue(), parent.GetIdValue());
        }
        public IEnumerable<ArvId> Ancestors(ArvId id)
        {
            HashSet<ArvId> seen = new HashSet<ArvId> { id };
            ArvId parent;
            while (Parent.TryGetValue(id, out parent))
            {
                if (!seen.Add(parent)) throw new InvalidOperationException("Циклическая зависимость элементов: " + parent);
                yield return parent; id = parent;
            }
        }
    }
}










