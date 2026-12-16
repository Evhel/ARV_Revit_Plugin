#if REVIT2024
using ArvId = System.Int64;
#else
using ArvId = System.Int32;
#endif
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
using Autodesk.Revit.DB.ExtensibleStorage;
using Autodesk.Revit.UI;
using ARV.Common;
using Grid=System.Windows.Controls.Grid;
using ComboBox=System.Windows.Controls.ComboBox;

namespace ARV.Productivity
{
    internal enum DrawingKind {WindowsDoors,Curtain,Room}
    internal sealed class DrawingSettings
    {
        internal int Scope,Scale=50,StartNumber=1,Shift; internal ArvId Level,SectionType,Template,ViewportType,TitleBlock,SheetId,WindowTag=-1,DoorTag=-1,DimensionType=-1,LineStyle=-1;
        internal bool Windows=true,Doors=true,NewSheet,Reverse;
        internal double Margin,Offset,Depth,ArcStep,Ignore,Gap,Stamp;
    }
    public abstract class DrawingV2Command:ToolCommand
    {
        internal abstract DrawingKind Kind {get;}
        private string Label=>Kind==DrawingKind.WindowsDoors?"Окна и двери":Kind==DrawingKind.Curtain?"Витражи":"Развертка помещений";
        private DrawingSettings options;
        private ViewSheet sharedSheet;
        protected override Result Run()
        {
            options=Ask();if(options==null)return Result.Cancelled;
            Func<Element,bool> accept=e=>Kind==DrawingKind.Room?e is Room r&&r.Area>0:Kind==DrawingKind.Curtain?e is Wall wall&&wall.WallType.Kind==WallKind.Curtain:e is FamilyInstance&&((options.Windows&&e.Category?.Id.GetIdValue()==(int)BuiltInCategory.OST_Windows)||(options.Doors&&e.Category?.Id.GetIdValue()==(int)BuiltInCategory.OST_Doors));
            var elements=Scope(options.Scope==3?2:options.Scope,accept);
            if(options.Scope==3)elements=elements.Where(e=>e.LevelId.GetIdValue()==options.Level).ToList();
            if(options.Scope==0&&elements.Count==0)elements=Selected(accept,"Выберите элементы: "+Label+". Готово — продолжить.");
            if(Kind==DrawingKind.WindowsDoors)elements=elements.GroupBy(e=>e.GetTypeId().GetIdValue()).Select(g=>g.OrderBy(e=>e.Id.GetIdValue()).First()).ToList();
            return Batch(Label,elements,e=>
            {
                string key="ARV:"+Kind+":"+(Kind==DrawingKind.WindowsDoors?e.GetTypeId().ToString():e.UniqueId);
                if(new FilteredElementCollector(Doc).OfClass(typeof(ViewSection)).Cast<ViewSection>().Any(v=>DrawingStamp.Read(v)==key))throw new InvalidOperationException("Виды этого элемента / типа уже созданы этой командой.");
                var views=Kind==DrawingKind.WindowsDoors?WindowDoor(e,key):BoundaryViews(e,key);
                if(views.Count==0)throw new InvalidOperationException("Нет участков для создания видов.");
                if(sharedSheet==null||!sharedSheet.IsValidObject)
                {
                    sharedSheet=options.NewSheet?ViewSheet.Create(Doc,ARV.Common.ElementIds.Create(options.TitleBlock)):Doc.GetElement(ARV.Common.ElementIds.Create(options.SheetId)) as ViewSheet;
                    if(sharedSheet==null)throw new InvalidOperationException("Выберите лист.");
                    if(options.NewSheet){sharedSheet.Name=Label;var numbers=new HashSet<string>(new FilteredElementCollector(Doc).OfClass(typeof(ViewSheet)).Cast<ViewSheet>().Select(s=>s.SheetNumber));sharedSheet.SheetNumber=UniqueName("ARV-"+e.Id,numbers);}
                }
                foreach(var view in views)Place(sharedSheet,view);
            });
        }
        private DrawingSettings Ask()
        {
            var w=new ToolWindow(Label,""){Width=860,Height=600,MinHeight=250,MinWidth=320};
            var grid=new Grid();grid.ColumnDefinitions.Add(new ColumnDefinition());grid.ColumnDefinitions.Add(new ColumnDefinition());w.Fields.Children.Add(grid);
            var left=new StackPanel{Margin=new Thickness(0,0,16,0)};var right=new StackPanel();Grid.SetColumn(right,1);grid.Children.Add(left);grid.Children.Add(right);w.Target=left;
            var scope=w.Choice("Выбор элементов",new[]{new Pick(2,"Все в проекте"),new Pick(1,"Все на активном виде"),new Pick(0,"Выбранные"),new Pick(3,"Все на этаже")},0);
            var level=w.Choice("Этаж",Types<Level>(Doc));
            var windows=Kind==DrawingKind.WindowsDoors?w.Check("Окна",true):null;var doors=Kind==DrawingKind.WindowsDoors?w.Check("Двери",true):null;
            var scale=w.Text("Масштаб без шаблона (1:N)","50");
            var margin=w.Text("На виде: отступ вверх / вниз, мм","100");
            var offset=w.Text("На плане: смещение от границы, мм","200");
            var depth=w.Text("На плане: глубина проецирования, мм","400");
            var step=Kind!=DrawingKind.WindowsDoors?w.Text("Шаг сегментов для дуги, мм","100"):null;
            var ignore=Kind==DrawingKind.Room?w.Text("Игнорировать участки длиной менее, мм","100"):null;
            var number=Kind==DrawingKind.Room?w.Text("Нумеровать виды развёртки с","1"):null;
            var shift=Kind==DrawingKind.Room?w.Text("Сдвинуть начало по часовой стрелке на углов","0"):null;
            var reverse=Kind==DrawingKind.Curtain?w.Check("Формировать разрез с обратной стороны",false):null;
            var lineStyle=Kind==DrawingKind.Room?w.Choice("Стиль линий обозначения на плане",new FilteredElementCollector(Doc).OfClass(typeof(GraphicsStyle)).Cast<GraphicsStyle>().Where(s=>s.GraphicsStyleType==GraphicsStyleType.Projection&&s.GraphicsStyleCategory?.Parent?.Id.GetIdValue()==(int)BuiltInCategory.OST_Lines).Select(s=>new Pick(s.Id.GetIdValue(),s.Name)).ToList()):null;
            ComboBox windowTag=null,doorTag=null,dimension=null;
            if(Kind==DrawingKind.WindowsDoors)
            {
                var none=new Pick(-1,"Не создавать");
                windowTag=w.Choice("Марка окон",new[]{none}.Concat(Types<FamilySymbol>(Doc,t=>t.Category?.Id.GetIdValue()==(int)BuiltInCategory.OST_WindowTags)));
                doorTag=w.Choice("Марка дверей",new[]{none}.Concat(Types<FamilySymbol>(Doc,t=>t.Category?.Id.GetIdValue()==(int)BuiltInCategory.OST_DoorTags)));
                dimension=w.Choice("Размерный стиль",new[]{none}.Concat(Types<DimensionType>(Doc,t=>t.StyleType==DimensionStyleType.Linear)));
            }
            w.Pair(scope,level);w.Pair(scale,margin);w.Pair(offset,depth);if(step!=null&&ignore!=null)w.Pair(step,ignore);if(number!=null&&shift!=null)w.Pair(number,shift);
            if(windowTag!=null){Action tags=()=>{windowTag.IsEnabled=windows.IsChecked==true;doorTag.IsEnabled=doors.IsChecked==true;};windows.Checked+=(s,e)=>tags();windows.Unchecked+=(s,e)=>tags();doors.Checked+=(s,e)=>tags();doors.Unchecked+=(s,e)=>tags();tags();}
            w.Target=right;
            var section=w.Choice("Тип разреза",Types<ViewFamilyType>(Doc,t=>t.ViewFamily==ViewFamily.Section));
            var template=w.Choice("Шаблон вида",new[]{new Pick(-1,"Без шаблона")}.Concat(Types<View>(Doc,v=>v.IsTemplate&&v.ViewType==ViewType.Section)));
            template.SelectionChanged+=(s,e)=>scale.IsEnabled=ToolWindow.Id(template)<0;
            var viewport=w.Choice("Тип видового экрана",new[]{new Pick(-1,"По умолчанию")}.Concat(new FilteredElementCollector(Doc).OfClass(typeof(ElementType)).Cast<ElementType>().Where(t=>t.get_Parameter(BuiltInParameter.VIEWPORT_ATTR_LABEL_TAG)!=null).Select(t=>new Pick(t.Id.GetIdValue(),t.Name))));
            var destination=w.Choice("Разместить на листе",new[]{new Pick(0,"Существующем"),new Pick(1,"Новом")});
            var sheet=w.Choice("Существующий лист",new FilteredElementCollector(Doc).OfClass(typeof(ViewSheet)).Cast<ViewSheet>().Where(s=>!s.IsPlaceholder).OrderBy(s=>s.SheetNumber).Select(s=>new Pick(s.Id.GetIdValue(),s.SheetNumber+" · "+s.Name)));
            var block=w.Choice("Тип рамки нового листа",Types<FamilySymbol>(Doc,t=>t.Category?.Id.GetIdValue()==(int)BuiltInCategory.OST_TitleBlocks));
            level.IsEnabled=ToolWindow.Id(scope)==3;scope.SelectionChanged+=(s,e)=>level.IsEnabled=ToolWindow.Id(scope)==3;
            block.IsEnabled=false;destination.SelectionChanged+=(s,e)=>{bool create=ToolWindow.Id(destination)==1;block.IsEnabled=create;sheet.IsEnabled=!create;};
            var gap=w.Text("Зазор между видовыми экранами, мм на листе","5");
            var stamp=w.Text("Резерв снизу под штамп, мм (0 — без резерва)","0");
            w.Pair(gap,stamp);
            if(Kind==DrawingKind.WindowsDoors)w.Note("Неповторяющиеся размещённые типы окон и дверей. Существующие экраны и спецификации учитываются при размещении.");
            var result=new DrawingSettings();
            w.Validate=()=>
            {
                result.Scope=(int)ToolWindow.Id(scope);result.Level=result.Scope==3?ToolWindow.Id(level):-1;result.Windows=windows?.IsChecked==true;result.Doors=doors?.IsChecked==true;
                if(Kind==DrawingKind.WindowsDoors&&!result.Windows&&!result.Doors)throw new ArgumentException("Выберите окна и/или двери.");
                result.Scale=ToolWindow.Id(template)<0?ToolMath.Whole(ToolWindow.Number(scale,"Масштаб",1,1000)):50;result.Margin=Feet(ToolWindow.Number(margin,"Отступ",0,10000));result.Offset=Feet(ToolWindow.Number(offset,"Смещение",1,10000));result.Depth=Feet(ToolWindow.Number(depth,"Глубина",1,10000));
                result.ArcStep=Feet(step==null?100:ToolWindow.Number(step,"Шаг дуги",10,10000));result.Ignore=Feet(ignore==null?0:ToolWindow.Number(ignore,"Короткие участки",0,10000));result.StartNumber=number==null?1:ToolMath.Whole(ToolWindow.Number(number,"Первый номер",1,10000));result.Shift=shift==null?0:ToolMath.Whole(ToolWindow.Number(shift,"Сдвиг",0,10000));result.Reverse=reverse?.IsChecked==true;
                result.SectionType=ToolWindow.Id(section);result.Template=ToolWindow.Id(template);result.ViewportType=ToolWindow.Id(viewport);result.NewSheet=ToolWindow.Id(destination)==1;result.SheetId=result.NewSheet?-1:ToolWindow.Id(sheet);result.TitleBlock=result.NewSheet?ToolWindow.Id(block):-1;result.Gap=Feet(ToolWindow.Number(gap,"Зазор",0,1000));
                result.WindowTag=windowTag==null?-1:ToolWindow.Id(windowTag);result.DoorTag=doorTag==null?-1:ToolWindow.Id(doorTag);result.DimensionType=dimension==null?-1:ToolWindow.Id(dimension);result.LineStyle=lineStyle==null?-1:ToolWindow.Id(lineStyle);
                result.Stamp=Feet(ToolWindow.Number(stamp,"Зона штампа",0,500));
            };
            return w.Show(Owner)?result:null;
        }
        private ViewSection Section(string name,string key,XYZ origin,XYZ direction,double width,double height)
        {
            direction=direction.Normalize();var transform=Transform.Identity;transform.Origin=origin;transform.BasisZ=direction;transform.BasisY=XYZ.BasisZ;transform.BasisX=XYZ.BasisZ.CrossProduct(direction).Normalize();
            var box=new BoundingBoxXYZ{Transform=transform,Min=new XYZ(-width/2,-height/2,0),Max=new XYZ(width/2,height/2,options.Depth)};
            var view=ViewSection.CreateSection(Doc,ARV.Common.ElementIds.Create(options.SectionType),box);var names=new HashSet<string>(new FilteredElementCollector(Doc).OfClass(typeof(View)).Cast<View>().Select(v=>v.Name),StringComparer.OrdinalIgnoreCase);view.Name=UniqueName(name,names);
            view.CropBoxActive=true;view.CropBoxVisible=false;
            if(options.Template>0){var id=ARV.Common.ElementIds.Create(options.Template);if(!view.IsValidViewTemplate(id))throw new InvalidOperationException("Несовместимый шаблон разреза.");view.ViewTemplateId=id;view.ApplyViewTemplateParameters((View)Doc.GetElement(id));}
            else view.Scale=options.Scale;
            DrawingStamp.Write(view,key);
            Doc.Regenerate();if(!view.CropBoxActive)throw new InvalidOperationException("Шаблон отключает границы вида.");return view;
        }
        private List<ViewSection> WindowDoor(Element e,string key)
        {
            var instance=(FamilyInstance)e;var box=e.get_BoundingBox(null);if(box==null)throw new InvalidOperationException("Нет геометрии элемента.");
            var facing=new XYZ(instance.FacingOrientation.X,instance.FacingOrientation.Y,0).Normalize();var right=XYZ.BasisZ.CrossProduct(-facing).Normalize();var center=box.Transform.OfPoint((box.Min+box.Max)/2);
            var corners=BoxCorners(box);double width=corners.Max(p=>p.DotProduct(right))-corners.Min(p=>p.DotProduct(right));double height=corners.Max(p=>p.Z)-corners.Min(p=>p.Z);
            string mark=RevitSupport.Text(e.get_Parameter(BuiltInParameter.ALL_MODEL_MARK));if(string.IsNullOrWhiteSpace(mark))mark=e.Name;
            var view=Section(Label+"_"+mark,key,center+facing*options.Offset,-facing,width+2*options.Margin,height+2*options.Margin);
            ArvId tagType=e.Category.Id.GetIdValue()==(int)BuiltInCategory.OST_Windows?options.WindowTag:options.DoorTag;
            if(tagType>0){var symbol=(FamilySymbol)Doc.GetElement(ARV.Common.ElementIds.Create(tagType));if(!symbol.IsActive){symbol.Activate();Doc.Regenerate();}var point=center-view.ViewDirection*((center-view.Origin).DotProduct(view.ViewDirection));IndependentTag.Create(Doc,symbol.Id,view.Id,new Reference(e),false,TagOrientation.Horizontal,point);}
            if(options.DimensionType>0)AddDimensions(instance,view,center,right,width,height);
            return new List<ViewSection>{view};
        }
        private void AddDimensions(FamilyInstance element,View view,XYZ center,XYZ right,double width,double height)
        {
            foreach(bool horizontal in new[]{true,false})
            {
                var a=element.GetReferences(horizontal?FamilyInstanceReferenceType.Left:FamilyInstanceReferenceType.Bottom);var b=element.GetReferences(horizontal?FamilyInstanceReferenceType.Right:FamilyInstanceReferenceType.Top);
                if(a.Count==0||b.Count==0){Warnings.Add(element.Id+": в семействе нет опор для "+(horizontal?"ширины":"высоты")+"; размер пропущен.");continue;}
                using(var item=new SubTransaction(Doc))
                {
                    item.Start();try{var refs=new ReferenceArray();refs.Append(a[0]);refs.Append(b[0]);var p=horizontal?center-XYZ.BasisZ*(height/2+Feet(5)*view.Scale):center+right*(width/2+Feet(5)*view.Scale);p-=view.ViewDirection*((p-view.Origin).DotProduct(view.ViewDirection));if(Doc.Create.NewDimension(view,Line.CreateUnbound(p,horizontal?right:XYZ.BasisZ),refs,(DimensionType)Doc.GetElement(ARV.Common.ElementIds.Create(options.DimensionType)))==null)throw new InvalidOperationException("Размер не создан.");if(item.Commit()!=TransactionStatus.Committed)throw new InvalidOperationException("Размер не подтверждён.");}
                    catch(Autodesk.Revit.Exceptions.RegenerationFailedException){throw;}
                    catch(Exception ex){if(item.GetStatus()==TransactionStatus.Started)item.RollBack();Warnings.Add(element.Id+": размер пропущен — "+ex.Message);}
                }
            }
        }
        private List<ViewSection> BoundaryViews(Element e,string key)
        {
            Room room=e as Room;var curves=room!=null?RoomLoops(room).SelectMany(l=>l).ToList():new List<Curve>{((LocationCurve)e.Location).Curve};
            var bbox=e.get_BoundingBox(null);if(bbox==null)throw new InvalidOperationException("Нет габаритов.");double bottom=room!=null?((Level)Doc.GetElement(room.LevelId)).Elevation+(room.get_Parameter(BuiltInParameter.ROOM_LOWER_OFFSET)?.AsDouble()??0):bbox.Min.Z;
            double height=room?.UnboundedHeight??bbox.Max.Z-bbox.Min.Z;var result=new List<ViewSection>();int number=options.StartNumber;
            if(room!=null){double area=curves.Sum(c=>{var a=c.GetEndPoint(0);var b=c.GetEndPoint(1);return a.X*b.Y-b.X*a.Y;});if(area>0)curves=curves.AsEnumerable().Reverse().Select(c=>c.CreateReversed()).ToList();curves=ToolMath.Rotate(curves,options.Shift);}
            foreach(var curve in curves)
            {
                if(curve.Length<options.Ignore){if(room!=null)PlanLabel(curve.GetEndPoint(0),"линия сгиба",null);continue;}
                int count=curve is Line?1:ToolMath.SegmentCount(curve.Length,options.ArcStep);
                for(int part=0;part<count;part++)
                {
                    var a=curve.Evaluate((double)part/count,true);var b=curve.Evaluate((double)(part+1)/count,true);var middle=curve.Evaluate((part+.5)/count,true);var tangent=new XYZ(b.X-a.X,b.Y-a.Y,0).Normalize();var inward=XYZ.BasisZ.CrossProduct(tangent).Normalize();
                    if(room!=null){var probe=new XYZ(middle.X,middle.Y,bottom+Feet(100));if(!room.IsPointInRoom(probe+inward*Feet(10)))inward=-inward;if(!room.IsPointInRoom(probe+inward*Feet(10)))throw new InvalidOperationException("Не определена сторона помещения.");}
                    else if(options.Reverse)inward=-inward;
                    var origin=new XYZ(middle.X,middle.Y,bottom+height/2)+inward*options.Offset;
                    var view=Section(Label+"_"+(room?.Number??e.Id.ToString())+"_"+number,key,origin,-inward,a.DistanceTo(b)+2*options.Margin,height+2*options.Margin);
                    result.Add(view);if(room!=null)PlanLabel(a,number.ToString(),b);number++;
                }
            }
            return result;
        }
        private void PlanLabel(XYZ point,string text,XYZ end)
        {
            if(!(Doc.ActiveView is ViewPlan plan))throw new InvalidOperationException("Для обозначений развёртки откройте план помещения.");double z=plan.GenLevel.Elevation;
            if(end!=null){var curve=Doc.Create.NewDetailCurve(plan,Line.CreateBound(new XYZ(point.X,point.Y,z),new XYZ(end.X,end.Y,z)));if(options.LineStyle>0)curve.LineStyle=Doc.GetElement(ARV.Common.ElementIds.Create(options.LineStyle));}
            var type=Doc.GetDefaultElementTypeId(ElementTypeGroup.TextNoteType);if(type==ElementId.InvalidElementId)throw new InvalidOperationException("Нет типа текста для обозначений.");TextNote.Create(Doc,plan.Id,new XYZ(point.X+Feet(50),point.Y+Feet(50),z),text,type);
        }
        private void Place(ViewSheet sheet,View view)
        {
            Doc.Regenerate();var paper=sheet.Outline;var frame=SheetMargins.Frame(paper.Min.U,paper.Min.V,paper.Max.U,paper.Max.V);frame.Bottom+=options.Stamp;var occupied=new List<ToolMath.Rect>();
            foreach(var vp in new FilteredElementCollector(Doc,sheet.Id).OfClass(typeof(Viewport)).Cast<Viewport>())occupied.Add(Bounds(vp));
            foreach(var schedule in new FilteredElementCollector(Doc,sheet.Id).OfClass(typeof(ScheduleSheetInstance)).Cast<ScheduleSheetInstance>()){var b=schedule.get_BoundingBox(sheet);if(b!=null)occupied.Add(new ToolMath.Rect(b.Min.X,b.Min.Y,b.Max.X,b.Max.Y));}
            if(!Viewport.CanAddViewToSheet(Doc,sheet.Id,view.Id))throw new InvalidOperationException("Вид нельзя разместить на листе.");
            var viewport=Viewport.Create(Doc,sheet.Id,view.Id,XYZ.Zero);if(options.ViewportType>0)viewport.ChangeTypeId(ARV.Common.ElementIds.Create(options.ViewportType));Doc.Regenerate();var size=Bounds(viewport);
            var target=ToolMath.Pack(size.Width,size.Height,new ToolMath.Rect(frame.Left,frame.Bottom,frame.Right,frame.Top),occupied,options.Gap);
            viewport.SetBoxCenter(viewport.GetBoxCenter()+new XYZ(target.Left-size.Left,target.Bottom-size.Bottom,0));Doc.Regenerate();var actual=Bounds(viewport);
            if(!ToolMath.Fits(actual.Left,actual.Bottom,actual.Right,actual.Top,frame.Left,frame.Bottom,frame.Right,frame.Top)||occupied.Any(r=>r.Intersects(actual,options.Gap)))throw new InvalidOperationException("Экран пересекает существующие объекты или поля листа. Изменения элемента отменены.");
        }
        private static ToolMath.Rect Bounds(Viewport viewport)
        {var box=viewport.GetBoxOutline();var rect=new ToolMath.Rect(box.MinimumPoint.X,box.MinimumPoint.Y,box.MaximumPoint.X,box.MaximumPoint.Y);try{var label=viewport.GetLabelOutline();rect=rect.Union(new ToolMath.Rect(label.MinimumPoint.X,label.MinimumPoint.Y,label.MaximumPoint.X,label.MaximumPoint.Y));}catch(Autodesk.Revit.Exceptions.InvalidOperationException){}return rect;}
        private static List<XYZ> BoxCorners(BoundingBoxXYZ box)
        {var result=new List<XYZ>();foreach(double x in new[]{box.Min.X,box.Max.X})foreach(double y in new[]{box.Min.Y,box.Max.Y})foreach(double z in new[]{box.Min.Z,box.Max.Z})result.Add(box.Transform.OfPoint(new XYZ(x,y,z)));return result;}
    }
    [Transaction(TransactionMode.Manual)]public sealed class WindowsDoorsCommand:DrawingV2Command {internal override DrawingKind Kind=>DrawingKind.WindowsDoors;}
    [Transaction(TransactionMode.Manual)]public sealed class CurtainsCommand:DrawingV2Command {internal override DrawingKind Kind=>DrawingKind.Curtain;}
    [Transaction(TransactionMode.Manual)]public sealed class RoomScanCommand:DrawingV2Command {internal override DrawingKind Kind=>DrawingKind.Room;}
    internal static class DrawingStamp
    {
        private static readonly Guid Id=new Guid("0966dab2-991e-462d-bbcb-a8f8d4121995");
        internal static string Read(Element element){var s=Schema.Lookup(Id);if(s==null)return null;var e=element.GetEntity(s);return e.IsValid()?e.Get<string>(s.GetField("Source")):null;}
        internal static void Write(Element element,string value){var s=Schema.Lookup(Id);if(s==null){var b=new SchemaBuilder(Id);b.SetSchemaName("ARV_DrawingSources");b.SetReadAccessLevel(AccessLevel.Public);b.SetWriteAccessLevel(AccessLevel.Public);b.AddSimpleField("Source",typeof(string));s=b.Finish();}var e=new Entity(s);e.Set(s.GetField("Source"),value);element.SetEntity(e);}
    }
}
