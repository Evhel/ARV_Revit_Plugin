using System.Linq;
using System.Windows;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using ARV.Common;

namespace HideCategory
{
    public partial class UserWindRoom : Window
    {
        private readonly bool show;
        public ElementId SelectedCategoryId { get; private set; }
        public UserWindRoom(UIApplication app,bool show=false)
        {
            InitializeComponent();
            this.show=show;if(show){Title="ARV — Показать категорию";HeadingText.Text="Показать категорию";ContextText.Text="Выберите категорию для отображения.";ScopeText.Text="Категория будет показана во всех подходящих видах и шаблонах.";OkButton.Content="Показать";}
            ARV.Common.UiSupport.Initialize(this);
            new System.Windows.Interop.WindowInteropHelper(this) { Owner = app.MainWindowHandle };
            WindowStartupLocation = WindowStartupLocation.Manual;
            CategoryComboBox.ItemsSource = app.ActiveUIDocument.Document.Settings.Categories.Cast<Category>()
                .Where(c => c.CategoryType == CategoryType.Model && c.IsVisibleInUI)
                .OrderBy(c => c.Name, Algorithms.NameComparer)
                .Select(c => new CategoryInfo { Id = c.Id, DisplayName = c.Name }).ToList();
            CategoryComboBox.SelectedIndex = 0;
        }
        private void OnHideCategoryClick(object sender, RoutedEventArgs e)
        {
            var category = CategoryComboBox.SelectedItem as CategoryInfo;
            if (category == null) { ARV.Common.UiSupport.Error(this, CategoryComboBox, "В проекте нет доступных категорий."); return; }
            if (MessageBox.Show(this, $"{(show?"Показать":"Скрыть")} «{category.DisplayName}» во всех подходящих видах и шаблонах?", "Графика ARV",
                MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            SelectedCategoryId = category.Id;
            DialogResult = true;
        }
    }
    public class CategoryInfo
    {
        public ElementId Id { get; set; }
        public string DisplayName { get; set; }
    }
}
