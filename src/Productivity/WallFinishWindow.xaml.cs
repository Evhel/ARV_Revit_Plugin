using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using ARV.Common;
namespace ARV.Productivity
{
    public partial class WallFinishWindow:Window
    {
        private readonly WallFinishCatalog catalog;
        private readonly FinishSettingsSet settings;
        private readonly Action<FinishSettingsSet> save;
        private readonly ObservableCollection<WallFinishRow> rows=new ObservableCollection<WallFinishRow>();
        private readonly Dictionary<string,WallFinishRule> cache=new Dictionary<string,WallFinishRule>();
        private bool loading=true;
        private string currentProfile="",lastTypeParameter="";
        internal WallFinishOptions Options {get;private set;}
        internal string OwnershipKind=>catalog.Kind=="Wall"&&currentProfile=="Wall.Rough"?"Wall.Rough":catalog.Kind;
        public WallFinishWindow():this(new WallFinishCatalog(),new FinishSettingsSet(),null){}
        internal WallFinishWindow(WallFinishCatalog catalog,FinishSettingsSet settings,Action<FinishSettingsSet> save)
        {
            this.catalog=catalog;this.settings=settings;this.save=save;InitializeComponent();UiSupport.Initialize(this);
            bool wall=catalog.Kind=="Wall"||catalog.Kind=="Plinth";
            string title=catalog.Kind=="Floor"?"Отделка полов":catalog.Kind=="Ceiling"?"Отделка потолков":catalog.Kind=="Plinth"?"Плинтусы":"Отделка стен";
            Title="ARV — "+title;Heading.Text=title;CreateButton.Content=catalog.Kind=="Plinth"?"Создать плинтусы":catalog.Kind=="Floor"?"Создать полы":catalog.Kind=="Ceiling"?"Создать потолки":"Создать стены";
            string icon=catalog.Kind=="Floor"?"FloorFinish":catalog.Kind=="Ceiling"?"CeilingFinish":catalog.Kind=="Plinth"?"Plinth":"WallFinish";
            CommandIcon.Source=new BitmapImage(new Uri("/Arv.Productivity;component/Common/"+icon+".png",UriKind.Relative));
            FilterHeading.Text="Выбор типа "+(catalog.Kind=="Floor"?"пола":catalog.Kind=="Ceiling"?"потолка":"стены");
            TableHeading.Text="Настройка вариантов "+(catalog.Kind=="Floor"?"полов":catalog.Kind=="Ceiling"?"потолков":"отделки");
            HeightHeading.Text=wall?"Высота отделки":catalog.Kind=="Floor"?"Уровень пола":"Уровень потолка";
            WallHeightPanel.Visibility=wall?Visibility.Visible:Visibility.Collapsed;PlacementCombo.Visibility=wall?Visibility.Collapsed:Visibility.Visible;
            JoinBox.Visibility=catalog.Kind=="Wall"?Visibility.Visible:Visibility.Collapsed;RoomBoundingBox.Visibility=catalog.Kind=="Wall"?Visibility.Visible:Visibility.Collapsed;
            if(!wall)OffsetLabel.Text="Смещение, мм";
            if(catalog.Kind=="Plinth"){ByRoomHeightBox.Visibility=Visibility.Collapsed;OffsetLabel.Text="Отступ от низа помещения, мм";}
            PlacementCombo.ItemsSource=new[]{new WFChoice{Uid="Level",Name="От уровня этажа"},new WFChoice{Uid="Slab",Name=catalog.Kind=="Floor"?"Положить на перекрытие":"Прижать к перекрытию"},new WFChoice{Uid="Room",Name=catalog.Kind=="Floor"?"По нижней границе помещения":"По верхней границе помещения"}};
            LevelCombo.ItemsSource=catalog.Levels;
            var view=CollectionViewSource.GetDefaultView(rows);
            if(catalog.Kind=="Wall")view.GroupDescriptions.Add(new PropertyGroupDescription("GroupLabel"));
            else VariantsGrid.Columns[0].Header="Помещения";
            VariantsGrid.ItemsSource=view;
            ProfileCombo.ItemsSource=catalog.Kind=="Wall"?new[]{new WFChoice{Uid="Wall.Clean",Name="Чистовые стены"},new WFChoice{Uid="Wall.Rough",Name="Черновые стены"}}:new[]{new WFChoice{Uid=catalog.Kind,Name="Настройки проекта"}};
            ProfileCombo.Visibility=catalog.Kind=="Wall"?Visibility.Visible:Visibility.Collapsed;
            currentProfile=catalog.Kind=="Wall"?"Wall.Clean":catalog.Kind;ProfileCombo.SelectedValue=currentProfile;
            Load(settings.Get(currentProfile,catalog.Kind));loading=false;Refresh();
        }
        private void Load(WallFinishOptions o)
        {
            cache.Clear();foreach(var rule in o.Rules??new List<WallFinishRule>())if(rule!=null)cache[rule.Key]=rule;rows.Clear();
            SetParameter(RoomParameterCombo,catalog.RoomParameters,o.RoomParameterKey,o.RoomParameterName);
            SetParameter(WallParameterCombo,catalog.WallParameters,o.WallParameterKey,o.WallParameterName);
            SetParameter(TypeParameterCombo,catalog.TypeParameters,o.TypeParameterKey,o.TypeParameterName);
            SetParameter(GroupParameterCombo,catalog.RoomParameters,o.GroupParameterKey,o.GroupParameterName);
            int scope=o.Scope==0&&!o.AllRooms?1:o.Scope;
            AllRoomsRadio.IsChecked=scope==0;LevelRoomsRadio.IsChecked=scope==1;SelectedRoomsRadio.IsChecked=scope==2;ActiveRoomsRadio.IsChecked=scope==3;
            LevelCombo.SelectedItem=catalog.Levels.FirstOrDefault(p=>p.Uid==o.LevelUid)??catalog.Levels.FirstOrDefault();
            ByRoomHeightBox.IsChecked=catalog.Kind!="Plinth"&&o.ByRoomHeight;HeightText.Text=o.HeightMm.ToString("0.###",CultureInfo.CurrentCulture);OffsetText.Text=o.OffsetMm.ToString("0.###",CultureInfo.CurrentCulture);
            JoinBox.IsChecked=o.Join;RoomBoundingBox.IsChecked=o.RoomBounding;ByThicknessBox.IsChecked=o.ByThickness;ThicknessText.Text=o.MaxThicknessMm.ToString("0.###",CultureInfo.CurrentCulture);
            ByTypeParameterBox.IsChecked=o.ByTypeParameter;GroupRoomsBox.IsChecked=o.GroupRooms;PlacementCombo.SelectedValue=o.Placement??"Level";
            lastTypeParameter=(TypeParameterCombo.SelectedItem as WFParameter)?.Key??"";TypeValueCombo.ItemsSource=new[]{new WFValue{Key=o.TypeValueKey,Text=""}};TypeValueCombo.SelectedIndex=0;
        }
        private static void SetParameter(ComboBox box,List<WFParameter> choices,string key,string name)
        {box.ItemsSource=choices;box.SelectedItem=WallFinishCatalog.Parameter(choices,key,name);box.Text=(box.SelectedItem as WFParameter)?.Name??name??"";}
        private WFParameter Parameter(ComboBox box,List<WFParameter> choices)
        {var selected=box.SelectedItem as WFParameter;return selected!=null&&(!box.IsEditable||box.Text==selected.Name)?selected:WallFinishCatalog.Parameter(choices,"",box.Text.Trim());}
        private static string ParameterName(ComboBox box,WFParameter p)=>p?.Name??box.Text.Trim();
        private static double Number(TextBox box,string label,double fallback,bool required)
        {try{return WallFinishOptions.Number(box.Text,label);}catch(ArgumentException){if(required)throw;return fallback;}}
        private bool UsesOffset()
        {string placement=(PlacementCombo.SelectedItem as WFChoice)?.Uid??"Level";return catalog.Kind=="Wall"||catalog.Kind=="Plinth"||placement=="Level"||catalog.Kind=="Floor"&&placement=="Room";}
        private WallFinishOptions ReadCore()
        {
            var source=Parameter(RoomParameterCombo,catalog.RoomParameters);var target=Parameter(WallParameterCombo,catalog.WallParameters);var type=Parameter(TypeParameterCombo,catalog.TypeParameters);var group=Parameter(GroupParameterCombo,catalog.RoomParameters);
            bool wall=catalog.Kind=="Wall"||catalog.Kind=="Plinth";
            var result=new WallFinishOptions{
                Scope=SelectedRoomsRadio.IsChecked==true?2:ActiveRoomsRadio.IsChecked==true?3:LevelRoomsRadio.IsChecked==true?1:0,
                AllRooms=AllRoomsRadio.IsChecked==true,LevelUid=(LevelCombo.SelectedItem as WFChoice)?.Uid??"",ByRoomHeight=catalog.Kind=="Wall"&&ByRoomHeightBox.IsChecked==true,
                HeightMm=Number(HeightText,"Высота",2700,wall&&ByRoomHeightBox.IsChecked!=true),OffsetMm=Number(OffsetText,"Смещение",0,UsesOffset()),Join=catalog.Kind=="Wall"&&JoinBox.IsChecked==true,RoomBounding=catalog.Kind=="Wall"&&RoomBoundingBox.IsChecked==true,
                Placement=(PlacementCombo.SelectedItem as WFChoice)?.Uid??"Level",ByThickness=ByThicknessBox.IsChecked==true,MaxThicknessMm=Number(ThicknessText,"Толщина",100,ByThicknessBox.IsChecked==true),ByTypeParameter=ByTypeParameterBox.IsChecked==true,
                TypeParameterKey=type?.Key??"",TypeParameterName=ParameterName(TypeParameterCombo,type),TypeValueKey=(TypeValueCombo.SelectedItem as WFValue)?.Key??"",GroupRooms=GroupRoomsBox.IsChecked==true,GroupParameterKey=group?.Key??"",GroupParameterName=ParameterName(GroupParameterCombo,group),
                RoomParameterKey=source?.Key??"",RoomParameterName=ParameterName(RoomParameterCombo,source),WallParameterKey=target?.Key??"",WallParameterName=ParameterName(WallParameterCombo,target)};
            result.Validate();return result;
        }
        private void RememberRows(){VariantsGrid.CommitEdit(DataGridEditingUnit.Cell,true);VariantsGrid.CommitEdit(DataGridEditingUnit.Row,true);foreach(var row in rows){var rule=row.Rule();rule.Boundary=true;cache[rule.Key]=rule;}}
        private void Refresh()
        {
            if(loading)return;
            try
            {
                RememberRows();loading=true;var o=ReadCore();LevelCombo.IsEnabled=o.Scope==1;HeightText.IsEnabled=!o.ByRoomHeight;ThicknessText.IsEnabled=o.ByThickness;
                OffsetText.IsEnabled=UsesOffset();
                TypeParameterCombo.IsEnabled=o.ByTypeParameter;TypeValueCombo.IsEnabled=o.ByTypeParameter;GroupParameterCombo.IsEnabled=o.GroupRooms;
                string selectedValue=lastTypeParameter==o.TypeParameterKey?o.TypeValueKey:"";lastTypeParameter=o.TypeParameterKey;
                var values=catalog.WallTypes.Select(t=>WallFinishCatalog.Value(t.Values,o.TypeParameterKey)).GroupBy(v=>v.Key).Select(g=>g.First()).OrderBy(v=>v.Text,StringComparer.CurrentCultureIgnoreCase).ToList();values.Insert(0,new WFValue{Key="",Text="— все значения —"});
                TypeValueCombo.ItemsSource=values;TypeValueCombo.SelectedItem=values.FirstOrDefault(v=>v.Key==selectedValue)??values[0];o.TypeValueKey=((WFValue)TypeValueCombo.SelectedItem).Key;
                var finishes=catalog.FinishTypes(o).Select(t=>new WFChoice{Uid=t.Uid,Name=t.Name}).ToList();finishes.Insert(0,new WFChoice{Name="— не задано —"});
                var pairs=catalog.SelectedRooms(o).SelectMany(room=>room.Bases.Select(basis=>new{Room=room,Basis=basis,Group=WallFinishCatalog.GroupKey(room,o)})).GroupBy(x=>WallFinishOptions.RuleKey(x.Group,x.Basis)).Select(g=>g.First()).OrderBy(x=>o.GroupRooms?WallFinishCatalog.Value(x.Room.Values,o.GroupParameterKey).Text:"Все помещения",StringComparer.CurrentCultureIgnoreCase).ThenBy(x=>catalog.BaseNames[x.Basis],StringComparer.CurrentCultureIgnoreCase).ToList();
                rows.Clear();int missing=0;
                foreach(var pair in pairs)
                {
                    WallFinishRule rule;cache.TryGetValue(WallFinishOptions.RuleKey(pair.Group,pair.Basis),out rule);string selected=rule?.FinishUid??"";
                    if(!finishes.Any(t=>t.Uid==selected)){if(selected.Length>0)missing++;selected="";}
                    string group=o.GroupRooms?WallFinishCatalog.Value(pair.Room.Values,o.GroupParameterKey).Text:"Все помещения";
                    rows.Add(new WallFinishRow{GroupKey=pair.Group,GroupLabel=group,BaseKey=pair.Basis,BaseName=catalog.Kind=="Wall"?catalog.BaseNames[pair.Basis]:group,SelectedTypeUid=selected,Boundary=true,FinishChoices=finishes});
                }
                StatusText.Text=missing>0?"Не найдены сохранённые типы в "+missing+" строках.":o.Scope==2&&catalog.SelectedRoomUids.Count==0?"После «Создать» выберите помещения в модели.":"Помещений: "+catalog.SelectedRooms(o).Count()+" · вариантов: "+rows.Count;
                ValidationMessage.Visibility=Visibility.Collapsed;
            }
            catch(Exception ex){UiSupport.Error(this,null,ex.Message);}finally{loading=false;}
        }
        private WallFinishOptions Read(bool create)
        {
            RememberRows();var o=ReadCore();o.Rules=cache.Values.ToList();
            if(create)
            {
                if(o.Scope==1&&o.LevelUid.Length==0)throw new ArgumentException("Выберите этаж.");
                if(o.GroupRooms&&o.GroupParameterKey.Length==0)throw new ArgumentException("Выберите существующий параметр группировки помещений.");
                if(o.ByTypeParameter&&o.TypeParameterKey.Length==0)throw new ArgumentException("Выберите существующий параметр фильтра типов или отключите фильтр.");
                if(o.WallParameterName.Length>0&&(o.RoomParameterKey.Length==0||o.WallParameterKey.Length==0))throw new ArgumentException("Выберите существующие параметры привязки или очистите параметр отделки.");
                if(!rows.Any(r=>!string.IsNullOrEmpty(r.SelectedTypeUid)))throw new ArgumentException("Выберите тип отделки хотя бы в одной строке.");
                if(!catalog.SelectedRooms(o).Any())throw new ArgumentException("В выбранной области нет помещений.");
            }
            return o;
        }
        private void ProfileChanged(object sender,SelectionChangedEventArgs e)
        {
            if(loading)return;string next=(ProfileCombo.SelectedItem as WFChoice)?.Uid;if(string.IsNullOrEmpty(next)||next==currentProfile)return;
            try
            {
                settings.Variants[currentProfile]=Read(false);loading=true;currentProfile=next;Load(settings.Get(next,catalog.Kind));loading=false;Refresh();
            }
            catch(Exception ex){loading=true;ProfileCombo.SelectedValue=currentProfile;loading=false;UiSupport.Error(this,null,ex.Message);}
        }
        private void Save_Click(object sender,RoutedEventArgs e)
        {try{Refresh();settings.Variants[currentProfile]=Read(false);if(save==null)throw new InvalidOperationException("Сохранение доступно из проекта Revit.");save(settings);StatusText.Text="Настройки сохранены в проект. Сохраните RVT.";}catch(Exception ex){UiSupport.Error(this,null,ex.Message);}}
        private void Create_Click(object sender,RoutedEventArgs e)
        {try{Refresh();Options=Read(true);DialogResult=true;}catch(Exception ex){UiSupport.Error(this,null,ex.Message);}}
        private void Changed(object sender,RoutedEventArgs e){Refresh();}
        private void SelectionChanged(object sender,SelectionChangedEventArgs e){Refresh();}
        private void RefreshOnLostFocus(object sender,KeyboardFocusChangedEventArgs e){Refresh();}
        private void Variants_SizeChanged(object sender,SizeChangedEventArgs e)
        {var grid=(DataGrid)sender;if(grid.Columns.Count<2)return;double width=Math.Max(200,e.NewSize.Width-SystemParameters.VerticalScrollBarWidth-2);grid.Columns[0].Width=new DataGridLength(width*.43);grid.Columns[1].Width=new DataGridLength(width*.57);}
        internal bool Show(IntPtr owner){new WindowInteropHelper(this).Owner=owner;return ShowDialog()==true;}
    }
}