using System;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using ARV.Common;

namespace ARV.Productivity
{
    public partial class ModelsToTemplatesWindow : Window
    {
        private readonly ObservableCollection<TemplateBatchItem> items = new ObservableCollection<TemplateBatchItem>();
        private bool busy;
        public Action<TemplateBatchSettings, Action<string>> RunBatch { get; set; }
        public int ItemCount { get { return items.Count; } }

        public ModelsToTemplatesWindow()
        {
            InitializeComponent();
            UiSupport.Initialize(this);
            ModelsGrid.ItemsSource = items;
            try
            {
                var settings = TemplateBatchSettings.Load(TemplateBatchSettings.SettingsPath);
                FolderTextBox.Text = settings.OutputFolder ?? "";
                foreach (var item in settings.Items) items.Add(item);
            }
            catch (Exception ex) { Status("Не удалось прочитать настройки: " + ex.Message, true); }
            items.CollectionChanged += (s, e) => UpdateCount();
            UpdateCount();
            Closing += (s, e) => { if (busy) e.Cancel = true; };
        }

        private void UpdateCount() { CountText.Text = "Моделей: " + items.Count; RunButton.IsEnabled = items.Count > 0; }

        private TemplateBatchSettings ReadSettings()
        {
            if (!ModelsGrid.CommitEdit(DataGridEditingUnit.Cell, true) || !ModelsGrid.CommitEdit(DataGridEditingUnit.Row, true))
                throw new InvalidOperationException("Завершите редактирование имени шаблона.");
            return new TemplateBatchSettings { OutputFolder = FolderTextBox.Text.Trim(), Items = items.ToList() };
        }

        private void Add_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new Microsoft.Win32.OpenFileDialog { Title = "Выберите модели Revit", Filter = "Модели Revit (*.rvt)|*.rvt", Multiselect = true, CheckFileExists = true };
            if (dialog.ShowDialog(this) != true) return;
            foreach (string path in dialog.FileNames)
                if (!items.Any(i => string.Equals(i.SourcePath, path, StringComparison.OrdinalIgnoreCase)))
                    items.Add(new TemplateBatchItem { SourcePath = path, TemplateName = Path.GetFileNameWithoutExtension(path) });
        }

        private void Remove_Click(object sender, RoutedEventArgs e)
        {
            foreach (var item in ModelsGrid.SelectedItems.Cast<TemplateBatchItem>().ToList()) items.Remove(item);
        }

        private void Folder_Click(object sender, RoutedEventArgs e)
        {
            using (var dialog = new System.Windows.Forms.FolderBrowserDialog { Description = "Папка для новых шаблонов Revit", SelectedPath = Directory.Exists(FolderTextBox.Text) ? FolderTextBox.Text : "", ShowNewFolderButton = true })
            {
                if (dialog.ShowDialog(new FolderDialogOwner(new System.Windows.Interop.WindowInteropHelper(this).Handle)) == System.Windows.Forms.DialogResult.OK)
                    FolderTextBox.Text = dialog.SelectedPath;
            }
        }

        private void Save_Click(object sender, RoutedEventArgs e)
        {
            try { ReadSettings().Save(TemplateBatchSettings.SettingsPath); Status("Настройки сохранены на этом компьютере.", false); }
            catch (Exception ex) { Status("Не удалось сохранить настройки: " + ex.Message, true); }
        }

        private void Run_Click(object sender, RoutedEventArgs e)
        {
            if (busy) return;
            TemplateBatchSettings settings;
            try { settings = ReadSettings(); settings.Validate(); }
            catch (Exception ex) { Status(ex.Message, true); return; }
            busy = true;
            InputsPanel.IsEnabled = SaveButton.IsEnabled = RunButton.IsEnabled = CancelButton.IsEnabled = false;
            try
            {
                // This synchronous callback remains inside Execute's modal dialog/Revit API context.
                // Only render-priority work is pumped; input cannot start a second command.
                RunBatch(settings, text => { Status(text, false); Dispatcher.Invoke(DispatcherPriority.Render, new Action(() => { })); });
                busy = false;
                DialogResult = true;
            }
            catch (Exception ex) { Status(ex.Message, true); }
            finally
            {
                busy = false;
                InputsPanel.IsEnabled = SaveButton.IsEnabled = RunButton.IsEnabled = CancelButton.IsEnabled = true;
            }
        }

        private void Status(string text, bool error)
        {
            StatusText.Text = text;
            StatusText.Foreground = (System.Windows.Media.Brush)FindResource(error ? "Arv.Error" : "Arv.TextSecondary");
        }

        private sealed class FolderDialogOwner : System.Windows.Forms.IWin32Window
        {
            public IntPtr Handle { get; private set; }
            public FolderDialogOwner(IntPtr handle) { Handle = handle; }
        }
    }
}
