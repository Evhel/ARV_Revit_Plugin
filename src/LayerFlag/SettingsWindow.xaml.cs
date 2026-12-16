using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using ARV.Common;
namespace ARV.LayerFlag
{
    public partial class SettingsWindow : Window
    {
        private readonly List<MaterialChoice> materials;
        public FlagSettings Settings { get; private set; }
        public SettingsWindow(List<ParameterChoice> parameters, List<MaterialChoice> materialChoices, FlagSettings settings)
        {
            InitializeComponent(); UiSupport.Initialize(this);
            materials = materialChoices;
            ParameterBox.ItemsSource = parameters; ParameterBox.SelectedValue = settings.ParameterKey;
            MaterialsGrid.ItemsSource = materials;
            CompactTextBox.IsChecked = settings.CompactText;
            if (ParameterBox.SelectedItem == null) ValidationMessage.Text = "Сохранённый параметр больше не найден. Выберите параметр для подписи.";
        }
        private void SearchChanged(object sender, TextChangedEventArgs e)
        {
            if (materials == null) return;
            var view = CollectionViewSource.GetDefaultView(materials);
            string search = SearchBox.Text.Trim();
            view.Filter = obj => ((MaterialChoice)obj).Name.IndexOf(search, StringComparison.CurrentCultureIgnoreCase) >= 0;
        }
        private void SaveClick(object sender, RoutedEventArgs e)
        {
            if (ParameterBox.SelectedItem == null) { ValidationMessage.Text = "Выберите параметр материала."; ParameterBox.Focus(); return; }
            MaterialsGrid.CommitEdit(DataGridEditingUnit.Cell, true); MaterialsGrid.CommitEdit(DataGridEditingUnit.Row, true);
            Settings = new FlagSettings { CompactText = CompactTextBox.IsChecked == true, ParameterKey = (string)ParameterBox.SelectedValue, Excluded = new HashSet<string>(materials.Where(m => m.Excluded).Select(m => m.Key), StringComparer.Ordinal) };
            DialogResult = true;
        }
    }
}
