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
using Autodesk.Revit.DB.ExtensibleStorage;
using Autodesk.Revit.UI;
using ARV.Common;

namespace ARV.Productivity
{
    internal static class FinishOwnership
    {
        private static readonly Guid Id=new Guid("39ae4a45-bbfb-4698-9eec-cde773697051");
        private static Schema GetSchema()
        {
            var schema=Schema.Lookup(Id);if(schema!=null)return schema;
            var b=new SchemaBuilder(Id);b.SetSchemaName("ARV_RoomFinish_v1");b.SetReadAccessLevel(AccessLevel.Public);b.SetWriteAccessLevel(AccessLevel.Public);b.AddSimpleField("Room",typeof(string));b.AddSimpleField("Kind",typeof(string));return b.Finish();
        }
        internal static void Mark(Element e,Room room,string kind)
        {var schema=GetSchema();var entity=new Entity(schema);entity.Set(schema.GetField("Room"),room.UniqueId);entity.Set(schema.GetField("Kind"),kind);e.SetEntity(entity);}
        internal static string ReadKind(Element element)
        {var schema=Schema.Lookup(Id);if(schema==null)return null;var entity=element.GetEntity(schema);return entity.IsValid()?entity.Get<string>(schema.GetField("Kind")):null;}
        internal static bool TryRead(Element element,out string roomUid)
        {
            roomUid=null;var schema=Schema.Lookup(Id);if(schema==null)return false;
            var entity=element.GetEntity(schema);if(!entity.IsValid())return false;
            roomUid=entity.Get<string>(schema.GetField("Room"));return true;
        }
        internal static bool Is(Element e,Room room,string kind)
        {var schema=Schema.Lookup(Id);if(schema==null)return false;var entity=e.GetEntity(schema);return entity.IsValid()&&entity.Get<string>(schema.GetField("Room"))==room.UniqueId&&entity.Get<string>(schema.GetField("Kind"))==kind;}
    }
    public abstract class FinishCommand : ToolCommand
    {
        protected abstract string Kind {get;}
        protected abstract string Label {get;}
        protected static XYZ Inward(Room room,Curve curve,double z)
        {
            var tangent=curve.ComputeDerivatives(.5,true).BasisX.Normalize();var n=XYZ.BasisZ.CrossProduct(tangent).Normalize();var p=curve.Evaluate(.5,true);p=new XYZ(p.X,p.Y,z);
            foreach(double step in new[]{.005,.02,.1}){if(room.IsPointInRoom(p+n*step))return n;if(room.IsPointInRoom(p-n*step))return -n;}
            throw new InvalidOperationException("Не определена внутренняя сторона границы помещения.");
        }
    }

    [Transaction(TransactionMode.Manual)] public sealed class FloorFinishCommand : ConfiguredFinishCommand {protected override string Kind=>"Floor";protected override string Label=>"Создать отделку полов";}
    [Transaction(TransactionMode.Manual)] public sealed class CeilingFinishCommand : ConfiguredFinishCommand {protected override string Kind=>"Ceiling";protected override string Label=>"Создать отделку потолков";}
    [Transaction(TransactionMode.Manual)] public sealed class PlinthCommand : ConfiguredFinishCommand {protected override string Kind=>"Plinth";protected override string Label=>"Плинтусы";}

    [Transaction(TransactionMode.Manual)]
    public sealed class RoomTagCornerCommand : ToolCommand
    {
        protected override Result Run()
        {
            var view=Doc.ActiveView as ViewPlan;if(view==null)throw new InvalidOperationException("Откройте план помещения.");
            var allTags=new FilteredElementCollector(Doc,view.Id).OfClass(typeof(SpatialElementTag)).OfType<RoomTag>().ToList();
            var w=new ToolWindow("Марка в угол",""){Width=540,Height=360,MinHeight=230,MinWidth=320};
            var tagTypes=allTags.Select(t=>t.GetTypeId()).Distinct().Select(id=>{var type=Doc.GetElement(id) as ElementType;return new Pick(id.GetIdValue(),type==null?id.ToString():type.FamilyName+" : "+type.Name);}).OrderBy(p=>p.Name).ToList();
            if(tagTypes.Count==0){Report("Марка в угол","На активном плане нет марок помещений.");return Result.Cancelled;}
            var tagType=w.Choice("Тип марки на активном виде",tagTypes);
            var selected=new HashSet<ArvId>(Ui.Selection.GetElementIds().Select(id=>id.GetIdValue()));
            var scope=w.Choice("Область обработки",new[]{new Pick(0,"Все марки на виде"),new Pick(1,"Только выделенные марки")},allTags.Any(t=>selected.Contains(t.Id.GetIdValue()))?1:0);
            var corner=w.Choice("Угол",new[]{new Pick(0,"Правый нижний"),new Pick(1,"Левый нижний"),new Pick(2,"Правый верхний"),new Pick(3,"Левый верхний")});
            var horizontal=w.Text("Отступ по горизонтали, мм","300");var vertical=w.Text("Отступ по вертикали, мм","300");w.Pair(horizontal,vertical);
            var saved=ProjectSettingsStore.Read(Doc,"RoomTagCorner");
            horizontal.Text=ProjectSettingsStore.Number(saved,"Horizontal",300,1,10000).ToString(System.Globalization.CultureInfo.CurrentCulture);vertical.Text=ProjectSettingsStore.Number(saved,"Vertical",300,1,10000).ToString(System.Globalization.CultureInfo.CurrentCulture);
            corner.SelectedIndex=(int)ProjectSettingsStore.Number(saved,"Corner",0,0,3);if(saved.ContainsKey("Scope"))scope.SelectedIndex=(int)ProjectSettingsStore.Number(saved,"Scope",0,0,1);
            string typeUid=ProjectSettingsStore.Text(saved,"Type");if(typeUid.Length>0)tagType.SelectedItem=tagTypes.FirstOrDefault(p=>Doc.GetElement(ARV.Common.ElementIds.Create(p.Id))?.UniqueId==typeUid);
            double insetX=0,insetY=0;Action validateSettings=()=>{insetX=Feet(ToolWindow.Number(horizontal,"Горизонтальный отступ",1,10000));insetY=Feet(ToolWindow.Number(vertical,"Вертикальный отступ",1,10000));ToolWindow.Id(tagType);};
            w.AddSave(()=>{validateSettings();ProjectSettingsStore.Save(Doc,"RoomTagCorner",new Dictionary<string,string>{{"Horizontal",ProjectSettingsStore.Format(ToolWindow.Number(horizontal,"Горизонтальный отступ",1,10000))},{"Vertical",ProjectSettingsStore.Format(ToolWindow.Number(vertical,"Вертикальный отступ",1,10000))},{"Corner",ToolWindow.Id(corner).ToString()},{"Scope",ToolWindow.Id(scope).ToString()},{"Type",Doc.GetElement(ARV.Common.ElementIds.Create(ToolWindow.Id(tagType))).UniqueId}});});
            w.Validate=()=>{validateSettings();if(ToolWindow.Id(scope)==1&&!allTags.Any(t=>selected.Contains(t.Id.GetIdValue())&&t.GetTypeId().GetIdValue()==ToolWindow.Id(tagType)))throw new ArgumentException("Выделите марки выбранного типа на активном виде.");};if(!w.Show(Owner))return w.SettingsSaved?Result.Succeeded:Result.Cancelled;
            var tags=allTags.Where(t=>t.GetTypeId().GetIdValue()==ToolWindow.Id(tagType)).Where(t=>ToolWindow.Id(scope)==0||selected.Contains(t.Id.GetIdValue())).Cast<Element>().ToList();
            return Batch("Марка в угол",tags,e=>
            {
                var tag=(RoomTag)e;var room=tag.Room;if(room==null||tag.IsTaggingLink)throw new InvalidOperationException("Помещение отсутствует или находится в связи.");
                double z=((Level)Doc.GetElement(room.LevelId)).Elevation+(room.get_Parameter(BuiltInParameter.ROOM_LOWER_OFFSET)?.AsDouble()??0)+Feet(1);int cornerId=(int)ToolWindow.Id(corner);bool right=cornerId==0||cornerId==2,top=cornerId>=2;
                var vertices=RoomLoops(room).SelectMany(l=>l).SelectMany(c=>c.Tessellate()).Select(p=>new RoomTagPoint(p.DotProduct(view.RightDirection),p.DotProduct(view.UpDirection))).ToList();
                var target=RoomTagCornerPlacement.Choose(vertices,insetX,insetY,right,top,(x,y)=>{var p=view.RightDirection*x+view.UpDirection*y;return room.IsPointInRoom(new XYZ(p.X,p.Y,z));});
                var point=view.RightDirection*target.X+view.UpDirection*target.Y;
                tag.TagHeadPosition=new XYZ(point.X,point.Y,tag.TagHeadPosition.Z);
            });
        }
    }
    [Transaction(TransactionMode.Manual)]
    public sealed class RoomHeightCommand : ToolCommand
    {
        protected override Result Run()
        {
            var w=new RoomHeightWindow();var scope=w.Area;var linkCheck=w.Links;if(!w.Show(Owner))return Result.Cancelled;
            var rooms=Scope(scope.Value,e=>e is Room r&&r.Area>0);if(scope.Value==0&&rooms.Count==0)rooms=Selected(e=>e is Room r&&r.Area>0,"Выберите помещения для определения высоты.");
            var sources=new List<Tuple<Document,Transform>>{Tuple.Create(Doc,Transform.Identity)};
            if(linkCheck.IsChecked==true)foreach(var link in new FilteredElementCollector(Doc).OfClass(typeof(RevitLinkInstance)).Cast<RevitLinkInstance>()){var linked=link.GetLinkDocument();if(linked!=null)sources.Add(Tuple.Create(linked,link.GetTotalTransform()));}
            var overhead=new List<Solid>();foreach(var source in sources)foreach(var e in new FilteredElementCollector(source.Item1).WhereElementIsNotElementType().Where(e=>e is Ceiling||e is Floor))CollectSolids(e.get_Geometry(new Options{DetailLevel=ViewDetailLevel.Fine}),source.Item2,overhead);
            return Batch("Растянуть помещения",rooms,e=>
            {
                var room=(Room)e;var level=(Level)Doc.GetElement(room.LevelId);double baseZ=level.Elevation+(room.get_Parameter(BuiltInParameter.ROOM_LOWER_OFFSET)?.AsDouble()??0);var box=room.get_BoundingBox(null);
                var samples=new List<XYZ>();if(room.Location is LocationPoint location)samples.Add(new XYZ(location.Point.X,location.Point.Y,baseZ+Feet(1)));
                for(int x=1;x<=4;x++)for(int y=1;y<=4;y++){var p=new XYZ(box.Min.X+(box.Max.X-box.Min.X)*x/5,box.Min.Y+(box.Max.Y-box.Min.Y)*y/5,baseZ+Feet(1));if(room.IsPointInRoom(p))samples.Add(p);}
                var hits=new List<double>();foreach(var sample in samples.Where(p=>room.IsPointInRoom(p)))
                {
                    var ray=Line.CreateBound(sample,new XYZ(sample.X,sample.Y,baseZ+Feet(100000)));
                    foreach(var solid in overhead)using(var options=new SolidCurveIntersectionOptions())using(var hit=solid.IntersectWithCurve(ray,options))for(int i=0;i<hit.SegmentCount;i++)
                    {var segment=hit.GetCurveSegment(i);double entry=Math.Min(segment.GetEndPoint(0).Z,segment.GetEndPoint(1).Z);if(entry>sample.Z+1e-6)hits.Add(entry);}
                }
                double height=ToolMath.RequiredHeight(hits,baseZ);
                Set(room.get_Parameter(BuiltInParameter.ROOM_UPPER_LEVEL),room.LevelId);Set(room.get_Parameter(BuiltInParameter.ROOM_UPPER_OFFSET),height+baseZ-level.Elevation);
            });
        }
        private static void Set(Parameter p,ElementId value)
        {if(p==null||p.IsReadOnly||p.StorageType!=StorageType.ElementId||!p.Set(value)&&p.AsElementId()!=value)throw new InvalidOperationException("Верхний уровень помещения не изменён.");}
        private static void CollectSolids(GeometryElement geometry,Transform transform,List<Solid> result)
        {if(geometry==null)return;foreach(var g in geometry){if(g is Solid solid&&solid.Volume>1e-9)result.Add(SolidUtils.CreateTransformed(solid,transform));else if(g is GeometryInstance instance)CollectSolids(instance.GetInstanceGeometry(),transform,result);}}
    }
}
