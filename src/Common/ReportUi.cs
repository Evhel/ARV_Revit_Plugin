using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Interop;
using System.Windows.Media;
namespace ARV.Common
{
    public sealed class ReportRow
    {
        public string Group{get;set;}
        public string Id{get;set;}
        public string Element{get;set;}
        public string Detail{get;set;}
    }
    public static class ReportUi
    {
        public static void Show(IntPtr owner,string title,string summary,IEnumerable<string> issues)
        {var rows=(issues??Enumerable.Empty<string>()).Select(text=>new ReportRow{Detail=text}).ToList();var window=Create(title,summary,rows);new WindowInteropHelper(window){Owner=owner};window.ShowDialog();}
        public static Window Create(string title,string summary,IList<ReportRow> rows)
        {
            var window=new Window{Title="ARV — "+title,Width=rows.Count>1?680:520,Height=rows.Count>1?Math.Min(500,230+rows.Count*28):rows.Count==1?310:220,MinWidth=300,MinHeight=180,ResizeMode=ResizeMode.NoResize,ShowInTaskbar=false};
            window.Resources.MergedDictionaries.Add(new ResourceDictionary{Source=new Uri("/"+typeof(ReportUi).Assembly.GetName().Name+";component/Common/ArvTheme.xaml",UriKind.Relative)});window.Style=(Style)window.FindResource("Arv.DialogWindow");UiSupport.Initialize(window);
            var grid=new Grid{Margin=new Thickness(12)};window.Content=grid;
            foreach(var height in new[]{GridLength.Auto,GridLength.Auto,new GridLength(1,GridUnitType.Star),GridLength.Auto})grid.RowDefinitions.Add(new RowDefinition{Height=height});
            var heading=new TextBlock{Text=title,TextWrapping=TextWrapping.Wrap,Style=(Style)window.FindResource("Arv.Heading"),Margin=new Thickness(0,0,0,6)};grid.Children.Add(heading);
            var counts=new TextBlock{Name="SummaryText",Text=summary,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,8)};grid.Children.Add(counts);Grid.SetRow(counts,1);
            if(rows.Count==1)
            {
                var row=rows[0];var panel=new StackPanel();
                if(!string.IsNullOrEmpty(row.Element)||!string.IsNullOrEmpty(row.Id))panel.Children.Add(new TextBlock{Text=(row.Id+" · "+row.Element).Trim(' ','·'),FontWeight=FontWeights.SemiBold,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,6)});
                panel.Children.Add(new TextBlock{Text=row.Detail,TextWrapping=TextWrapping.Wrap});
                var scroll=new ScrollViewer{Content=panel,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};var card=new Border{Child=scroll,Style=(Style)window.FindResource("Arv.Card")};grid.Children.Add(card);Grid.SetRow(card,2);
            }
            else if(rows.Count>1)
            {
                var table=new DataGrid{Name="ResultsGrid",Style=(Style)window.FindResource("Arv.DataGrid"),RowHeight=double.NaN,MinRowHeight=26,ColumnHeaderHeight=28,CanUserResizeRows=false};
                var textStyle=new Style(typeof(TextBlock));textStyle.Setters.Add(new Setter(TextBlock.TextWrappingProperty,TextWrapping.Wrap));
                if(rows.Any(r=>!string.IsNullOrEmpty(r.Id)))table.Columns.Add(new DataGridTextColumn{Header="ID",Binding=new Binding("Id"),Width=new DataGridLength(80)});
                if(rows.Any(r=>!string.IsNullOrEmpty(r.Element)))table.Columns.Add(new DataGridTextColumn{Header="Элемент",Binding=new Binding("Element"),Width=new DataGridLength(170),ElementStyle=textStyle});
                var details=new DataGridTextColumn{Header="Подробности",Binding=new Binding("Detail"),Width=new DataGridLength(1,DataGridLengthUnitType.Star),ElementStyle=textStyle};table.Columns.Add(details);
                var view=CollectionViewSource.GetDefaultView(rows);if(rows.Any(r=>!string.IsNullOrEmpty(r.Group))){view.GroupDescriptions.Add(new PropertyGroupDescription("Group"));var header=new FrameworkElementFactory(typeof(TextBlock));header.SetBinding(TextBlock.TextProperty,new Binding("Name"));header.SetValue(TextBlock.FontWeightProperty,FontWeights.SemiBold);header.SetValue(FrameworkElement.MarginProperty,new Thickness(6,6,6,4));table.GroupStyle.Add(new GroupStyle{HeaderTemplate=new DataTemplate{VisualTree=header}});}
                table.ItemsSource=view;ScrollViewer.SetVerticalScrollBarVisibility(table,ScrollBarVisibility.Auto);ScrollViewer.SetHorizontalScrollBarVisibility(table,ScrollBarVisibility.Disabled);
                table.SizeChanged+=(s,e)=>details.Width=new DataGridLength(Math.Max(120,table.ActualWidth-table.Columns.Where(c=>c!=details).Sum(c=>c.Width.Value)-SystemParameters.VerticalScrollBarWidth-4));
                grid.Children.Add(table);Grid.SetRow(table,2);
            }
            var close=new Button{Content="Закрыть",Style=(Style)window.FindResource("Arv.PrimaryButton"),IsDefault=true,IsCancel=true,HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,8,0,0)};close.Click+=(s,e)=>window.Close();grid.Children.Add(close);Grid.SetRow(close,3);return window;
        }
    }
}
