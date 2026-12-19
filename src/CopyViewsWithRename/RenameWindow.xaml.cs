using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Autodesk.Revit.DB;
using ARV.Common;

namespace CopyViewsWithRename
{
    public partial class RenameWindow : Window
    {
        private readonly IList<View> selected;
        private readonly IList<View> all;
        public List<RenameRow> Rows { get; private set; }
        public bool SheetNumbers { get { return SheetMode.SelectedIndex == 1; } }

        public RenameWindow(IList<View> selected, IList<View> all, int ignored)
        {
            this.selected = selected; this.all = all;
            InitializeComponent();
            UiSupport.Initialize(this);
            SheetMode.IsEnabled = selected.Any(v => v is ViewSheet);
            ContextText.Text = "Выбрано видов: " + selected.Count(v => !(v is ViewSheet)) + ", листов: " + selected.Count(v => v is ViewSheet) +
                ". Пропущено других элементов и шаблонов: " + ignored + ".";
            UpdatePreview();
        }

        private static string Scope(View v, bool numbers) { return v is ViewSheet ? (numbers ? "sheet-number" : "sheet-name") : "view"; }
        private void TextChanged(object sender, TextChangedEventArgs e) { UpdatePreview(); }
        private void Changed(object sender, SelectionChangedEventArgs e) { UpdatePreview(); }

        private void UpdatePreview()
        {
            if (SuffixText == null || ApplyButton == null) return;
            Rows = selected.Select(v => new RenameRow {
                Kind = v is ViewSheet ? "Лист" : "Вид", Scope = Scope(v, SheetNumbers), Before = RenameCommand.Get(v, SheetNumbers),
                After = RenamePlan.Transform(RenameCommand.Get(v, SheetNumbers), FindText.Text, ReplaceText.Text, PrefixText.Text, SuffixText.Text)
            }).ToList();
            var ids = new HashSet<ElementId>(selected.Select(v => v.Id));
            var occupied = all.Where(v => !ids.Contains(v.Id)).Select(v => new RenameRow { Scope = Scope(v, SheetNumbers), After = RenameCommand.Get(v, SheetNumbers) });
            RenamePlan.Validate(Rows, occupied, NamingUtils.IsValidName);
            PreviewGrid.ItemsSource = Rows;
            int errors = Rows.Count(r => r.Error.Length > 0);
            int changes = Rows.Count(r => r.Before != r.After);
            StatusText.Text = errors > 0 ? "Исправьте ошибки в строках: " + errors + ". Изменения не применены." :
                changes == 0 ? "Нет изменений. Задайте замену, префикс или суффикс." : "Будет переименовано: " + changes + ". При ошибке отменяется весь пакет.";
            ApplyButton.IsEnabled = errors == 0 && changes > 0;
        }

        private void Apply(object sender, RoutedEventArgs e)
        {
            UpdatePreview();
            if (ApplyButton.IsEnabled) DialogResult = true;
        }
    }
}
