using ARV.Common;
#if REVIT2024
using ArvId = System.Int64;
#else
using ArvId = System.Int32;
#endif
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Interop;
using Autodesk.Revit.UI;
using Autodesk.Revit.DB;

namespace FinishingSchedulePlugin
{
    public partial class MainWindow : Window
    {
        public double Factor { get; private set; }
        public string WallGroupFilter { get; private set; }
        public string CeilingGroupFilter { get; private set; }
        public string PlinthGroupFilter { get; private set; }
        public bool IsCancelled { get; private set; } = true;
        public bool SettingsSaved {get;private set;}
        private readonly Document document;

        public MainWindow(UIDocument uiDoc)
        {
            InitializeComponent();
            document=uiDoc.Document;
            ARV.Common.UiSupport.Initialize(this);

            // Устанавливаем владельца окна
            var helper = new WindowInteropHelper(this);
            helper.Owner = uiDoc.Application.MainWindowHandle;

            // Центрируем окно на экране где находится Revit
            WindowStartupLocation = WindowStartupLocation.Manual;

            PopulateComboBoxes(uiDoc.Document);
            var saved=ARV.Common.ProjectSettingsStore.Read(document,"FinishSchedule");
            txtFactor.Text=ARV.Common.ProjectSettingsStore.Number(saved,"Reserve",0,0,100).ToString(System.Globalization.CultureInfo.CurrentCulture);
            Restore(cmbWalls,saved,"Walls");Restore(cmbCeilings,saved,"Ceilings");Restore(cmbPlinths,saved,"Plinths");
            txtFactor.TextChanged+=(s,e)=>SaveButton.Content="Сохранить";
            foreach(var box in new[]{cmbWalls,cmbCeilings,cmbPlinths})box.SelectionChanged+=(s,e)=>SaveButton.Content="Сохранить";
        }
        private static void Restore(System.Windows.Controls.ComboBox box,IDictionary<string,string> saved,string key)
        {string value;if(saved.TryGetValue(key,out value))box.SelectedItem=box.Items.Cast<object>().FirstOrDefault(i=>i.ToString()==value);}
        private void BtnSave_Click(object sender,RoutedEventArgs e)
        {
            try
            {
                double reserve;if(!ARV.Common.Algorithms.TryNumber(txtFactor.Text,out reserve)||reserve<0||reserve>100)throw new InvalidOperationException("Коэффициент должен быть от 0 до 100.");
                ARV.Common.ProjectSettingsStore.Save(document,"FinishSchedule",new Dictionary<string,string>{{"Reserve",ARV.Common.ProjectSettingsStore.Format(reserve)},{"Walls",cmbWalls.SelectedItem?.ToString()??"Нет"},{"Ceilings",cmbCeilings.SelectedItem?.ToString()??"Нет"},{"Plinths",cmbPlinths.SelectedItem?.ToString()??"Нет"}});
                SettingsSaved=true;SaveButton.Content="Сохранено";ValidationMessage.Visibility=System.Windows.Visibility.Collapsed;
            }
            catch(Exception ex){ARV.Common.UiSupport.Error(this,null,ex.Message);}
        }

        private void PopulateComboBoxes(Document doc)
        {
            List<string> wallValues = GetTypeParameterValues(doc, BuiltInCategory.OST_Walls);
            List<string> ceilingValues = GetTypeParameterValues(doc, BuiltInCategory.OST_Ceilings);

            cmbWalls.Items.Add("Нет");
            foreach (var value in wallValues)
            {
                cmbWalls.Items.Add(value);
            }
            cmbWalls.SelectedItem = wallValues.Contains("Чистовая отделка стен") ? "Чистовая отделка стен" : "Нет";

            cmbCeilings.Items.Add("Нет");
            foreach (var value in ceilingValues)
            {
                cmbCeilings.Items.Add(value);
            }
            cmbCeilings.SelectedItem = ceilingValues.Contains("Потолок") ? "Потолок" : "Нет";
            cmbPlinths.ItemsSource = new[]{"Нет"}.Concat(wallValues).ToList();
            cmbPlinths.SelectedItem = wallValues.Contains("Отделка плинтус") ? "Отделка плинтус" : "Нет";
        }

        private List<string> GetTypeParameterValues(Document doc, BuiltInCategory category)
        {
            var collector = new FilteredElementCollector(doc)
                .OfCategory(category)
                .WhereElementIsNotElementType();

            var values = new HashSet<string>();
            var seenTypes = new HashSet<ArvId>();

            foreach (Element elem in collector)
            {
                ElementId typeId = elem.GetTypeId();
                if (typeId == ElementId.InvalidElementId || !seenTypes.Add(typeId.GetIdValue()))
                    continue;

                ElementType elemType = doc.GetElement(typeId) as ElementType;
                if (elemType == null)
                    continue;

                Parameter param = elemType.LookupParameter("Группа модели") ??
                                  elemType.LookupParameter("Группа") ??
                                  elemType.LookupParameter("Model Group");

                if (param != null)
                {
                    string val = ARV.Common.RevitSupport.Text(param);
                    if (!string.IsNullOrEmpty(val))
                    {
                        values.Add(val);
                    }
                }
            }
            return values.OrderBy(v => v, ARV.Common.Algorithms.NameComparer).ToList();
        }

        private void BtnOk_Click(object sender, RoutedEventArgs e)
        {
            if (!ARV.Common.Algorithms.TryNumber(txtFactor.Text, out double factor))
            {
                ARV.Common.UiSupport.Error(this, txtFactor, "Введите корректное число для коэффициента.");
                return;
            }

            if (factor < 0 || factor > 100)
            {
                ARV.Common.UiSupport.Error(this, txtFactor, "Коэффициент должен быть от 0 до 100.");
                return;
            }

            Factor = factor;
            WallGroupFilter = cmbWalls.SelectedItem?.ToString() ?? "Нет";
            CeilingGroupFilter = cmbCeilings.SelectedItem?.ToString() ?? "Нет";
            PlinthGroupFilter = cmbPlinths.SelectedItem?.ToString() ?? "Нет";

            IsCancelled = false;
            this.DialogResult = true;
            this.Close();
        }

        private void BtnCancel_Click(object sender, RoutedEventArgs e)
        {
            IsCancelled = true;
            this.DialogResult = false;
            this.Close();
        }
    }
}
