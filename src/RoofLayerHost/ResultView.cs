using System;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.ExtensibleStorage;
using Autodesk.Revit.UI;

namespace ARV.RoofLayerHost
{
    internal static class ResultView
    {
        private static readonly Guid SchemaId=new Guid("D625B784-75F2-407D-B8C1-17CE08B97443");

        // Called only after the host transaction/group is committed. A display failure
        // must never roll back a successfully created reinforcement host.
        internal static string Show(UIDocument ui,FamilyInstance host,int layer) => Show(ui, host, "слой " + layer);

        internal static string Show(UIDocument ui,FamilyInstance host,string layer)
        {
            View3D view=null;
            try
            {
                ui.Selection.SetElementIds(new[]{host.Id});
                view=Prepare(ui.Document,host,layer);
                ui.ActiveView=view;
                ui.RefreshActiveView();
                bool visible=new FilteredElementCollector(ui.Document,view.Id).WhereElementIsNotElementType().ToElementIds().Contains(host.Id);
                if(!visible)throw new InvalidOperationException("Элемент отсутствует среди видимых элементов вида. Проверьте стадию, рабочий набор и вариант конструкции.");
                ui.ShowElements(host.Id);
                return "Основа ID: "+host.Id+".\nОткрыт 3D-вид «"+view.Name+"». Временно показана только бетонная основа.\nСброс временной изоляции вернёт остальные элементы на этом виде.";
            }
            catch(Exception ex)
            {
                return "Основа сохранена в проекте, ID: "+host.Id+".\nАвтоматический показ не завершён: "+ex.Message+
                    (view==null?"":"\nВид результата: «"+view.Name+"».")+"\nПовторный запуск с теми же исходными элементами и настройками покажет сохранённую основу.";
            }
        }

        private static Schema GetSchema()
        {
            var schema=Schema.Lookup(SchemaId);
            if(schema!=null)return schema;
            var builder=new SchemaBuilder(SchemaId);
            builder.SetSchemaName("ARVRoofLayerResultView");
            builder.AddSimpleField("HostUniqueId",typeof(string));
            return builder.Finish();
        }

        private static View3D Prepare(Document doc,FamilyInstance host,string layer)
        {
            var schema=GetSchema();var field=schema.GetField("HostUniqueId");
            var view=new FilteredElementCollector(doc).OfClass(typeof(View3D)).Cast<View3D>().FirstOrDefault(v=>
            {
                if(v.IsTemplate||v.IsPerspective)return false;
                var entity=v.GetEntity(schema);
                return entity.IsValid()&&entity.Get<string>(field)==host.UniqueId;
            });
            using(var tx=new Transaction(doc,"ARV — показать бетонную основу"))
            {
                tx.Start();
                if(view==null)
                {
                    var type=new FilteredElementCollector(doc).OfClass(typeof(ViewFamilyType)).Cast<ViewFamilyType>().FirstOrDefault(t=>t.ViewFamily==ViewFamily.ThreeDimensional);
                    if(type==null)throw new InvalidOperationException("В проекте нет типа 3D-вида.");
                    view=View3D.CreateIsometric(doc,type.Id);
                    string name="ARV — Бетон, "+layer+" ("+host.Id+")",candidate=name;int suffix=2;
                    var names=new FilteredElementCollector(doc).OfClass(typeof(View)).Cast<View>().Select(v=>v.Name).ToList();
                    while(names.Contains(candidate,StringComparer.OrdinalIgnoreCase))candidate=name+" — "+suffix++;
                    view.Name=candidate;
                    var entity=new Entity(schema);entity.Set<string>(field,host.UniqueId);view.SetEntity(entity);
                }
                // Only this command's marked result view is configured. The user's
                // source view, its template, categories and isolation are untouched.
                view.ViewTemplateId=ElementId.InvalidElementId;
                foreach(var filter in view.GetFilters())view.RemoveFilter(filter);
                view.AreModelCategoriesHidden=false;
                view.Discipline=ViewDiscipline.Coordination;
                view.DetailLevel=ViewDetailLevel.Fine;
                view.DisplayStyle=DisplayStyle.ShadingWithEdges;
                var category=doc.Settings.Categories.get_Item(BuiltInCategory.OST_GenericModel);
                if(view.CanCategoryBeHidden(category.Id))view.SetCategoryHidden(category.Id,false);
                foreach(Category sub in category.SubCategories)if(view.CanCategoryBeHidden(sub.Id))view.SetCategoryHidden(sub.Id,false);
                if(doc.IsWorkshared)view.SetWorksetVisibility(host.WorksetId,WorksetVisibility.Visible);
                var phase=view.get_Parameter(BuiltInParameter.VIEW_PHASE);
                if(phase!=null&&!phase.IsReadOnly&&host.CreatedPhaseId!=ElementId.InvalidElementId)phase.Set(host.CreatedPhaseId);
                var filterParameter=view.get_Parameter(BuiltInParameter.VIEW_PHASE_FILTER);
                var phaseFilter=new FilteredElementCollector(doc).OfClass(typeof(PhaseFilter)).Cast<PhaseFilter>()
                    .FirstOrDefault(f=>f.GetPhaseStatusPresentation(ElementOnPhaseStatus.New)!=PhaseStatusPresentation.DontShow);
                if(phaseFilter!=null&&filterParameter!=null&&!filterParameter.IsReadOnly)filterParameter.Set(phaseFilter.Id);
                if(host.IsHidden(view))view.UnhideElements(new[]{host.Id});
                if(view.IsTemporaryHideIsolateActive())view.DisableTemporaryViewMode(TemporaryViewMode.TemporaryHideIsolate);
                view.SetElementOverrides(host.Id,new OverrideGraphicSettings().SetSurfaceTransparency(0).SetProjectionLineColor(new Color(0,100,170)));
                using(var box=host.get_BoundingBox(null))
                {
                    if(box==null)throw new InvalidOperationException("Не удалось определить границы созданной основы.");
                    double minX=double.PositiveInfinity,minY=minX,minZ=minX,maxX=double.NegativeInfinity,maxY=maxX,maxZ=maxX;
                    for(int i=0;i<8;i++)
                    {
                        var p=box.Transform.OfPoint(new XYZ((i&1)==0?box.Min.X:box.Max.X,(i&2)==0?box.Min.Y:box.Max.Y,(i&4)==0?box.Min.Z:box.Max.Z));
                        minX=Math.Min(minX,p.X);minY=Math.Min(minY,p.Y);minZ=Math.Min(minZ,p.Z);
                        maxX=Math.Max(maxX,p.X);maxY=Math.Max(maxY,p.Y);maxZ=Math.Max(maxZ,p.Z);
                    }
                    double margin=Math.Max(.5,Math.Max(maxX-minX,Math.Max(maxY-minY,maxZ-minZ))*.02);
                    using(var section=new BoundingBoxXYZ{Min=new XYZ(minX-margin,minY-margin,minZ-margin),Max=new XYZ(maxX+margin,maxY+margin,maxZ+margin)})view.SetSectionBox(section);
                    view.IsSectionBoxActive=true;
                }
                view.IsolateElementsTemporary(new[]{host.Id});
                doc.Regenerate();Geometry.Commit(tx);
            }
            return view;
        }
    }
}
