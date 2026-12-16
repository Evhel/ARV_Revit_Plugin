using System;
using System.Linq;
using System.Windows;
using System.Windows.Interop;
using ARV.Common;
namespace ARV.Productivity
{
    public partial class FloorScheduleWindow:Window
    {
        internal FloorScheduleOptions Options {get;private set;}
        public FloorScheduleWindow():this(new FloorScheduleCatalog()){}
        public FloorScheduleWindow(FloorScheduleCatalog catalog)
        {
            InitializeComponent();UiSupport.Initialize(this);
            LevelCombo.ItemsSource=catalog.Levels;LevelCombo.SelectedIndex=0;LevelCombo.IsEnabled=false;
            SourceCombo.ItemsSource=catalog.Sources;TargetCombo.ItemsSource=catalog.Targets;
            SourceCombo.SelectedItem=UniqueDefault(catalog.Sources,"ADSK_Группирование");
            TargetCombo.SelectedItem=UniqueDefault(catalog.Targets,"ВО_Элемент_СписокНомеров");
        }
        private static WFParameter UniqueDefault(System.Collections.Generic.IEnumerable<WFParameter> choices,string name)
        {var matches=choices.Where(p=>p.Name==name).Take(2).ToList();return matches.Count==1?matches[0]:null;}
        private void ScopeChanged(object sender,RoutedEventArgs e){if(LevelCombo!=null)LevelCombo.IsEnabled=LevelRadio.IsChecked==true;}
        internal FloorScheduleOptions ReadOptions()
        {
            var result=new FloorScheduleOptions{Scope=SelectedRadio.IsChecked==true?1:LevelRadio.IsChecked==true?2:0,LevelUid=(LevelCombo.SelectedItem as WFChoice)?.Uid??"",Source=SourceCombo.SelectedItem as WFParameter,Target=TargetCombo.SelectedItem as WFParameter};
            if(result.Source==null||result.Target==null)throw new ArgumentException("Выберите исходный и целевой параметры экземпляра перекрытия.");
            if(result.Source.Key==result.Target.Key)throw new ArgumentException("Исходный и целевой параметры должны различаться.");
            if(result.Scope==2&&result.LevelUid.Length==0)throw new ArgumentException("Выберите этаж.");return result;
        }
        private void Write_Click(object sender,RoutedEventArgs e){try{Options=ReadOptions();DialogResult=true;}catch(Exception ex){UiSupport.Error(this,null,ex.Message);}}
        internal bool Show(IntPtr owner){new WindowInteropHelper(this).Owner=owner;return ShowDialog()==true;}
    }
}