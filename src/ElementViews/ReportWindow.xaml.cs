using System;
using System.Linq;
using System.Windows;
using ARV.Common;

namespace ARV.ElementViews
{
    public partial class ReportWindow : Window
    {
        public ReportWindow(CreationResult result)
        {
            InitializeComponent();UiSupport.Initialize(this);
            ContextText.Text="Комплекты создаются отдельно для каждого отобранного элемента.";
            SummaryText.Text="Обработано: "+result.Completed+". Виды: "+result.Views+". Листы: "+result.Sheets+". Спецификаций скопировано: "+result.ScheduleCopies+"; размещено: "+result.SchedulePlacements+". Не создано: "+result.Skipped.Count+". Требуют внимания: "+result.Warnings.Count+".\nИсключено отбором: "+result.Filtered+", из них пустых: "+result.EmptyExcluded+".";
            SkippedGrid.ItemsSource=result.Skipped.Concat(result.Warnings).ToList();
            var issues=result.Skipped.Concat(result.Warnings).ToList();SkippedGrid.RowHeight=double.NaN;
            if(issues.Count==0){SkippedGrid.Visibility=Visibility.Collapsed;Width=620;Height=250;}
            else if(issues.Count==1){SkippedGrid.Visibility=Visibility.Collapsed;SingleResult.Visibility=Visibility.Visible;SingleElementText.Text=issues[0].Element;SingleReasonText.Text=issues[0].Reason;Width=620;Height=330;}
            else {SkippedGrid.Height=double.NaN;Height=Math.Min(520,240+issues.Count*28);}

        }
        private void Ok_Click(object sender,RoutedEventArgs e) {Close();}
        private void Cancel_Click(object sender,RoutedEventArgs e) {Close();}
    }
}
