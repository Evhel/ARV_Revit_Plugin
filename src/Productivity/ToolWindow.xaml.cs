#if REVIT2024
using ArvId = System.Int64;
#else
using ArvId = System.Int32;
#endif
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using ARV.Common;

namespace ARV.Productivity
{
    public partial class ToolWindow : Window
    {
        internal Action Validate;
        internal Panel Target;
        internal bool SettingsSaved;
        internal void AddSave(Action save)
        {
            var button=new Button{Content="Сохранить",Style=(Style)FindResource("Arv.Button"),HorizontalAlignment=HorizontalAlignment.Left};
            DockPanel.SetDock(button,Dock.Left);((DockPanel)RunButton.Parent).Children.Add(button);
            RoutedEventHandler changed=(s,e)=>{button.Content="Сохранить";button.ToolTip="Сохранить настройки в открытом проекте.";};
            AddHandler(TextBox.TextChangedEvent,new TextChangedEventHandler((s,e)=>changed(s,e)));AddHandler(System.Windows.Controls.Primitives.Selector.SelectionChangedEvent,new SelectionChangedEventHandler((s,e)=>changed(s,e)));AddHandler(System.Windows.Controls.Primitives.ToggleButton.CheckedEvent,changed);AddHandler(System.Windows.Controls.Primitives.ToggleButton.UncheckedEvent,changed);
            button.Click+=(s,e)=>{try{save();SettingsSaved=true;button.Content="Сохранено";button.ToolTip="Настройки сохранены для проекта. Сохраните файл RVT.";ErrorText.Text="";}catch(Exception ex){ErrorText.Text=ex.Message;}};
        }
        private Panel Destination=>Target??Fields;
        public ToolWindow() : this("Инструменты ARV", "Выберите настройки команды.") { }
        public ToolWindow(string title, string help)
        {InitializeComponent();UiSupport.Initialize(this);Title="ARV — "+title;Heading.Text=title;Help.Text=help;if(string.IsNullOrWhiteSpace(help))Help.Visibility=Visibility.Collapsed;}
        internal bool Show(IntPtr owner) {new WindowInteropHelper(this){Owner=owner};return ShowDialog()==true;}
        internal void Note(string text) {Destination.Children.Add(new TextBlock{Text=text,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,8),Style=(Style)FindResource("Arv.HelpText")});}
        private TextBlock Label(string text) {var label=new TextBlock{Text=text,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,4,0,3)};Destination.Children.Add(label);return label;}
        internal TextBox Text(string label,string value)
        {var caption=Label(label);var box=new TextBox{Text=value,Style=(Style)FindResource("Arv.TextBox")};Destination.Children.Add(box);caption.SetBinding(IsEnabledProperty,new System.Windows.Data.Binding("IsEnabled"){Source=box});return box;}
        internal ComboBox Choice(string label,IEnumerable<Pick> options,ArvId id=int.MinValue)
        {
            var caption=Label(label);var box=new ComboBox{ItemsSource=options.ToList(),DisplayMemberPath="Name",Style=(Style)FindResource("Arv.ComboBox")};
            box.SelectedItem=box.Items.Cast<Pick>().FirstOrDefault(p=>p.Id==id)??box.Items.Cast<Pick>().FirstOrDefault();Destination.Children.Add(box);caption.SetBinding(IsEnabledProperty,new System.Windows.Data.Binding("IsEnabled"){Source=box});return box;
        }
        internal CheckBox Check(string label,bool value=false)
        {var c=new CheckBox{Content=new TextBlock{Text=label,TextWrapping=TextWrapping.Wrap},IsChecked=value,Margin=new Thickness(0,4,0,4)};Destination.Children.Add(c);return c;}
        internal List<CheckBox> Checks(string label,IEnumerable<Pick> items,ISet<ArvId> selected=null,bool localScroll=true,double reservedHeight=100)
        {
            if(!string.IsNullOrEmpty(label))Label(label);var result=new List<CheckBox>();
            var all=new Button{Content="Выбрать все / снять выбор",Margin=new Thickness(0,0,0,4),Style=(Style)FindResource("Arv.Button")};Destination.Children.Add(all);
            var list=new StackPanel();
            if(localScroll){var scroll=new ScrollViewer{Content=list,Height=140,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};Destination.Children.Add(scroll);UiSupport.LimitList(scroll,BodyScroll,reservedHeight);}
            foreach(var item in items){var check=new CheckBox{Content=new TextBlock{Text=item.Name,TextWrapping=TextWrapping.Wrap},IsChecked=selected?.Contains(item.Id)==true,Tag=item,Margin=new Thickness(0,3,0,3)};(localScroll?list:Destination).Children.Add(check);result.Add(check);}
            all.Click+=(s,e)=>{var visible=result.Where(c=>c.Visibility==Visibility.Visible).ToList();bool value=visible.Any(c=>c.IsChecked!=true);foreach(var c in visible)c.IsChecked=value;};return result;
        }
        internal void Pair(Control first,Control second)
        {
            var parent=first?.Parent as Panel;if(parent==null||second?.Parent!=parent)return;
            int a=parent.Children.IndexOf(first),b=parent.Children.IndexOf(second);if(a<1||b<1)return;
            var left=parent.Children[a-1];var right=parent.Children[b-1];if(!(left is TextBlock)||!(right is TextBlock))return;
            int index=Math.Min(a,b)-1;parent.Children.Remove(left);parent.Children.Remove(first);parent.Children.Remove(right);parent.Children.Remove(second);
            var grid=new Grid();grid.ColumnDefinitions.Add(new ColumnDefinition());grid.ColumnDefinitions.Add(new ColumnDefinition());
            var one=new StackPanel{Margin=new Thickness(0,0,6,0)};var two=new StackPanel{Margin=new Thickness(6,0,0,0)};one.Children.Add(left);one.Children.Add(first);two.Children.Add(right);two.Children.Add(second);grid.Children.Add(one);grid.Children.Add(two);Grid.SetColumn(two,1);parent.Children.Insert(index,grid);
        }
        internal static List<ArvId> Checked(IEnumerable<CheckBox> boxes)=>boxes.Where(c=>c.IsChecked==true&&c.Visibility==Visibility.Visible).Select(c=>((Pick)c.Tag).Id).ToList();
        internal static ArvId Id(ComboBox box)=>box.SelectedItem is Pick p?p.Id:throw new ArgumentException("Выберите значение во всех списках.");
        internal static double Number(TextBox box,string label,double min=0,double max=100000)
        {
            if(!double.TryParse(box.Text.Replace(',','.'),NumberStyles.Float,CultureInfo.InvariantCulture,out double n)||double.IsNaN(n)||double.IsInfinity(n)||n<min||n>max)
                throw new ArgumentException(label+": допустимо число от "+min+" до "+max+".");return n;
        }
        private void Run_Click(object sender,RoutedEventArgs e)
        {try{Validate?.Invoke();DialogResult=true;}catch(Exception ex){ErrorText.Text=ex.Message;}}
    }
    public sealed class Pick
    {
        public ArvId Id {get;set;} public string Name {get;set;}
        public Pick(ArvId id,string name){Id=id;Name=name;}
    }
}
