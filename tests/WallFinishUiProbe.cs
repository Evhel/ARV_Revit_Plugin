using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ARV.Productivity;
internal static class WallFinishUiProbe
{
    private static int checks;
    private static void Check(bool ok,string text){if(!ok)throw new Exception(text);checks++;}
    private static T Field<T>(Window w,string name) where T:class => (T)w.FindName(name);
    private static WallFinishOptions Read(Window w,bool create)=>(WallFinishOptions)w.GetType().GetMethod("Read",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(w,new object[]{create});
    private static List<WallFinishRow> Rows(Window w)=>((ICollectionView)Field<DataGrid>(w,"VariantsGrid").ItemsSource).SourceCollection.Cast<WallFinishRow>().ToList();
    private static WallFinishCatalog Demo()
    {
        var c=new WallFinishCatalog();c.Levels.Add(new WFChoice{Uid="L1",Name="01_Этаж_+0,000"});c.Levels.Add(new WFChoice{Uid="L2",Name="02_Этаж_+3,000"});
        c.RoomParameters.Add(new WFParameter{Key="number",Name="Номер"});c.RoomParameters.Add(new WFParameter{Key="finish",Name="Отделка стен"});c.WallParameters.Add(new WFParameter{Key="bind",Name="ADSK_Группирование"});c.TypeParameters.Add(new WFParameter{Key="model",Name="Группа модели"});
        c.WallTypes.Add(new WFWallType{Uid="paint",Name="Отделка_штукатурка_20",WidthMm=20,Values=new Dictionary<string,WFValue>{{"model",new WFValue{Key="S:Отделка",Text="Отделка"}}}});
        c.WallTypes.Add(new WFWallType{Uid="tile",Name="Отделка_плитка_80",WidthMm=80,Values=new Dictionary<string,WFValue>{{"model",new WFValue{Key="S:Отделка",Text="Отделка"}}}});
        c.WallTypes.Add(new WFWallType{Uid="base",Name="Монолит_200",WidthMm=200,Values=new Dictionary<string,WFValue>{{"model",new WFValue{Key="S:Основа",Text="Основа"}}}});
        c.BaseNames["concrete"]="ADSK_Внутренняя_ЖБ_200";c.BaseNames["partition"]="ADSK_Перегородка_ГКЛ_125";
        c.Rooms.Add(new WFRoom{Uid="r1",LevelUid="L1",Bases=new List<string>{"concrete","partition"},Values=new Dictionary<string,WFValue>{{"finish",new WFValue{Key="S:Сухие",Text="Сухие помещения"}}}});
        c.Rooms.Add(new WFRoom{Uid="r2",LevelUid="L1",Bases=new List<string>{"concrete"},Values=new Dictionary<string,WFValue>{{"finish",new WFValue{Key="S:Мокрые",Text="Мокрые помещения"}}}});
        c.Rooms.Add(new WFRoom{Uid="r3",LevelUid="L2",Bases=new List<string>{"partition"},Values=new Dictionary<string,WFValue>{{"finish",new WFValue{Key="S:Сухие",Text="Сухие помещения"}}}});return c;
    }
    private static Window Window(WallFinishCatalog c,FinishSettingsSet settings,Action<FinishSettingsSet> save)
    {
        var ctor=typeof(WallFinishWindow).GetConstructor(BindingFlags.Instance|BindingFlags.NonPublic,null,new[]{typeof(WallFinishCatalog),typeof(FinishSettingsSet),typeof(Action<FinishSettingsSet>)},null);
        return (Window)ctor.Invoke(new object[]{c,settings,save});
    }
    private static void Render(Window w,string file,int dpi)
    {
        w.Left=-20000;w.Top=-20000;w.Show();w.UpdateLayout();
        var root=(FrameworkElement)w.Content;double width=root.ActualWidth,height=root.ActualHeight;root.UpdateLayout();
        var grid=Field<DataGrid>(w,"VariantsGrid");Check(grid.Columns[0].ActualWidth>180&&grid.Columns[1].ActualWidth>220,"readable mapping column widths");
        var bitmap=new RenderTargetBitmap((int)(width*dpi/96),(int)(height*dpi/96),dpi,dpi,PixelFormats.Pbgra32);var visual=new DrawingVisual();using(var drawing=visual.RenderOpen()){drawing.DrawRectangle(w.Background,null,new Rect(0,0,width,height));}bitmap.Render(visual);bitmap.Render(root);
        var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));using(var stream=File.Create(file))encoder.Save(stream);w.Hide();
    }
    [STAThread] public static void Main(string[] args)
    {
        AppDomain.CurrentDomain.AssemblyResolve+=(s,e)=>{string path=Path.Combine(@"C:\Program Files\Autodesk\Revit 2022",new AssemblyName(e.Name).Name+".dll");return File.Exists(path)?Assembly.LoadFrom(path):null;};
        var app=new Application();var catalog=Demo();FinishSettingsSet saved=null;var window=Window(catalog,new FinishSettingsSet(),o=>saved=FinishSettingsSet.Deserialize(FinishSettingsSet.Serialize(o)));
        Check(window.ResizeMode==ResizeMode.NoResize&&window.Width*window.Height<1180*780*.55,"fixed compact window");
        Check(window.WindowStartupLocation==WindowStartupLocation.Manual,"owner monitor positioning");
        Check(Field<DataGrid>(window,"VariantsGrid").Columns.Count==2&&!Field<DataGrid>(window,"VariantsGrid").IsReadOnly,"two editable columns without boundary");
        var initial=Read(window,false);Check(initial.AllRooms&&initial.ByRoomHeight&&initial.Join&&initial.MaxThicknessMm==100,"wall defaults");
        Check(Field<ComboBox>(window,"ProfileCombo").SelectedValue.ToString()=="Wall.Clean","clean walls initially");
        Check(!Field<TextBox>(window,"HeightText").IsEnabled&&!Field<ComboBox>(window,"LevelCombo").IsEnabled,"disabled height and level");
        Check(Rows(window).Count==3&&Rows(window).All(r=>r.FinishChoices.Count==3),"wall bases and thickness filtering");
        Check(!Field<ComboBox>(window,"GroupParameterCombo").IsEditable&&!Field<ComboBox>(window,"RoomParameterCombo").IsEditable,"room parameters are lists, not editable text");
        Field<ComboBox>(window,"GroupParameterCombo").SelectedItem=catalog.RoomParameters.Single(p=>p.Key=="number");Check(Rows(window).Count==2,"group changed immediately on selection");
        Field<ComboBox>(window,"GroupParameterCombo").SelectedItem=catalog.RoomParameters.Single(p=>p.Key=="finish");Check(Rows(window).Count==3,"original grouping immediately restored");
        bool refused=false;try{Read(window,true);}catch(TargetInvocationException e){refused=e.InnerException is ArgumentException;}Check(refused,"no finish types refused");
        foreach(var row in Rows(window))row.SelectedTypeUid=row.GroupKey=="S:Мокрые"?"tile":"paint";
        Field<DataGrid>(window,"VariantsGrid").Items.Refresh();Check(Read(window,true).Rules.Any(r=>r.FinishUid=="tile"),"types applied");
        Field<ComboBox>(window,"ProfileCombo").SelectedValue="Wall.Rough";Check(Rows(window).All(r=>string.IsNullOrEmpty(r.SelectedTypeUid)),"rough types independent");
        Field<CheckBox>(window,"ByRoomHeightBox").IsChecked=false;Field<TextBox>(window,"HeightText").Text="3100";foreach(var row in Rows(window))row.SelectedTypeUid="paint";
        Field<ComboBox>(window,"ProfileCombo").SelectedValue="Wall.Clean";Check(Read(window,false).ByRoomHeight&&Rows(window).Any(r=>r.SelectedTypeUid=="tile"),"clean settings restored on switch");
        catalog.SelectedRoomUids.Add("r2");Field<RadioButton>(window,"SelectedRoomsRadio").IsChecked=true;Check(Rows(window).Count==1&&Read(window,false).Scope==2,"preselected rooms scope");
        catalog.SelectedRoomUids.Clear();Field<RadioButton>(window,"AllRoomsRadio").IsChecked=true;
        Field<RadioButton>(window,"SelectedRoomsRadio").IsChecked=true;Check(Rows(window).Count==3&&Field<TextBlock>(window,"StatusText").Text.Contains("выберите"),"empty selection deferred prompt");
        Field<RadioButton>(window,"AllRoomsRadio").IsChecked=true;
        window.GetType().GetMethod("Save_Click",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(window,new object[]{null,new RoutedEventArgs()});
        Check(saved!=null&&saved.Get("Wall.Rough","Wall").HeightMm==3100&&saved.Get("Wall.Clean","Wall").Rules.Any(r=>r.FinishUid=="tile"),"save both wall variants");
        var partial=FinishSettingsSet.Deserialize(FinishSettingsSet.Serialize(saved));partial.Get("Wall.Clean","Wall").Rules.First(r=>r.GroupKey=="S:Мокрые").FinishUid="deleted";
        var missing=Window(catalog,partial,null);Check(Rows(missing).Single(r=>r.GroupKey=="S:Мокрые").SelectedTypeUid==""&&Rows(missing).Any(r=>r.SelectedTypeUid=="paint"),"partial missing settings");missing.Close();
        Directory.CreateDirectory(args[0]);var preview=Window(catalog,saved,null);Render(preview,Path.Combine(args[0],"wall-finish-96.png"),96);Render(preview,Path.Combine(args[0],"wall-finish-144.png"),144);preview.Close();
        foreach(string kind in new[]{"Floor","Ceiling","Plinth"})
        {
            var c=Demo();c.Kind=kind;c.BaseNames["*"]="Помещения";foreach(var room in c.Rooms)room.Bases=new List<string>{"*"};
            c.RoomParameters.Single(p=>p.Key=="finish").Name=FinishSettingsSet.Default(kind).GroupParameterName;

            if(kind=="Floor"||kind=="Plinth")foreach(var t in c.WallTypes)t.Values["model"]=new WFValue{Key=kind=="Floor"?"S:Пол":"S:Отделка плинтус",Text=kind=="Floor"?"Пол":"Отделка плинтус"};
            var set=new FinishSettingsSet();set.Get(kind,kind).Rules.Add(new WallFinishRule{GroupKey="S:Мокрые",BaseKey="*",FinishUid="tile"});set.Get(kind,kind).Rules.Add(new WallFinishRule{GroupKey="S:Сухие",BaseKey="*",FinishUid="paint"});
            var w=Window(c,set,null);if(kind=="Floor"||kind=="Plinth")Check(Read(w,false).TypeValueKey==(kind=="Floor"?"S:Пол":"S:Отделка плинтус"),kind+" default model group value");Check(Read(w,false).RoomParameterName=="Номер",kind+" room number default");Check(Rows(w).Count==2&&Rows(w).All(r=>r.BaseKey=="*"),kind+" one row per parameter value");
            Check(Read(w,true).GroupParameterName==FinishSettingsSet.Default(kind).GroupParameterName,kind+" grouping defaults");
            if(kind=="Plinth")
            {
                Check(Read(w,false).HeightMm==100&&!Read(w,false).RoomBounding&&!Read(w,false).Join&&Field<CheckBox>(w,"RoomBoundingBox").Visibility==Visibility.Collapsed,"plinth height and no join/bounding");
                Check(Field<CheckBox>(w,"ByRoomHeightBox").Visibility==Visibility.Collapsed&&w.Title=="ARV — Плинтусы"&&Field<TextBlock>(w,"OffsetLabel").Text=="Отступ от низа помещения, мм","plinth compact manual height UI");
            }
            else Check(Field<ComboBox>(w,"PlacementCombo").Visibility==Visibility.Visible&&Field<CheckBox>(w,"JoinBox").Visibility==Visibility.Collapsed,kind+" placement and no wall controls");
            if(kind=="Ceiling")
            {
                Field<ComboBox>(w,"PlacementCombo").SelectedValue="Room";Check(!Field<TextBox>(w,"OffsetText").IsEnabled&&Read(w,false).Placement=="Room","ceiling room mode ignores offset");
                Field<ComboBox>(w,"PlacementCombo").SelectedValue="Slab";Check(!Field<TextBox>(w,"OffsetText").IsEnabled,"ceiling slab ignores offset");
                Field<ComboBox>(w,"PlacementCombo").SelectedValue="Level";Check(Field<TextBox>(w,"OffsetText").IsEnabled,"ceiling level offset enabled");
            }
            if(kind=="Floor")
            {
                Check(!Field<TextBox>(w,"OffsetText").IsEnabled,"floor slab exact contact without offset");
                Field<ComboBox>(w,"PlacementCombo").SelectedValue="Room";Check(Field<TextBox>(w,"OffsetText").IsEnabled,"floor lower boundary unchanged");
                Field<ComboBox>(w,"PlacementCombo").SelectedValue="Slab";
            }
            Render(w,Path.Combine(args[0],kind.ToLowerInvariant()+"-finish-96.png"),96);Render(w,Path.Combine(args[0],kind.ToLowerInvariant()+"-finish-144.png"),144);w.Close();
        }
        var floorCatalog=new FloorScheduleCatalog{Levels=new List<WFChoice>{new WFChoice{Uid="L1",Name="01_Этаж"}},Sources=new List<WFParameter>{new WFParameter{Key="source",Name="ADSK_Группирование"}},Targets=new List<WFParameter>{new WFParameter{Key="target",Name="ВО_Элемент_СписокНомеров"}}};
        var floorWindow=new FloorScheduleWindow(floorCatalog);
        Check((Field<ComboBox>(floorWindow,"SourceCombo").SelectedItem as WFParameter)?.Key=="source"&&(Field<ComboBox>(floorWindow,"TargetCombo").SelectedItem as WFParameter)?.Key=="target","floor schedule default instance parameters");
        Check(!Field<ComboBox>(floorWindow,"LevelCombo").IsEnabled,"floor schedule level inactive initially");
        Field<RadioButton>(floorWindow,"LevelRadio").IsChecked=true;Check(Field<ComboBox>(floorWindow,"LevelCombo").IsEnabled,"floor schedule level scope activates selector");
        var floorOptions=floorWindow.GetType().GetMethod("ReadOptions",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(floorWindow,null) as FloorScheduleOptions;
        Check(floorOptions.Scope==2&&floorOptions.LevelUid=="L1","floor schedule selected level preserved");
        var floorRoot=(FrameworkElement)floorWindow.Content;floorWindow.Show();floorWindow.UpdateLayout();double fw=floorRoot.ActualWidth,fh=floorRoot.ActualHeight;
        var fb=new RenderTargetBitmap((int)fw,(int)fh,96,96,PixelFormats.Pbgra32);var fv=new DrawingVisual();using(var dc=fv.RenderOpen()){dc.DrawRectangle(floorWindow.Background,null,new Rect(0,0,fw,fh));}fb.Render(fv);fb.Render(floorRoot);var fe=new PngBitmapEncoder();fe.Frames.Add(BitmapFrame.Create(fb));using(var fs=File.Create(Path.Combine(args[0],"floor-schedule-96.png")))fe.Save(fs);floorWindow.Close();
        Console.WriteLine("PASS: "+checks+" compact finish UI, profiles, scopes, grouping and restore checks. No Revit execution.");
    }
}
