#if REVIT2024
using ArvId = System.Int64;
#else
using ArvId = System.Int32;
#endif
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
namespace ARV.Productivity
{
    internal abstract class CompactToolWindow:ToolWindow
    {
        protected CompactToolWindow(string title,double width,double height):base(title,"")
        {
            Width=MinWidth=width;Height=MinHeight=height;ResizeMode=ResizeMode.NoResize;FontSize=12;
            ((Grid)Content).Margin=new Thickness(16);Heading.FontSize=16;
            BodyScroll.VerticalScrollBarVisibility=ScrollBarVisibility.Disabled;BodyScroll.HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled;
            if(Fields.Parent is Border border)border.Padding=new Thickness(10);
            CompactStyle("Arv.TextBox",typeof(TextBox));CompactStyle("Arv.ComboBox",typeof(ComboBox));
        }
        private void CompactStyle(string key,Type type)
        {var style=new Style(type,(Style)FindResource(key));style.Setters.Add(new Setter(Control.MinHeightProperty,24d));style.Setters.Add(new Setter(FrameworkElement.HeightProperty,24d));style.Setters.Add(new Setter(Control.FontSizeProperty,12d));Resources[key]=style;}
    }
    internal sealed class RoomHeightWindow:CompactToolWindow
    {
        internal ComboScope Area;internal CheckBox Links;
        internal RoomHeightWindow():base("Растянуть помещения",520,330)
        {Area=ScopeControl();Links=Check("Учитывать связи",true);Note("Верх помещений — до ближайшего потолка или перекрытия.");RunButton.Content="Растянуть";}
        private ComboScope ScopeControl()=>new ComboScope(Choice("Область обработки",new[]{new Pick(0,"Выбранные элементы"),new Pick(1,"Активный вид"),new Pick(2,"Весь проект")},0));
    }
    internal sealed class ColorParametersWindow:CompactToolWindow
    {
        internal TextBox Search,Prefix;internal ComboBox Parameter,Scheme;internal List<CheckBox> Categories;
        internal ScrollViewer CategoryScroll,ValueScroll;internal CheckBox Temporary;internal Button Clear,Regenerate;internal List<Button> Bounds=new List<Button>();internal StackPanel Values;
        internal ColorParametersWindow(IEnumerable<Pick> categories,byte[][] colors):base("Раскрасить по параметрам",790,610)
        {
            var grid=new Grid{Height=420};grid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(270)});grid.ColumnDefinitions.Add(new ColumnDefinition());Fields.Children.Add(grid);
            var left=new StackPanel{Margin=new Thickness(0,0,16,0)};var right=new StackPanel();grid.Children.Add(left);grid.Children.Add(right);Grid.SetColumn(right,1);Target=left;
            Search=Text("Поиск параметра","");Parameter=Choice("Параметр",new Pick[0]);
            var categoryPanel=new StackPanel();var categoryScroll=CategoryScroll=new ScrollViewer{Content=categoryPanel,Height=135,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};left.Children.Add(new TextBlock{Text="Категории",Margin=new Thickness(0,8,0,4)});left.Children.Add(categoryScroll);
            Target=categoryPanel;Categories=Checks("",categories,new HashSet<ArvId>(System.Linq.Enumerable.Select(categories,c=>c.Id)),localScroll:false);Target=left;
            foreach(var check in Categories)check.Margin=new Thickness(0,3,0,3);
            if(categoryPanel.Children[0] is Button all){all.FontSize=11;all.MinHeight=24;all.Height=24;all.Padding=new Thickness(6,2,6,2);all.VerticalContentAlignment=VerticalAlignment.Center;all.Margin=new Thickness(0,0,0,4);}
            Prefix=Text("Первые N символов (0 — всё значение)","0");
            Clear=new Button{Content="Очистить всё",Margin=new Thickness(0,8,0,0),Style=(Style)FindResource("Arv.Button")};left.Children.Add(Clear);
            Temporary=Check("Применить только во временном виде",false);
            Target=right;Scheme=Choice("Назначение цветов",new[]{new Pick(0,"Максимально контрастные"),new Pick(1,"По порядку значений: два цвета"),new Pick(2,"По порядку значений: три цвета")});
            var bar=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(0,10,0,10)};right.Children.Add(bar);
            for(int k=0;k<3;k++){var color=colors[k];var b=new Button{Content=new[]{"Начало","Середина","Конец"}[k],Margin=new Thickness(0,0,6,0),Padding=new Thickness(8),Background=new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(color[0],color[1],color[2])),Foreground=System.Windows.Media.Brushes.White};Bounds.Add(b);bar.Children.Add(b);}
            Values=new StackPanel();ValueScroll=new ScrollViewer{Content=Values,Height=260,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};right.Children.Add(ValueScroll);
            Regenerate=new Button{Content="Обновить цвета",Margin=new Thickness(0,10,0,0),Style=(Style)FindResource("Arv.Button")};right.Children.Add(Regenerate);Target=null;
        }
    }
    internal sealed class FinishWallIssue
    {
        public string RoomLabel{get;set;}
        public ArvId ElementId{get;set;}
        public string ElementName{get;set;}
        public string Reason{get;set;}
    }
    internal sealed class FinishWallsReportWindow:CompactToolWindow
    {
        internal DataGrid Table;
        private static Style Wrapped(string property)
        {var style=new Style(typeof(TextBlock));style.Setters.Add(new Setter(TextBlock.TextWrappingProperty,TextWrapping.Wrap));style.Setters.Add(new Setter(FrameworkElement.ToolTipProperty,new Binding(property)));return style;}
        internal FinishWallsReportWindow(string summary,IList<FinishWallIssue> rows):base("Проверить стены и плинтуса",700,420)
        {
            Note(summary);RunButton.Content="Закрыть";CancelButton.Visibility=Visibility.Collapsed;
            Table=new DataGrid{AutoGenerateColumns=false,IsReadOnly=true,CanUserAddRows=false,CanUserDeleteRows=false,CanUserResizeRows=false,Height=180,RowHeight=double.NaN,MinRowHeight=26,ColumnHeaderHeight=28,Style=(Style)FindResource("Arv.DataGrid")};
            Table.Columns.Add(new DataGridTextColumn{Header="ID",Binding=new Binding("ElementId"),Width=new DataGridLength(80)});
            Table.Columns.Add(new DataGridTextColumn{Header="Элемент",Binding=new Binding("ElementName"),Width=new DataGridLength(170),ElementStyle=Wrapped("ElementName")});
            Table.Columns.Add(new DataGridTextColumn{Header="Причина",Binding=new Binding("Reason"),Width=new DataGridLength(350),ElementStyle=Wrapped("Reason")});
            Table.SizeChanged+=(sender,args)=>Table.Columns[2].Width=new DataGridLength(Math.Max(180,Table.ActualWidth-250-SystemParameters.VerticalScrollBarWidth-4));
            var view=CollectionViewSource.GetDefaultView(rows);view.SortDescriptions.Add(new SortDescription("RoomLabel",ListSortDirection.Ascending));view.GroupDescriptions.Add(new PropertyGroupDescription("RoomLabel"));Table.ItemsSource=view;
            var header=new FrameworkElementFactory(typeof(TextBlock));header.SetBinding(TextBlock.TextProperty,new Binding("Name"));header.SetValue(TextBlock.FontWeightProperty,FontWeights.SemiBold);header.SetValue(FrameworkElement.MarginProperty,new Thickness(6,8,6,4));header.SetValue(TextBlock.TextWrappingProperty,TextWrapping.Wrap);
            Table.GroupStyle.Add(new GroupStyle{HeaderTemplate=new DataTemplate{VisualTree=header}});ScrollViewer.SetVerticalScrollBarVisibility(Table,ScrollBarVisibility.Auto);ScrollViewer.SetHorizontalScrollBarVisibility(Table,ScrollBarVisibility.Disabled);Fields.Children.Add(Table);
            if(rows.Count==0){Table.Visibility=Visibility.Collapsed;Height=MinHeight=260;Note("Несоответствий не найдено.");}
        }
    }
}
