using ARV.Common;
using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
using Autodesk.Revit.UI;
namespace ARV.Productivity
{
    [Transaction(TransactionMode.Manual)]
    public sealed class WallFinishCommand:ConfiguredFinishCommand
    {protected override string Kind=>"Wall";protected override string Label=>"Отделка стен";}
    public abstract class ConfiguredFinishCommand:FinishCommand
    {
        private sealed class Plan {internal Curve Curve;internal WallType Type;internal Element Basis;internal bool Linked;internal Curve Probe;internal Transform SourceToWorld;}
        protected override Result Run()
        {
            var finishWorkset = Kind == "Wall" || Kind == "Plinth" ? FinishWallWorkset.Find(Doc) : null;
            var catalog=WallFinishCatalogBuilder.Build(Doc,Kind);
            if(catalog.Rooms.Count==0){Report(Label,"В проекте нет размещённых помещений с площадью.");return Result.Cancelled;}
            catalog.SelectedRoomUids=new HashSet<string>(Ui.Selection.GetElementIds().Select(Doc.GetElement).OfType<Room>().Select(r=>r.UniqueId));
            if(FilteredElementCollector.IsViewValidForElementIteration(Doc,Doc.ActiveView.Id))
                catalog.ActiveRoomUids=new HashSet<string>(new FilteredElementCollector(Doc,Doc.ActiveView.Id).OfCategory(BuiltInCategory.OST_Rooms).WhereElementIsNotElementType().Select(e=>e.UniqueId));
            FinishSettingsSet saved;string notice="";
            try{saved=WallFinishProjectSettings.Read(Doc);}catch(Exception ex){saved=new FinishSettingsSet();notice="Не удалось прочитать настройки: "+ex.Message;}
            var window=new WallFinishWindow(catalog,saved,o=>WallFinishProjectSettings.Save(Doc,o));if(notice.Length>0)window.StatusText.Text=notice;
            if(!window.Show(Owner))return Result.Cancelled;var options=window.Options;string ownership=window.OwnershipKind;
            var roomInfo=catalog.SelectedRooms(options).ToDictionary(r=>r.Uid);
            var rooms=roomInfo.Keys.Select(Doc.GetElement).OfType<Room>().Cast<Element>().OrderBy(r=>r.Id.GetIdValue()).ToList();
            if(options.Scope==2)
            {
                var picked=Selected(e=>e is Room room&&room.Area>1e-9,"Выберите помещения для создания отделки и нажмите «Готово».");
                rooms=picked.Where(e=>roomInfo.ContainsKey(e.UniqueId)).GroupBy(e=>e.UniqueId).Select(g=>g.First()).ToList();
            }
            var allowed=new HashSet<string>(catalog.FinishTypes(options).Select(t=>t.Uid));
            var rules=options.Rules.GroupBy(r=>r.Key).ToDictionary(g=>g.Key,g=>g.Last());
            var existing=new FilteredElementCollector(Doc).WhereElementIsNotElementType().Where(e=>e is Wall||e is Floor||e is Ceiling).ToList();
            var slabs=(Kind=="Floor"||Kind=="Ceiling")&&options.Placement=="Slab"?new FilteredElementCollector(Doc).OfClass(typeof(Floor)).Cast<Floor>().ToList():new List<Floor>();
            return Batch(Label,rooms,element=>
            {
                var room=(Room)element;
                // Clean walls (ownership Wall) may be added again, e.g. plaster above tiles.
                if(ownership!="Wall"&&existing.Any(e=>e.IsValidObject&&FinishOwnership.Is(e,room,ownership)))throw new InvalidOperationException("Этот вариант отделки уже создан. Повторное создание пропущено.");
                var level=Doc.GetElement(room.LevelId) as Level;if(level==null)throw new InvalidOperationException("Не найден уровень помещения.");
                double roomBase=level.Elevation+(room.get_Parameter(BuiltInParameter.ROOM_LOWER_OFFSET)?.AsDouble()??0);
                string group=WallFinishCatalog.GroupKey(roomInfo[room.UniqueId],options);
                if(Kind=="Floor"||Kind=="Ceiling")
                {
                    var rule=Rule(rules,group,"*");if(rule==null||string.IsNullOrEmpty(rule.FinishUid))throw new InvalidOperationException("Для группы помещений не выбран тип отделки.");
                    if(!allowed.Contains(rule.FinishUid))throw new InvalidOperationException("Тип отделки не проходит текущий фильтр.");
                    var type=Doc.GetElement(rule.FinishUid) as HostObjAttributes;if(type==null)throw new InvalidOperationException("Тип отделки не найден.");
                    double surface=options.Placement=="Slab"?SlabElevation(room,roomBase,slabs):0;
                    double thickness=type.GetCompoundStructure()?.GetWidth()??0;
                    double z=FinishPlacement.Elevation(Kind,options.Placement,level.Elevation,roomBase,roomBase+room.UnboundedHeight,surface,thickness,Feet(options.OffsetMm));var loops=RoomLoops(room);Element finish;
                    if(Kind=="Floor")
                    {
                        if(!(type is FloorType))throw new InvalidOperationException("Выбранный тип не является типом пола.");
                        finish=Floor.Create(Doc,loops,type.Id,level.Id);SetDouble(finish.get_Parameter(BuiltInParameter.FLOOR_HEIGHTABOVELEVEL_PARAM),z-level.Elevation);
                        Set(finish.get_Parameter(BuiltInParameter.WALL_ATTR_ROOM_BOUNDING),0);
                        if(options.Placement=="Slab")
                        {
                            Doc.Regenerate();var box=finish.get_BoundingBox(null);if(box==null)throw new InvalidOperationException("Не удалось проверить низ создаваемого пола.");
                            double correction=surface-box.Min.Z;
                            if(Math.Abs(correction)>1e-8){var parameter=finish.get_Parameter(BuiltInParameter.FLOOR_HEIGHTABOVELEVEL_PARAM);SetDouble(parameter,parameter.AsDouble()+correction);Doc.Regenerate();}
                            var check=finish.get_BoundingBox(null);if(check==null||Math.Abs(check.Min.Z-surface)>Feet(.1))throw new InvalidOperationException("Не удалось совместить низ пола с верхом перекрытия.");
                        }
                    }
                    else
                    {
                        if(!(type is CeilingType))throw new InvalidOperationException("Выбранный тип не является типом потолка.");
                        finish=Ceiling.Create(Doc,loops,type.Id,level.Id);SetDouble(finish.get_Parameter(BuiltInParameter.CEILING_HEIGHTABOVELEVEL_PARAM),z-level.Elevation);
                    }
                    FinishOwnership.Mark(finish,room,ownership);WallFinishParameters.Copy(room,finish,options);return;
                }
                double bottom=roomBase+Feet(options.OffsetMm),height=options.ByRoomHeight?room.UnboundedHeight-Feet(options.OffsetMm):Feet(options.HeightMm);
                if(height<=Feet(1))throw new InvalidOperationException("Недопустимая высота отделки помещения.");
                var plans=new List<Plan>();
                using(var boundaries=new SpatialElementBoundaryOptions{SpatialElementBoundaryLocation=SpatialElementBoundaryLocation.Finish})
                {
                    var loops=room.GetBoundarySegments(boundaries);if(loops==null)throw new InvalidOperationException("У помещения нет границ.");
                    // Capture all directions before room-bounding finishes or joins change boundaries.
                    foreach(var segment in loops.SelectMany(x=>x))
                    {
                        Element basis;string key,name;WallFinishCatalogBuilder.ResolveBoundary(Doc,segment,out basis,out key,out name);
                        var rule=Rule(rules,group,Kind=="Plinth"?"*":key);if(rule==null||string.IsNullOrEmpty(rule.FinishUid))continue;
                        if(!allowed.Contains(rule.FinishUid))throw new InvalidOperationException("Тип отделки не проходит текущий фильтр.");
                        var type=Doc.GetElement(rule.FinishUid) as WallType;if(type==null||type.Kind!=WallKind.Basic)throw new InvalidOperationException("Тип стены отделки не найден.");
                        var curve=segment.GetCurve();if(curve.Length<Doc.Application.ShortCurveTolerance)continue;
                        double sampleZ=roomBase+Math.Min(Feet(100),Math.Max(Feet(1),room.UnboundedHeight/2));
                        var inward=Inward(room,curve,sampleZ);var offset=curve.CreateOffset(type.Width/2,XYZ.BasisZ);
                        if((offset.Evaluate(.5,true)-curve.Evaluate(.5,true)).DotProduct(inward)<0)offset=curve.CreateOffset(-type.Width/2,XYZ.BasisZ);
                        offset=offset.CreateTransformed(Transform.CreateTranslation(new XYZ(0,0,bottom-offset.GetEndPoint(0).Z)));
                        var link=Doc.GetElement(segment.ElementId) as RevitLinkInstance;
                        Curve probe=null;
                        if(Kind=="Plinth"&&basis is Wall)
                        {
                            double depth=Math.Min(Feet(1),((Wall)basis).Width/4);
                            probe=curve.CreateOffset(depth,XYZ.BasisZ);
                            if((probe.Evaluate(.5,true)-curve.Evaluate(.5,true)).DotProduct(inward)>0)probe=curve.CreateOffset(-depth,XYZ.BasisZ);
                        }
                        plans.Add(new Plan{Curve=offset,Type=type,Basis=basis,Linked=link!=null,Probe=probe,SourceToWorld=link?.GetTotalTransform()??Transform.Identity});
                    }
                }
                if(plans.Count==0)throw new InvalidOperationException("Для границ помещения не выбраны типы отделки.");
                int created=0;
                foreach(var plan in plans)
                foreach(var piece in Kind=="Plinth"?PlinthPieces(plan,bottom,height):new List<Curve>{plan.Curve})
                {
                    var finish=Wall.Create(Doc,piece,plan.Type.Id,level.Id,height,bottom-level.Elevation,false,false);
                    FinishWallWorkset.Assign(finish,finishWorkset);
                    // Top is constrained to the base level with a positive offset, not Unconnected.
                    SetId(finish.get_Parameter(BuiltInParameter.WALL_HEIGHT_TYPE),level.Id);
                    SetDouble(finish.get_Parameter(BuiltInParameter.WALL_TOP_OFFSET),bottom+height-level.Elevation);
                    Set(finish.get_Parameter(BuiltInParameter.WALL_ATTR_ROOM_BOUNDING),Kind=="Wall"&&options.RoomBounding?1:0);
                    WallUtils.DisallowWallJoinAtEnd(finish,0);WallUtils.DisallowWallJoinAtEnd(finish,1);
                    FinishOwnership.Mark(finish,room,ownership);WallFinishParameters.Copy(room,finish,options);Doc.Regenerate();
                    if(Kind=="Wall"&&options.Join)Join(room,plan,finish);created++;
                }
                if(created==0)throw new InvalidOperationException("На высоте плинтуса нет участков стены вне проёмов.");
            });
        }
        private List<Curve> PlinthPieces(Plan plan,double bottom,double height)
        {
            var host=plan.Basis as Wall;if(host==null)return new List<Curve>{plan.Curve};
            bool openings=host.FindInserts(true,false,false,false).Select(host.Document.GetElement).Any(e=>e is Opening||e?.Category?.Id.GetIdValue()==(int)BuiltInCategory.OST_Doors);
            if(!openings)return new List<Curve>{plan.Curve};
            var solids=new List<Solid>();using(var o=new Autodesk.Revit.DB.Options{DetailLevel=ViewDetailLevel.Fine})CollectSolids(host.get_Geometry(o),solids);
            if(solids.Count==0||plan.Probe==null)throw new InvalidOperationException("Не удалось прочитать геометрию стены для обрезки плинтуса у дверей.");
            double tolerance=Doc.Application.ShortCurveTolerance/plan.Curve.Length;
            var intervals=new List<double[]>{new[]{0d,1d}};
            // Keep only intervals with host material across the plinth height. Door swing geometry is never used.
            foreach(double fraction in new[]{.01,.5,.99})
            {
                var world=plan.Probe.CreateTransformed(Transform.CreateTranslation(new XYZ(0,0,bottom+height*fraction-plan.Probe.GetEndPoint(0).Z)));
                var probe=world.CreateTransformed(plan.SourceToWorld.Inverse);var material=new List<double[]>();
                foreach(var solid in solids)
                using(var o=new SolidCurveIntersectionOptions())
                using(var hit=solid.IntersectWithCurve(probe,o))
                for(int i=0;i<hit.SegmentCount;i++)
                {
                    var segment=hit.GetCurveSegment(i);var a=probe.Project(segment.GetEndPoint(0));var b=probe.Project(segment.GetEndPoint(1));if(a==null||b==null)continue;
                    double x=probe.ComputeNormalizedParameter(a.Parameter),y=probe.ComputeNormalizedParameter(b.Parameter);
                    material.Add(new[]{Math.Max(0,Math.Min(x,y)),Math.Min(1,Math.Max(x,y))});
                }
                intervals=FinishPlacement.IntersectIntervals(intervals,material,tolerance);
            }
            var result=new List<Curve>();
            foreach(var interval in intervals)
            {
                if((interval[1]-interval[0])*plan.Curve.Length<=Doc.Application.ShortCurveTolerance)continue;
                var piece=plan.Curve.Clone();piece.MakeBound(plan.Curve.ComputeRawParameter(interval[0]),plan.Curve.ComputeRawParameter(interval[1]));result.Add(piece);
            }
            return result;
        }
        private static WallFinishRule Rule(Dictionary<string,WallFinishRule> rules,string group,string basis)
        {WallFinishRule r;return rules.TryGetValue(WallFinishOptions.RuleKey(group,basis),out r)?r:null;}
        private void Join(Room room,Plan plan,Wall finish)
        {
            if(!(plan.Basis is Wall))return;
            // Link context comes from the boundary's link instance; Document wrappers need not share a CLR reference.
            if(plan.Linked){Warnings.Add("Помещение "+room.Number+", основа "+plan.Basis.Id+": стена в связи; присоединение между документами не поддерживается.");return;}
            using(var item=new SubTransaction(Doc))
            {
                item.Start();
                try
                {
                    var basis=plan.Basis;
                    if(!JoinGeometryUtils.AreElementsJoined(Doc,basis,finish))JoinGeometryUtils.JoinGeometry(Doc,basis,finish);
                    if(JoinGeometryUtils.IsCuttingElementInJoin(Doc,finish,basis))JoinGeometryUtils.SwitchJoinOrder(Doc,basis,finish);
                    Doc.Regenerate();
                    if(!JoinGeometryUtils.AreElementsJoined(Doc,basis,finish))throw new InvalidOperationException("Revit не подтвердил присоединение геометрии.");
                    if(item.Commit()!=TransactionStatus.Committed)throw new InvalidOperationException("Присоединение отклонено Revit.");
                }
                catch(Autodesk.Revit.Exceptions.RegenerationFailedException){throw;}
                catch(Exception ex){if(item.GetStatus()==TransactionStatus.Started)item.RollBack();Warnings.Add("Помещение "+room.Number+", основа "+plan.Basis.Id+": отделка создана, присоединение не выполнено — "+ex.Message);}
            }
        }
        private static void SetId(Parameter p,ElementId id)
        {if(p==null||p.IsReadOnly||p.StorageType!=StorageType.ElementId||(!p.AsElementId().Equals(id)&&!p.Set(id)))throw new InvalidOperationException("Не удалось установить уровень верха стены.");}
        private static void SetDouble(Parameter p,double value)
        {if(p==null||p.IsReadOnly||p.StorageType!=StorageType.Double||(Math.Abs(p.AsDouble()-value)>1e-9&&!p.Set(value)))throw new InvalidOperationException("Не удалось установить смещение отделки от уровня.");}
        private double SlabElevation(Room room,double roomBase,List<Floor> slabs)
        {
            var point=(room.Location as LocationPoint)?.Point;if(point==null)throw new InvalidOperationException("Не найдена точка помещения для поиска перекрытия.");
            double? best=null;
            foreach(var slab in slabs)
            {
                if(FinishOwnership.Is(slab,room,"Floor"))continue;
                var box=slab.get_BoundingBox(null);if(box==null||point.X<box.Min.X||point.X>box.Max.X||point.Y<box.Min.Y||point.Y>box.Max.Y)continue;
                var solids=new List<Solid>();using(var geometryOptions=new Autodesk.Revit.DB.Options())CollectSolids(slab.get_Geometry(geometryOptions),solids);
                foreach(var solid in solids)
                using(var line=Line.CreateBound(new XYZ(point.X,point.Y,box.Min.Z-1),new XYZ(point.X,point.Y,box.Max.Z+1)))
                using(var intersectionOptions=new SolidCurveIntersectionOptions())
                using(var hit=solid.IntersectWithCurve(line,intersectionOptions))
                for(int i=0;i<hit.SegmentCount;i++)
                {
                    var segment=hit.GetCurveSegment(i);double lo=Math.Min(segment.GetEndPoint(0).Z,segment.GetEndPoint(1).Z),hi=Math.Max(segment.GetEndPoint(0).Z,segment.GetEndPoint(1).Z);
                    if(Kind=="Ceiling"&&lo>roomBase+Feet(50)&&(!best.HasValue||lo<best.Value))best=lo;
                    if(Kind=="Floor"&&hi<=roomBase+Feet(100)&&(!best.HasValue||hi>best.Value))best=hi;
                }
            }
            if(!best.HasValue)throw new InvalidOperationException("Не найдено перекрытие под точкой помещения. Выберите другой способ задания уровня.");
            return best.Value;
        }
        private static void CollectSolids(GeometryElement geometry,List<Solid> solids)
        {if(geometry==null)return;foreach(var item in geometry){if(item is Solid solid&&solid.Volume>1e-9)solids.Add(solid);else if(item is GeometryInstance instance)CollectSolids(instance.GetInstanceGeometry(),solids);}}
    }
}
