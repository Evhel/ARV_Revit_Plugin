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
using Autodesk.Revit.DB.Architecture;
using Autodesk.Revit.UI;
using ARV.Common;

namespace ARV.Productivity
{
    [Transaction(TransactionMode.Manual)]
    public sealed partial class MasonryDimensionsCommand : ToolCommand
    {
        private List<Dimension> dimensionCache;
        protected override Result Run()
        {
            var view=Doc.ActiveView as ViewPlan;if(view==null||view.GenLevel==null)throw new InvalidOperationException("Откройте кладочный план.");
            var phase=view.get_Parameter(BuiltInParameter.VIEW_PHASE)?.AsElementId();
            var rooms=new FilteredElementCollector(Doc).OfCategory(BuiltInCategory.OST_Rooms).WhereElementIsNotElementType().OfType<Room>().Where(r=>r.Area>0&&r.LevelId==view.GenLevel.Id&&(phase==null||r.get_Parameter(BuiltInParameter.ROOM_PHASE_ID)?.AsElementId()==phase)).ToList();
            var saved=ProjectSettingsStore.Read(Doc,"MasonryDimensions");
            var w=new ToolWindow("Кладочные размеры",""){Width=600,Height=360,MinHeight=250};
            var scope=w.Choice("Область обработки",new[]{new Pick(0,"Весь вид"),new Pick(1,"Выделенный фрагмент")},(int)ProjectSettingsStore.Number(saved,"Scope",Ui.Selection.GetElementIds().Count>0?1:0,0,1));
            var dimensions=Types<DimensionType>(Doc,t=>t.StyleType==DimensionStyleType.Linear);var dimtype=w.Choice("Тип размера",dimensions);w.Pair(scope,dimtype);
            string typeUid=ProjectSettingsStore.Text(saved,"Type");if(typeUid.Length>0)dimtype.SelectedItem=dimensions.FirstOrDefault(pick=>Doc.GetElement(ARV.Common.ElementIds.Create(pick.Id))?.UniqueId==typeUid);
            var offset=w.Text("Отступ от элемента, мм на бумаге",ProjectSettingsStore.Number(saved,"Offset",10,.1,10000).ToString(System.Globalization.CultureInfo.CurrentCulture));
            var gap=w.Text("Между размерными линиями, мм на бумаге",ProjectSettingsStore.Number(saved,"Gap",7,.1,10000).ToString(System.Globalization.CultureInfo.CurrentCulture));w.Pair(offset,gap);
            var doors=w.Check("Привязки и ширина дверей",ProjectSettingsStore.Text(saved,"Doors","1")!="0");
            var roomSizes=w.Check("Габариты помещений",ProjectSettingsStore.Text(saved,"Rooms","1")!="0");
            double distance=0,spacing=0;
            Action validate=()=>{distance=Feet(ToolWindow.Number(offset,"Отступ от элемента",.1,10000))*view.Scale;spacing=Feet(ToolWindow.Number(gap,"Между размерными линиями",.1,10000))*view.Scale;ToolWindow.Id(dimtype);if(doors.IsChecked!=true&&roomSizes.IsChecked!=true)throw new ArgumentException("Включите двери или габариты помещений.");};
            w.Validate=validate;
            w.AddSave(()=>{validate();ProjectSettingsStore.Save(Doc,"MasonryDimensions",new Dictionary<string,string>{{"Offset",ProjectSettingsStore.Format(ToolWindow.Number(offset,"Отступ",.1,10000))},{"Gap",ProjectSettingsStore.Format(ToolWindow.Number(gap,"Между линиями",.1,10000))},{"Type",Doc.GetElement(ARV.Common.ElementIds.Create(ToolWindow.Id(dimtype))).UniqueId},{"Scope",ToolWindow.Id(scope).ToString()},{"Doors",doors.IsChecked==true?"1":"0"},{"Rooms",roomSizes.IsChecked==true?"1":"0"}});});
            if(!w.Show(Owner))return w.SettingsSaved?Result.Succeeded:Result.Cancelled;
            bool selectedOnly=ToolWindow.Id(scope)==1;var selected=new HashSet<ArvId>(Ui.Selection.GetElementIds().Select(id=>id.GetIdValue()));
            if(selectedOnly&&selected.Count==0)selected=new HashSet<ArvId>(Ui.Selection.PickElementsByRectangle(new ElementFilter(e=>e is Wall||e is Room||e is FamilyInstance&&e.Category?.Id.GetIdValue()==(int)BuiltInCategory.OST_Doors),"Выделите помещения, стены или двери.").Select(e=>e.Id.GetIdValue()));
            var targets=new List<Element>();
            if(doors.IsChecked==true)targets.AddRange(new FilteredElementCollector(Doc,view.Id).OfCategory(BuiltInCategory.OST_Doors).WhereElementIsNotElementType().OfType<FamilyInstance>().Where(d=>!selectedOnly||selected.Contains(d.Id.GetIdValue())||d.Host!=null&&(selected.Contains(d.Host.Id.GetIdValue())||rooms.Any(r=>selected.Contains(r.Id.GetIdValue())&&RoomSegments(r).Any(s=>s.ElementId==d.Host.Id)))));
            if(roomSizes.IsChecked==true)targets.AddRange(rooms.Where(r=>!selectedOnly||RoomInFragment(r,selected)));
            var type=(DimensionType)Doc.GetElement(ARV.Common.ElementIds.Create(ToolWindow.Id(dimtype)));
            dimensionCache=new FilteredElementCollector(Doc,view.Id).OfClass(typeof(Dimension)).Cast<Dimension>().Where(d=>d.Curve is Line).ToList();
            return Batch("Кладочные размеры",targets,e=>{if(e is FamilyInstance door)DoorDimensions(door,view,type,distance,rooms);else if(e is Room room)RoomDimensions(room,view,type,distance,spacing);});
        }
        private static IEnumerable<PlanarFace> Faces(Wall wall,Options options,XYZ normal)
        {var geometry=wall.get_Geometry(options);if(geometry==null)yield break;foreach(var solid in geometry.OfType<Solid>())foreach(var face in solid.Faces.OfType<PlanarFace>())if(face.Reference!=null&&Math.Abs(face.FaceNormal.DotProduct(normal))>.9999)yield return face;}
        private void DimensionOnce(View view,Line line,ReferenceArray references,DimensionType type,XYZ inward=null,Dimension matching=null)
        {
            var signature=new HashSet<string>(references.Cast<Reference>().Select(r=>r.ConvertToStableRepresentation(Doc)),StringComparer.Ordinal);
            foreach(var existing in dimensionCache.Where(d=>d.IsValidObject&&d.GetTypeId()==type.Id))
            {
                if(existing.References==null)continue;var other=existing.References.Cast<Reference>().Select(r=>r.ConvertToStableRepresentation(Doc));var previous=existing.Curve as Line;
                if(signature.SetEquals(other)&&previous!=null&&Math.Abs(previous.Direction.DotProduct(line.Direction))>.9999&&(line.Origin-previous.Origin).CrossProduct(line.Direction).GetLength()<Feet(1))return;
            }
            if(matching!=null){var previous=(Line)matching.Curve;var shift=line.Origin-previous.Origin;shift-=line.Direction*shift.DotProduct(line.Direction);if(shift.GetLength()>Feet(.1))ElementTransformUtils.MoveElement(Doc,matching.Id,shift);if(inward!=null)MoveShortTexts(matching,type,inward,view.Scale);return;}
            var dimension=Doc.Create.NewDimension(view,line,references,type);if(dimension==null)throw new InvalidOperationException("Размер не создан.");
            dimensionCache.Add(dimension);
            if(inward!=null)MoveShortTexts(dimension,type,inward,view.Scale);
        }
        private static bool WithinWallSpan(PlanarFace face,XYZ center,XYZ tangent)
        {var mesh=face.Triangulate();var points=mesh.Vertices;double u=center.DotProduct(tangent);return u>=points.Min(p=>p.DotProduct(tangent))-1e-6&&u<=points.Max(p=>p.DotProduct(tangent))+1e-6;}
    }
}
