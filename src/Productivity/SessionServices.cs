#if REVIT2024
using ArvId = System.Int64;
#else
using ArvId = System.Int32;
#endif
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Events;
using Autodesk.Revit.UI;
using Autodesk.Revit.UI.Events;
using ARV.Common;
using Microsoft.Win32;
using ToggleButton=System.Windows.Controls.Primitives.ToggleButton;

namespace ARV.Productivity
{
    public static class SessionServices
    {
        private static UIApplication app;
        private static SelectionPalette palette;
        private static bool idleAttached;
        private static long nextIdle;
        private static readonly List<TemporaryColors> temporary=new List<TemporaryColors>();
        internal static void Ensure(UIApplication current)
        {
            if(app==null){app=current;app.Application.DocumentSaving+=OnSaving;app.Application.DocumentSavingAs+=OnSavingAs;}
            if(!idleAttached){app.Idling+=OnIdle;idleAttached=true;nextIdle=0;}
        }
        public static void Stop()
        {
            if(app!=null){if(idleAttached)app.Idling-=OnIdle;app.Application.DocumentSaving-=OnSaving;app.Application.DocumentSavingAs-=OnSavingAs;}
            palette?.Close();palette=null;app=null;idleAttached=false;
        }
        internal static void ShowPalette(UIApplication current)
        {
            Ensure(current);if(palette==null||!palette.IsVisible){palette=new SelectionPalette(current);palette.Closed+=(s,e)=>palette=null;palette.Show();}else palette.Close();
        }
        internal static void Track(Document doc,View view,IEnumerable<ElementId> created)
        {temporary.Add(new TemporaryColors{Doc=doc,ViewId=view.Id,Created=created.ToList()});if(app!=null)Ensure(app);}
        internal static void PromoteFilter(Document doc,ElementId id)
        {foreach(var state in temporary.Where(t=>ReferenceEquals(t.Doc,doc)))state.Created.RemoveAll(item=>item==id);}
        private static void OnIdle(object sender,IdlingEventArgs e)
        {
            if((palette==null||!palette.IsVisible)&&temporary.Count==0){if(idleAttached&&app!=null)app.Idling-=OnIdle;idleAttached=false;return;}
            long now=System.Diagnostics.Stopwatch.GetTimestamp();if(now<nextIdle)return;nextIdle=now+System.Diagnostics.Stopwatch.Frequency/5;
            var ui=sender as UIApplication??app;if(ui==null)return;
            palette?.Filter(ui);
            foreach(var state in temporary.ToList())
            {
                if(!state.Doc.IsValidObject){temporary.Remove(state);continue;}
                if(state.Reported)continue; // Do not repeat a failed cleanup transaction on every idle cycle; saving retries explicitly.
                var view=state.Doc.GetElement(state.ViewId) as View;
                if(view==null||!view.IsInTemporaryViewMode(TemporaryViewMode.TemporaryViewProperties))Cleanup(state,false);
            }
        }
        private static void OnSaving(object sender,DocumentSavingEventArgs e){if(!BeforeSave(e.Document)&&e.Cancellable)e.Cancel();}
        private static void OnSavingAs(object sender,DocumentSavingAsEventArgs e){if(!BeforeSave(e.Document)&&e.Cancellable)e.Cancel();}
        private static bool BeforeSave(Document doc)
        {bool ok=true;foreach(var state in temporary.Where(t=>ReferenceEquals(t.Doc,doc)).ToList())ok=Cleanup(state,true)&&ok;return ok;}
        private static bool Cleanup(TemporaryColors state,bool restore)
        {
            var doc=state.Doc;if(doc.IsReadOnly||doc.IsModifiable)return false;
            try
            {
                using(var t=new Transaction(doc,"ARV — снять временную раскраску"))
                {
                    t.Start();var view=doc.GetElement(state.ViewId) as View;
                    if(restore&&view!=null&&view.IsInTemporaryViewMode(TemporaryViewMode.TemporaryViewProperties))view.EnableTemporaryViewPropertiesMode(ElementId.InvalidElementId);
                    foreach(var id in state.Created)if(doc.GetElement(id)!=null)doc.Delete(id);
                    RevitSupport.Commit(t);
                }
                temporary.Remove(state);return true;
            }
            catch(Exception ex)
            {if(!state.Reported){state.Reported=true;TaskDialog.Show("ARV — временная раскраска","Не удалось удалить временные фильтры: "+ex.Message+". Сохранение отменено, если событие допускает отмену. Снимите временный вид и повторите сохранение.");}return false;}
        }
        private sealed class TemporaryColors {internal Document Doc;internal ElementId ViewId;internal List<ElementId> Created;internal bool Reported;}
    }
    [Transaction(TransactionMode.Manual)]
    public sealed class SelectionPaletteCommand:ToolCommand
    {protected override Result Run(){SessionServices.ShowPalette(App);return Result.Succeeded;}}

    internal sealed class SelectionPalette:Window
    {
        private readonly UIApplication owner;
        private readonly WrapPanel buttons=new WrapPanel();
        private readonly HashSet<ArvId> enabled=new HashSet<ArvId>();
        private List<Pick> categories;
        private HashSet<ArvId> visible;
        private Document document;
        private bool filtering;
        private HashSet<ArvId> lastSelection;
        private readonly string settings=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"ARV","selection-panel.json");
        internal SelectionPalette(UIApplication app)
        {
            owner=app;Title="Панель выбора";Width=240;Height=34;MinHeight=0;MinWidth=0;ShowInTaskbar=false;ResizeMode=ResizeMode.NoResize;WindowStyle=WindowStyle.None;
            Resources.MergedDictionaries.Add(new ResourceDictionary{Source=new Uri("/Arv.Productivity;component/Common/ArvTheme.xaml",UriKind.Relative)});Style=(Style)FindResource("Arv.DialogWindow");
            new WindowInteropHelper(this){Owner=app.MainWindowHandle};UiSupport.Initialize(this);
            SourceInitialized+=(s,e)=>{var source=HwndSource.FromHwnd(new WindowInteropHelper(this).Handle);source?.AddHook(FirstClick);};
            var root=new DockPanel();var border=new Border{Padding=new Thickness(2),BorderThickness=new Thickness(1),BorderBrush=(Brush)FindResource("Arv.Border"),Child=root,ToolTip="Перетащите за край. Повторное нажатие «Панель выбора» на ленте закрывает плашку."};Content=border;
            border.MouseLeftButtonDown+=(s,e)=>{if(e.OriginalSource==border){DragMove();e.Handled=true;}};
            var header=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Top};DockPanel.SetDock(header,Dock.Right);root.Children.Add(header);
            var configure=new Button{Content=new Image{Width=20,Height=20,Source=GearImage()},ToolTip="Настройки категорий",Width=28,Height=28,MinWidth=0,MinHeight=0,Padding=new Thickness(0),Margin=new Thickness(1)};header.Children.Add(configure);configure.Click+=(s,e)=>{try{Configure();}catch(Exception ex){MessageBox.Show(this,ex.Message,"ARV — Панель выбора");}};
            var reset=new Button{Content="Сбросить",ToolTip="Разрешить все категории",Width=54,MinWidth=0,Height=28,Padding=new Thickness(2),FontSize=10,Margin=new Thickness(1)};header.Children.Add(reset);reset.Click+=(s,e)=>{enabled.Clear();Draw();};
            var scroll=new ScrollViewer{Content=buttons,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};root.Children.Add(scroll);
            scroll.ScrollChanged+=(s,e)=>{if(scroll.ViewportWidth>0&&Math.Abs(buttons.Width-scroll.ViewportWidth)>.1)buttons.Width=scroll.ViewportWidth;};
            Loaded+=(s,e)=>ResizeToCategories();
            PreviewKeyDown+=(s,e)=>{if(e.Key==System.Windows.Input.Key.Escape){Close();e.Handled=true;}};
            ReadDocument(app.ActiveUIDocument.Document);
            visible=File.Exists(settings)?Read(settings):new HashSet<ArvId>(new ArvId[]{(int)BuiltInCategory.OST_Walls,(int)BuiltInCategory.OST_Floors,(int)BuiltInCategory.OST_Doors,(int)BuiltInCategory.OST_Windows,(int)BuiltInCategory.OST_StructuralColumns});Draw();
        }
        private void ReadDocument(Document doc)
        {document=doc;categories=doc.Settings.Categories.Cast<Category>().Select(c=>new Pick(c.Id.GetIdValue(),c.Name)).OrderBy(c=>c.Name,StringComparer.CurrentCultureIgnoreCase).ToList();}
        private void Draw()
        {
            buttons.Children.Clear();
            foreach(var c in categories.Where(c=>visible.Contains(c.Id)))
            {
                var button=new ToggleButton{Width=28,Height=28,MinWidth=0,MinHeight=0,Padding=new Thickness(1),Margin=new Thickness(1),ToolTip=c.Name,IsChecked=enabled.Contains(c.Id),Focusable=false,ClickMode=ClickMode.Press,HorizontalContentAlignment=HorizontalAlignment.Center,VerticalContentAlignment=VerticalAlignment.Center};
                var frame=new FrameworkElementFactory(typeof(Border));frame.Name="Frame";frame.SetValue(Border.CornerRadiusProperty,new CornerRadius(3));frame.SetValue(Border.BorderThicknessProperty,new Thickness(1));frame.SetValue(Border.BorderBrushProperty,Brushes.Transparent);frame.SetValue(Border.BackgroundProperty,Brushes.Transparent);
                var content=new FrameworkElementFactory(typeof(ContentPresenter));content.SetValue(FrameworkElement.HorizontalAlignmentProperty,HorizontalAlignment.Center);content.SetValue(FrameworkElement.VerticalAlignmentProperty,VerticalAlignment.Center);content.SetValue(UIElement.IsHitTestVisibleProperty,false);frame.AppendChild(content);
                var template=new ControlTemplate(typeof(ToggleButton)){VisualTree=frame};
                var hover=new Trigger{Property=IsMouseOverProperty,Value=true};hover.Setters.Add(new Setter(Border.BackgroundProperty,new SolidColorBrush(System.Windows.Media.Color.FromRgb(240,232,245)),"Frame"));template.Triggers.Add(hover);
                var active=new Trigger{Property=ToggleButton.IsCheckedProperty,Value=true};active.Setters.Add(new Setter(Border.BackgroundProperty,new SolidColorBrush(System.Windows.Media.Color.FromRgb(221,200,236)),"Frame"));active.Setters.Add(new Setter(Border.BorderBrushProperty,new SolidColorBrush(System.Windows.Media.Color.FromRgb(87,0,127)),"Frame"));template.Triggers.Add(active);button.Template=template;
                var icon=NativeCategoryIcons.Find(c.Id,c.Name);button.Content=icon!=null?(object)new Image{Source=icon,Width=22,Height=22}:new TextBlock{Text=c.Name.Length>2?c.Name.Substring(0,2):c.Name,FontSize=10};
                button.Click+=(s,e)=>{if(button.IsChecked==true)enabled.Add(c.Id);else enabled.Remove(c.Id);Status();};buttons.Children.Add(button);
            }
            Status();
            ResizeToCategories();
        }
        private void ResizeToCategories()
        {int columns=Math.Max(1,Math.Min(16,double.IsInfinity(MaxWidth)?16:(int)((MaxWidth-92)/30)));int count=buttons.Children.Count;int used=Math.Min(columns,count);buttons.Width=used*30;Width=used*30+92;Height=Math.Max(1,(count+columns-1)/columns)*30+6;}
        private static ImageSource GearImage()
        {
            var image=new System.Windows.Media.Imaging.BitmapImage();image.BeginInit();image.CacheOption=System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
            image.UriSource=new Uri("pack://application:,,,/Arv.Productivity;component/Common/GearUi20.png",UriKind.Absolute);image.EndInit();image.Freeze();return image;
        }
        private static IntPtr FirstClick(IntPtr hwnd,int message,IntPtr wParam,IntPtr lParam,ref bool handled)
        {
            // Activate this floating window without consuming the initial mouse click.
            if(message==0x0021){handled=true;return new IntPtr(1);}return IntPtr.Zero;
        }
        private void Status(){lastSelection=null;}
        internal void Filter(UIApplication app)
        {
            if(filtering||!IsVisible||app.ActiveUIDocument==null)return;
            var ui=app.ActiveUIDocument;if(!ReferenceEquals(document,ui.Document)){ReadDocument(ui.Document);Draw();}
            if(enabled.Count==0)return;
            try
            {
                filtering=true;var selection=ui.Selection.GetElementIds();var current=new HashSet<ArvId>(selection.Select(id=>id.GetIdValue()));if(lastSelection!=null&&lastSelection.SetEquals(current))return;
                var filtered=selection.Where(id=>{var e=ui.Document.GetElement(id);return e?.Category!=null&&enabled.Contains(e.Category.Id.GetIdValue());}).ToList();
                if(filtered.Count!=selection.Count)ui.Selection.SetElementIds(filtered);
                lastSelection=new HashSet<ArvId>(filtered.Select(id=>id.GetIdValue()));
            }
            catch(Autodesk.Revit.Exceptions.InvalidOperationException){/* Selection may be owned by a running native command. Retry on the next idle event. */}
            finally{filtering=false;}
        }
        private void Configure()
        {
            var w=new ToolWindow("Панель выбора — категории",""){Width=540,Height=450};
            var search=w.Text("Поиск категории","");var rows=w.Checks("Категории Revit",categories,visible);
            search.TextChanged+=(s,e)=>{foreach(var row in rows)row.Visibility=((Pick)row.Tag).Name.IndexOf(search.Text,StringComparison.CurrentCultureIgnoreCase)>=0?System.Windows.Visibility.Visible:System.Windows.Visibility.Collapsed;};
            var bar=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(0,8,0,0)};w.Fields.Children.Insert(0,bar);
            var save=new Button{Content="Сохранить JSON",Margin=new Thickness(0,0,8,0)};var load=new Button{Content="Загрузить JSON"};bar.Children.Add(save);bar.Children.Add(load);
            save.Click+=(s,e)=>{try{var dialog=new SaveFileDialog{Filter="JSON|*.json",FileName="ARV_Панель_выбора.json"};if(dialog.ShowDialog(w)==true)Write(dialog.FileName,new HashSet<ArvId>(rows.Where(r=>r.IsChecked==true).Select(r=>((Pick)r.Tag).Id)));}catch(Exception ex){w.ErrorText.Text=ex.Message;}};
            load.Click+=(s,e)=>{var dialog=new OpenFileDialog{Filter="JSON|*.json"};if(dialog.ShowDialog(w)==true){try{var ids=Read(dialog.FileName);foreach(var row in rows)row.IsChecked=ids.Contains(((Pick)row.Tag).Id);}catch(Exception ex){w.ErrorText.Text=ex.Message;}}};
            if(!w.Show(owner.MainWindowHandle))return;visible=new HashSet<ArvId>(rows.Where(r=>r.IsChecked==true).Select(r=>((Pick)r.Tag).Id));enabled.IntersectWith(visible);Directory.CreateDirectory(Path.GetDirectoryName(settings));Write(settings,visible);Draw();
        }
        private static HashSet<ArvId> Read(string file){using(var stream=File.OpenRead(file)){var ids=(ArvId[])new DataContractJsonSerializer(typeof(ArvId[])).ReadObject(stream);return new HashSet<ArvId>(ids??new ArvId[0]);}}
        private static void Write(string file,HashSet<ArvId> ids){using(var stream=File.Create(file))new DataContractJsonSerializer(typeof(ArvId[])).WriteObject(stream,ids.OrderBy(x=>x).ToArray());}
    }
    internal static class NativeCategoryIcons
    {
        private static readonly Dictionary<ArvId,ImageSource> cache=new Dictionary<ArvId,ImageSource>();
        private static readonly Dictionary<ArvId,string> tokens=new Dictionary<ArvId,string>{
            {(int)BuiltInCategory.OST_Walls,"WALL"},{(int)BuiltInCategory.OST_Floors,"FLOOR"},{(int)BuiltInCategory.OST_Doors,"DOOR"},{(int)BuiltInCategory.OST_Windows,"WINDOW"},{(int)BuiltInCategory.OST_Ceilings,"CEILING"},{(int)BuiltInCategory.OST_Roofs,"ROOF"},{(int)BuiltInCategory.OST_Stairs,"STAIR"},{(int)BuiltInCategory.OST_Ramps,"RAMP"},{(int)BuiltInCategory.OST_Railings,"RAILING"},{(int)BuiltInCategory.OST_StructuralColumns,"STRUCTURAL_COLUMN"},{(int)BuiltInCategory.OST_StructuralFraming,"BEAM"},{(int)BuiltInCategory.OST_StructuralFoundation,"FOUNDATION"},{(int)BuiltInCategory.OST_Rooms,"ROOM"},{(int)BuiltInCategory.OST_Rebar,"REBAR"},{(int)BuiltInCategory.OST_Grids,"GRID"},{(int)BuiltInCategory.OST_Levels,"LEVEL"},{(int)BuiltInCategory.OST_TextNotes,"TEXT"},{(int)BuiltInCategory.OST_DuctCurves,"DUCT"},{(int)BuiltInCategory.OST_PipeCurves,"PIPE"}};
        internal static ImageSource Find(ArvId id,string name)
        {
            if(cache.TryGetValue(id,out ImageSource result))return result;
            try
            {
                var assembly=AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a=>a.GetName().Name=="AdWindows");var type=assembly?.GetType("Autodesk.Windows.ComponentManager");var ribbon=type?.GetProperty("Ribbon",BindingFlags.Public|BindingFlags.Static)?.GetValue(null);
                string token=tokens.TryGetValue(id,out string key)?key:null;result=Walk(ribbon,token,name,new HashSet<object>(),0);
            }
            catch(TargetInvocationException){}catch(AmbiguousMatchException){}
            cache[id]=result;return result;
        }
        private static ImageSource Walk(object item,string token,string label,HashSet<object> seen,int depth)
        {
            if(item==null||depth>12||!seen.Add(item))return null;var type=item.GetType();string id=type.GetProperty("Id")?.GetValue(item) as string??"";string text=type.GetProperty("Text")?.GetValue(item) as string??"";
            if(token!=null&&id.IndexOf(token,StringComparison.OrdinalIgnoreCase)>=0||text.Equals(label,StringComparison.CurrentCultureIgnoreCase))
            {var image=type.GetProperty("Image")?.GetValue(item) as ImageSource??type.GetProperty("LargeImage")?.GetValue(item) as ImageSource;if(image!=null)return image;}
            foreach(var property in new[]{"Tabs","Panels","Source","Items"})
            {
                var child=type.GetProperty(property)?.GetValue(item);if(child is IEnumerable children){foreach(var c in children){var image=Walk(c,token,label,seen,depth+1);if(image!=null)return image;}}
                else if(child!=null){var image=Walk(child,token,label,seen,depth+1);if(image!=null)return image;}
            }
            return null;
        }
    }
}
