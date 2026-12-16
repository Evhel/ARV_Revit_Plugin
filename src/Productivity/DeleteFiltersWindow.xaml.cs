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
using ARV.Common;
namespace ARV.Productivity
{
    public sealed class FilterChoice
    {
        public ArvId Id {get;set;}
        public string Name {get;set;}
    }
    public partial class DeleteFiltersWindow:Window
    {
        private readonly IList<FilterChoice> filters;
        public List<ArvId> SelectedIds {get;private set;}
        public DeleteFiltersWindow(IList<FilterChoice> source)
        {
            filters=source??throw new ArgumentNullException(nameof(source));
            InitializeComponent();UiSupport.Initialize(this);Refresh();
        }
        private void SearchChanged(object sender,TextChangedEventArgs e){if(FiltersList!=null)Refresh();}
        private void Refresh()
        {
            // Clear selection explicitly so filtered-out items cannot be deleted accidentally.
            FiltersList.SelectedItems.Clear();
            string query=SearchTextBox.Text??"";
            FiltersList.ItemsSource=filters.Where(f=>f.Name.IndexOf(query,StringComparison.CurrentCultureIgnoreCase)>=0).ToList();
            UpdateCount();
        }
        private void SelectionChanged(object sender,SelectionChangedEventArgs e){if(DeleteButton!=null)UpdateCount();}
        private void UpdateCount()
        {
            if(CountText==null||DeleteButton==null)return;
            CountText.Text="Показано: "+FiltersList.Items.Count+" из "+filters.Count+". Выбрано: "+FiltersList.SelectedItems.Count+".";
            DeleteButton.IsEnabled=FiltersList.SelectedItems.Count>0;
        }
        private void Delete_Click(object sender,RoutedEventArgs e)
        {
            SelectedIds=FiltersList.SelectedItems.Cast<FilterChoice>().Select(f=>f.Id).ToList();
            if(SelectedIds.Count>0)DialogResult=true;
        }
    }
}
