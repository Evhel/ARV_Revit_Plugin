using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Media.Imaging;
using Autodesk.Revit.UI;

namespace ARV_Ribbon
{
    public class App : IExternalApplication
    {
        private const string TabName = "ARV";
        private static readonly string PluginsFolder = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
        private static readonly Dictionary<string,string> FinishLabels=new Dictionary<string,string>();
        private static readonly Dictionary<string,PushButtonData> FinishItems=new Dictionary<string,PushButtonData>();
        private static readonly string[] FinishOrder={"ARV.Productivity.CeilingFinishCommand","ARV.Productivity.WallFinishCommand","ARV.Productivity.FloorFinishCommand","ARV.Productivity.PlinthCommand","ARV.Productivity.FinishCheckCommand","WallStartSchedule.Command","FinishingSchedulePlugin.Command","ARV.Productivity.FloorScheduleCommand"};
        private static readonly Dictionary<string,RibbonItem> Groups=new Dictionary<string,RibbonItem>();

        public Result OnStartup(UIControlledApplication app)
        {
            var errors = new List<string>();
            Groups.Clear();FinishItems.Clear();FinishLabels.Clear();
            int added = 0;
            try
            {
                try { app.CreateRibbonTab(TabName); }
                catch (Autodesk.Revit.Exceptions.ArgumentException) { /* Вкладка уже существует. */ }
                added += Add(app, "Сайт", "BuildinOpener", "BuildinOpener.OpenBuildinCommand", "ARV.png", "ARV", "Открыть документацию ARV", errors, "BuildinOpener.SiteAvailability");
                added += Add(app, "АР", "Arv.Productivity", "ARV.Productivity.WallFinishCommand", "WallFinish.png", "Отделка стен", "Создает отделку стен в помещениях", errors);
                added += Add(app, "АР", "Arv.Productivity", "ARV.Productivity.CeilingFinishCommand", "CeilingFinish.png", "Отделка потолков", "Создает потолки в помещениях", errors);
                added += Add(app, "АР", "Arv.Productivity", "ARV.Productivity.FloorFinishCommand", "FloorFinish.png", "Отделка полов", "Создает отделку пола в помещениях", errors);
                added += Add(app, "АР", "Arv.Productivity", "ARV.Productivity.PlinthCommand", "Plinth.png", "Плинтусы", "Создает плинтуса в помещениях", errors);
                added += Add(app, "АР", "Arv.Productivity", "ARV.Productivity.FinishCheckCommand", "FinishCheck.png", "Проверка отделки", "Раскрасить стены, перекрытия и потолки по ADSK_Группирование на активном виде", errors);
                added += Add(app, "АР", "WallStartSchedule", "WallStartSchedule.Command", "StartWall.png", "ВО_Черновая отделка", "Записать черновую отделку в параметры помещений", errors);
                added += Add(app, "АР", "FinishingSchedulePlugin", "FinishingSchedulePlugin.Command", "FinishWall.png", "ВО_Чистовая отделка", "Записать чистовую отделку в параметры помещений", errors);
                added += Add(app, "АР", "Arv.Productivity", "ARV.Productivity.FloorScheduleCommand", "FloorSchedule.png", "ВО_Полы", "Записать список номеров помещений в параметры перекрытий", errors);
                added += Add(app, "АР", "Arv.Productivity", "ARV.Productivity.ResetFinishCheckCommand", "ResetFinishCheck.png", "Сбросить фильтры проверки отделки", "Удалить из проекта фильтры, созданные кнопкой «Проверка отделки», со всех видов и шаблонов", errors,group:"Проверка отделки",parentIcon:"FinishCheck.png",split:true);
                added += Add(app, "АР", "Arv.Productivity", "ARV.Productivity.UpdateRoomNumbersCommand", "UpdateRoomNumbers.png", "Обновить № помещений", "Обновить ADSK_Группирование отделки по сохранённой связи с помещением", errors,group:"Изменения отделки",parentIcon:"FinishChanges.png");
                added += Add(app, "АР", "Arv.Productivity", "ARV.Productivity.UpdateFinishContoursCommand", "UpdateFinishContours.png", "Обновить контуры отделки", "Обновить контуры полов и потолков плагина по границам связанных помещений", errors,group:"Изменения отделки",parentIcon:"FinishChanges.png");
                added += Add(app, "АР", "Arv.Productivity", "ARV.Productivity.CheckFinishWallsCommand", "CheckFinishWalls.png", "Проверить стены и плинтуса", "Проверить отделку плагина на активном виде, выделить несовпадающие участки цветом и сгруппировать отчёт по помещениям", errors,group:"Изменения отделки",parentIcon:"FinishChanges.png");
                added += Add(app, "Графика", "HideCategory", "HideCategory.ExternalCommand", "HideKat.png", "Категория: скрыть", "Скрыть категорию во всех подходящих видах и шаблонах", errors, group:"Категория",parentIcon:"Category.png");
                added += Add(app, "Графика", "HideCategory", "HideCategory.ShowCommand", "ShowCategory.png", "Категория: показать", "Показать категорию во всех подходящих видах и шаблонах", errors, group:"Категория",parentIcon:"Category.png");
                added += Add(app, "Графика", "HideSubCategory", "HideCategory.ExternalCommand", "HideSubK.png", "Подкатегория: скрыть", "Скрыть подкатегорию во всех подходящих видах и шаблонах", errors, group:"Подкатегория",parentIcon:"SubCategory.png");
                added += Add(app, "Графика", "HideSubCategory", "HideCategory.ShowCommand", "ShowSubCategory.png", "Подкатегория: показать", "Показать подкатегорию во всех подходящих видах и шаблонах", errors, group:"Подкатегория",parentIcon:"SubCategory.png");
                added += Add(app, "АР", "LayerFlag", "ARV.LayerFlag.PlaceCommand", "LayerFlag.png", "Флажок", "Одна выноска по слоям нескольких элементов", errors, group:"Флажок",parentIcon:"LayerFlag.png",split:true);
                added += Add(app, "АР", "LayerFlag", "ARV.LayerFlag.SettingsCommand", "LayerFlagSettings.png", "Настройки флажка", "Параметр материала и исключения для флажка в текущем проекте", errors, group:"Флажок",parentIcon:"LayerFlag.png",split:true);
                added += Add(app, "АР", "LayerFlag", "ARV.LayerFlag.UpdateFlagsCommand", "LayerFlagUpdate.png", "Обновить флажки", "Перечитать состав и параметры материалов всех связанных флажков проекта", errors, group:"Флажок",parentIcon:"LayerFlag.png",split:true);
                added += Add(app, "Виды", "CreateBlankSheetsPlugin", "CreateBlankSheetsPlugin.CreateBlankSheetsCommand", "NewSheet.png", "Создать листы", "Создать листы с выбранной основной надписью", errors);
                added += Add(app, "Виды", "CopyViewsWithRename", "CopyViewsWithRename.RenameCommand", "Rename.png", "Переименовать", "Заменить текст, добавить префикс или суффикс выбранным видам и листам", errors);
                added += Add(app, "Виды", "CopyViewsWithRename", "CopyViewsWithRename.CopyViewsCommand", "CopyView.png", "Копировать\nвиды", "Копировать выбранные виды с переименованием", errors);
                added += Add(app, "Виды", "PlaceViewsOnSheet", "PlaceViewsOnSheet.PlaceViewsCommand", "ViewsToSheets.png", "Виды\nна лист", "Разместить выбранные виды по алфавиту параметра «Имя вида»", errors);
                added += Add(app, "КР", "Arv.Productivity", "ARV.Productivity.FoundationWaterproofingCommand", "FoundationWaterproofing.png", "Гидроизоляция\nФП", "Создать основу по нижним граням плиты и открыть крышу по грани; создание крыши завершается вручную", errors);
                added += Add(app, "КР", "Arv.ConcreteLayer", "ARV.RoofLayerHost.Command", "ConcreteLayer.png", "Бетонный\nслой", "Создать основу арматуры из выбранного слоя крыши и показать её в отдельном 3D-виде", errors);
                added += Add(app, "КР", "Arv.Productivity", "ARV.Productivity.FoundationRebarLayerCommand", "ConcreteLayer.png", "Слой\nпод ФП", "Создать слой под выбранным элементом или предыдущим слоем. Задайте материал и толщину по нормали.", errors);
                added += Add(app, "КР", "ElementViews", "ARV.ElementViews.Command", "ElementViews.png", "Создать виды\nэлемента", "Создать разрезы элемента, горизонтальные планы и отдельный лист", errors);
                added += Add(app, "Виды", "TightCropPlugin", "AdjustCropToBreakLines.AdjustCropToBreakLinesCommand", "ViewsCut.png", "Обрезать\nвиды", "Подогнать прямоугольную обрезку без изменения глубины", errors);
                added += Add(app, "Виды", "ViewNumberingPlugin", "ViewNumberingPlugin.Command", "ViewNumber.png", "Нумерация\nвидов", "Нумеровать выбранные видовые экраны по положению на листе", errors);
                added += Add(app, "Модель", "CreateViewsForWorksets", "WorksetViewsPlugin.WorksetViewsCommand", "Worksets.png", "3D по РН", "Создать отдельный 3D-вид для каждого пользовательского рабочего набора", errors);
                added += Add(app, "Модель", "Arv.Productivity", "ARV.Productivity.ModelsToTemplatesCommand", "ModelsToTemplates.png", "Перевести модели\nв шаблоны", "Пакетно создать RTE: удалить экземпляры обобщённых моделей, связи и рабочие наборы; исходные RVT не изменяются", errors, availability:"ARV.Productivity.TemplateBatchAvailability");
                added += Add(app, "Модель", "Arv.OriginRelocator", "Arv.OriginRelocator.MoveToInternalOriginCommand", "OriginToZero.png", "Перенос\nв 0,0", "Перенести выбранную точку проекта во внутренний 0,0 по X и Y", errors);
                added += Add(app, "КР", "AreaReinforcementHosts", "ARV.AreaReinforcementHosts.RehostSingleCommand", "RehostArea.png", "Новая\nоснова АП", "Выбрать армирование по площади и назначить новую основу", errors);
                added += Add(app, "КР", "AreaReinforcementHosts", "ARV.AreaReinforcementHosts.RehostByFloorCommand", "RehostAreasFloor.png", "Поменять этаж\nоснов АП", "Назначить основы выбранным армированиям по нижней границе контура на выбранном этаже", errors);
                added += Add(app, "КР", "Arv.Productivity", "ARV.Productivity.RebarReleaseCommand", "RebarRelease.png", "Зависимости арматуры: снять", "Снять связи с соседней арматурой", errors, group:"Зависимости",parentIcon:"RebarConstraints.png");
                added += Add(app, "КР", "Arv.Productivity", "ARV.Productivity.RebarResetCommand", "RebarReset.png", "Зависимости арматуры: по умолчанию", "Вернуть зависимости по умолчанию", errors, group:"Зависимости",parentIcon:"RebarConstraints.png");
                added += Add(app, "КР", "Arv.Productivity", "ARV.Productivity.RebarHostColorCommand", "RebarHostColor.png", "Проверка основы\nарматуры", "Создать фильтры проверки основы по марке конструкций", errors,group:"Проверка основы\nарматуры",parentIcon:"RebarHostColor.png",split:true);
                added += Add(app, "КР", "Arv.Productivity", "ARV.Productivity.ResetRebarHostCheckCommand", "ResetFinishCheck.png", "Сбросить фильтры проверки основы", "Удалить из проекта фильтры проверки основы арматуры со всех видов и шаблонов", errors,group:"Проверка основы\nарматуры",parentIcon:"RebarHostColor.png",split:true);
                added += Add(app, "КР", "Arv.Productivity", "ARV.Productivity.AnalyticalOnCommand", "AnalyticalOn.png", "Вкл аналитику", "Включить аналитику во всей модели", errors, group:"Аналитика",parentIcon:"Analytical.png");
                added += Add(app, "КР", "Arv.Productivity", "ARV.Productivity.AnalyticalOffCommand", "AnalyticalOff.png", "Откл аналитику", "Отключить аналитику во всей модели", errors, group:"Аналитика",parentIcon:"Analytical.png");
                added += Add(app, "Модель", "Arv.Productivity", "ARV.Productivity.SelectionPaletteCommand", "SelectionFilter.png", "Панель\nвыбора", "Постоянная панель категорий, настройки и JSON", errors);
                added += Add(app, "Модель", "Arv.Productivity", "ARV.Productivity.DuplicatesCommand", "Duplicates.png", "Найти\nдубли", "Найти одинаковую геометрию и удалить выбранные дубли с предварительным просмотром", errors);
                added += Add(app, "Модель", "Arv.Productivity", "ARV.Productivity.ParameterBrushCommand", "ParameterBrush.png", "Супер-кисточка", "Перенести тип и все доступные параметры экземпляра внутри одной категории; линия привязки стен сохраняется", errors);
                added += Add(app, "Графика", "Arv.Productivity", "ARV.Productivity.DeleteFiltersCommand", "DeleteFilters.png", "Удалить\nфильтры", "Выбрать фильтры модели, найти по названию и удалить со всех видов и шаблонов", errors);
                added += Add(app, "Графика", "Arv.Productivity", "ARV.Productivity.ColorParametersCommand", "ColorParameters.png", "Раскрасить по\nпараметрам", "Поиск параметра, контрастные цвета, градиент, временный вид", errors);
                added += Add(app, "Графика", "Arv.Productivity", "ARV.Productivity.SignaturesShowCommand", "SignaturesShow.png", "Подписи: показать", "Показать подписи на листах и размещённых видах", errors,group:"Подписи",parentIcon:"Signatures.png");
                added += Add(app, "Графика", "Arv.Productivity", "ARV.Productivity.SignaturesHideCommand", "SignaturesHide.png", "Подписи: скрыть", "Скрыть подписи на листах и размещённых видах", errors,group:"Подписи",parentIcon:"Signatures.png");
                added += Add(app, "АР", "Arv.Productivity", "ARV.Productivity.RoomTagCornerCommand", "RoomTagCorner.png", "Марка\nв угол", "Переместить марки в правый или левый нижний угол помещений на плане", errors);
                added += Add(app, "АР", "Arv.Productivity", "ARV.Productivity.RoomHeightCommand", "RoomHeight.png", "Растянуть\nпомещения", "Определить высоту до потолка или перекрытия с учётом связей", errors);
                added += Add(app, "АР", "Arv.Productivity", "ARV.Productivity.MasonryDimensionsCommand", "MasonryDimensions.png", "Кладочные\nразмеры", "Привязать прямые перегородки к монолиту и двери к стенам", errors);
                added += Add(app, "АР", "Arv.Productivity", "ARV.Productivity.RoomScanCommand", "RoomElevations.png", "Развертка\nпомещений", "Развёртки, обозначения на плане и размещение без пересечений", errors);
                added += Add(app, "АР", "Arv.Productivity", "ARV.Productivity.WindowsDoorsCommand", "DoorsViews.png", "Окна и двери", "Неповторяющиеся типы окон и дверей, марки и размеры", errors);
                added += Add(app, "АР", "Arv.Productivity", "ARV.Productivity.CurtainsCommand", "CurtainViews.png", "Витражи", "Развёртки прямых и криволинейных витражей", errors);
            }
            catch (Exception ex) { errors.Add(ex.Message); }
            if (errors.Count > 0) TaskDialog.Show("Панель ARV", $"Подключено команд: {added} из 54.\n" + string.Join("\n", errors));
            return added == 0 ? Result.Failed : Result.Succeeded;
        }

        private static void AddGraphicsStack(RibbonPanel panel)
        {
            // Exactly the same keys used by Add for these existing groups.
            var keys = new[] { "Графика.Категория", "Графика.Подкатегория", "Графика.Подписи" };
            // Explicit idempotency: never add a second stack, even if this helper is called again.
            if (Groups.ContainsKey(keys[0])) return;
            var labels = new[] { "Категория", "Подкатегория", "Подписи" };
            var icons = new[] { "Category.png", "SubCategory.png", "Signatures.png" };
            var data = new PulldownButtonData[3];
            for (int i = 0; i < data.Length; i++)
            {
                var image = new BitmapImage();
                image.BeginInit();
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.DecodePixelWidth = 16;
                image.UriSource = new Uri(Path.Combine(PluginsFolder, icons[i]));
                image.EndInit();
                image.Freeze();
                data[i] = new PulldownButtonData("ARV.Group." + keys[i], labels[i]) { Image = image, LargeImage = image };
            }
            var items = panel.AddStackedItems(data[0], data[1], data[2]);
            Groups.Add(keys[0], items[0]);
            Groups.Add(keys[1], items[1]);
            Groups.Add(keys[2], items[2]);
        }

        private static int Add(UIControlledApplication app, string panelName, string assembly, string command,
            string iconName, string label, string tooltip, List<string> errors,
            string availability = "ARV.Common.ProjectCommandAvailability",string group=null,string parentIcon=null,bool split=false)
        {
            try
            {
                string path = Path.Combine(PluginsFolder, assembly + ".dll");
                if (!File.Exists(path)) throw new FileNotFoundException("Отсутствует DLL", path);
                var panel = app.GetRibbonPanels(TabName).FirstOrDefault(p => p.Name == panelName) ?? app.CreateRibbonPanel(TabName, panelName);
                var data = new PushButtonData(assembly + "." + command, label, path, command) { ToolTip = tooltip, AvailabilityClassName = availability };
                if(ARV.Common.FinishHelpLink.ForCommand(command))data.SetContextualHelp(new ContextualHelp(ContextualHelpType.Url,ARV.Common.FinishHelpLink.Url));
                string icon = Path.Combine(PluginsFolder, iconName);
                if (!File.Exists(icon)) icon = Path.Combine(PluginsFolder, "Images", iconName);
                if (File.Exists(icon))
                {
                    try
                    {
                        var bitmap = new BitmapImage();
                        bitmap.BeginInit(); if(FinishOrder.Contains(command))bitmap.DecodePixelWidth=16; bitmap.CacheOption = BitmapCacheOption.OnLoad; bitmap.UriSource = new Uri(icon); bitmap.EndInit(); bitmap.Freeze();
                        data.LargeImage = bitmap; data.Image = bitmap;
                    }
                    catch (Exception ex) { errors.Add(iconName + ": " + ex.Message); }
                }
                else errors.Add("Не найдена иконка " + iconName);
                if(panelName=="АР"&&FinishOrder.Contains(command))
                {
                    FinishItems.Add(command,data);FinishLabels.Add(command,label);
                    if(FinishItems.Count==FinishOrder.Length)
                    {
                        var first=panel.AddStackedItems(FinishItems[FinishOrder[0]],FinishItems[FinishOrder[1]],FinishItems[FinishOrder[2]]);
                        var checkData=FinishItems[FinishOrder[4]];
                        var check=new SplitButtonData("ARV.Group.АР.Проверка отделки","Проверка отделки"){Image=checkData.Image,LargeImage=checkData.Image};
                        check.SetContextualHelp(new ContextualHelp(ContextualHelpType.Url,ARV.Common.FinishHelpLink.Url));
                        var changeImage=new BitmapImage();changeImage.BeginInit();changeImage.CacheOption=BitmapCacheOption.OnLoad;changeImage.DecodePixelWidth=16;changeImage.UriSource=new Uri(Path.Combine(PluginsFolder,"FinishChanges.png"));changeImage.EndInit();changeImage.Freeze();
                        var changes=new PulldownButtonData("ARV.Group.АР.Изменения отделки","Изменения отделки"){Image=changeImage,LargeImage=changeImage};
                        changes.SetContextualHelp(new ContextualHelp(ContextualHelpType.Url,ARV.Common.FinishHelpLink.Url));
                        var second=panel.AddStackedItems(FinishItems[FinishOrder[3]],check,changes);
                        var third=panel.AddStackedItems(FinishItems[FinishOrder[5]],FinishItems[FinishOrder[6]],FinishItems[FinishOrder[7]]);
                        var checkButton=(SplitButton)second[1];checkButton.IsSynchronizedWithCurrentItem=false;var checkMenuItem=checkButton.AddPushButton(checkData);
                        var checkMenuImage=new BitmapImage();checkMenuImage.BeginInit();checkMenuImage.CacheOption=BitmapCacheOption.OnLoad;checkMenuImage.UriSource=new Uri(Path.Combine(PluginsFolder,"FinishCheck.png"));checkMenuImage.EndInit();checkMenuImage.Freeze();checkMenuItem.LargeImage=checkMenuImage;
                        // A stacked parent needs a decoded 16px image; the dropdown retains 32px.
                        // Do not rely on the native compact button to resize a full-size menu image.
                        // Revit displays the FIRST child's properties when synchronization is disabled.
                        // Its small Image must therefore be 16px too, independently of LargeImage in the menu.
                        var checkRibbonImage=checkData.Image;checkMenuItem.Image=checkRibbonImage;checkButton.Image=checkRibbonImage;checkButton.LargeImage=checkRibbonImage;
                        Groups.Add("АР.Проверка отделки",checkButton);Groups.Add("АР.Изменения отделки",second[2]);
                        for(int i=0;i<3;i++){ShowCaption(first[i],FinishLabels[FinishOrder[i]],errors);ShowCaption(third[i],FinishLabels[FinishOrder[i+5]],errors);}
                        ShowCaption(second[0],FinishLabels[FinishOrder[3]],errors);ShowCaption(second[1],"Проверка отделки",errors,checkRibbonImage);ShowCaption(second[2],"Изменения отделки",errors);
                    }
                }
                else if(group==null)panel.AddItem(data);
                else
                {
                    string key=panelName+"."+group;
                    if(!Groups.TryGetValue(key,out RibbonItem parent))
                    {
                        if (panelName == "Графика" && (group == "Категория" || group == "Подкатегория" || group == "Подписи"))
                        {
                            AddGraphicsStack(panel);
                            parent = Groups[key];
                        }
                        else
                        {
                            var parentImage=new BitmapImage();parentImage.BeginInit();parentImage.CacheOption=BitmapCacheOption.OnLoad;parentImage.UriSource=new Uri(Path.Combine(PluginsFolder,parentIcon));parentImage.EndInit();parentImage.Freeze();
                            if(split){var item=(SplitButton)panel.AddItem(new SplitButtonData("ARV.Group."+key,group){LargeImage=parentImage,Image=parentImage});item.IsSynchronizedWithCurrentItem=false;parent=item;}
                            else parent=panel.AddItem(new PulldownButtonData("ARV.Group."+key,group){LargeImage=parentImage,Image=parentImage});
                            Groups.Add(key,parent);
                        }
                    }
                    if(parent is SplitButton splitButton)splitButton.AddPushButton(data);else ((PulldownButton)parent).AddPushButton(data);
                }
                return 1;
            }
            catch (Exception ex) { errors.Add(assembly + ": " + ex.Message); return 0; }
        }
        private static void ShowCaption(RibbonItem item,string text,List<string> errors,System.Windows.Media.ImageSource image=null)
        {
            item.ItemText=text;
            // Revit 2022 exposes ItemText but not the compact RibbonButton.ShowText flag.
            // The host's existing ribbon item is used; AdWindows is not shipped with ARV.
            try
            {
                var method=typeof(RibbonItem).GetMethod("getRibbonItem",BindingFlags.Instance|BindingFlags.NonPublic);
                if(method==null)throw new MissingMethodException("RibbonItem.getRibbonItem");
                var native=method.Invoke(item,null);
                RibbonCaption.Apply(native,text);
                if(image!=null)RibbonCaption.ApplyIcon(native,image);
            }
            catch(Exception ex){errors.Add("Подпись «"+text+"»: "+ex.Message);}
        }
        public Result OnShutdown(UIControlledApplication app) { ARV.Productivity.SessionServices.Stop();return Result.Succeeded; }
    }
}
