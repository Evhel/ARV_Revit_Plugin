param([string]$RepositoryRoot=(Split-Path $PSScriptRoot -Parent))
$ErrorActionPreference='Stop'
Add-Type -AssemblyName PresentationFramework,PresentationCore,WindowsBase
[AppDomain]::CurrentDomain.add_AssemblyResolve({param($sender,$eventArgs) $path=Join-Path 'C:/Program Files/Autodesk/Revit 2022' (([Reflection.AssemblyName]::new($eventArgs.Name)).Name+'.dll');if(Test-Path $path){return [Reflection.Assembly]::LoadFrom($path)};return $null})
$out=Join-Path $RepositoryRoot 'artifacts/panel-130-review';New-Item -ItemType Directory -Force $out | Out-Null
$script:checks=0
function Check($value,$label){$script:checks++;if(-not $value){throw $label}}
function Render($window,$name){
 $content=$window.Content
 $content.Background=$window.FindResource('Arv.Background')
 $width=$window.Width-16;$height=$window.Height-40
 $content.Measure([Windows.Size]::new($width,$height));$content.Arrange([Windows.Rect]::new(0,0,$width,$height));$content.UpdateLayout()
 $content.Dispatcher.Invoke([Action]{},[Windows.Threading.DispatcherPriority]::ApplicationIdle)
 foreach($dpi in 96,120,144,192){
  $bitmap=[Windows.Media.Imaging.RenderTargetBitmap]::new([int]($width*$dpi/96),[int]($height*$dpi/96),$dpi,$dpi,[Windows.Media.PixelFormats]::Pbgra32);$bitmap.Render($content)
  $encoder=[Windows.Media.Imaging.PngBitmapEncoder]::new();$encoder.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($bitmap))
  $stream=[IO.File]::Create((Join-Path $out ($name+'-'+$dpi+'.png')));try{$encoder.Save($stream)}finally{$stream.Dispose()}
 }
}
$ea=[Reflection.Assembly]::LoadFrom((Join-Path $RepositoryRoot 'src/ElementViews/bin/Release/ElementViews.dll'))
function NewE($name){return [Activator]::CreateInstance($ea.GetType('ARV.ElementViews.'+$name,$true))}
function Choice($id,$name){$c=NewE 'Choice';$c.Id=$id;$c.Name=$name;return $c}
$catalog=NewE 'Catalog';$catalog.Parameters.Add((Choice -1 'Порядковый номер (без параметра)'))
$catalog.SectionTypes.Add((Choice 1 'Разрез'));$catalog.Templates.Add((Choice -1 'Выберите шаблон'))
$catalog.Templates.Add((Choice 2 'АР_Разрез 1:20'));$catalog.Templates.Add((Choice 3 'АР_План 1:50'))
$catalog.ViewportTypes.Add((Choice -1 'По умолчанию проекта'))
$element=[Activator]::CreateInstance($ea.GetType('ARV.ElementViews.MainWindow'),[object[]]@($catalog))
$element.Rows[0].TitleSuffix='Разрез'
Check ($element.Rows[0].TitlePreview -ceq 'Разрез Пм-1') 'Title preview uses same title formula'
$element.Rows[0].TitleSuffix='';Check ($element.Rows[0].TitlePreview -ceq 'Пм-1') 'Empty title suffix keeps mark'
$element.Rows[0].TitleSuffix='Разрез';$element.Rows[0].TemplateId=3
Check ($element.Rows[0].Templates.Count -eq 3 -and $element.Rows[3].Templates.Count -eq 3) 'Plan templates selectable for horizontal and side sections'
$element.ScheduleRows[1].DownText='12,5'
$saved=$element.CaptureSettings();Check ($saved.Version -eq 6 -and $saved.Schedules[1].Down -ceq '12.5') 'Gap captured without culture ambiguity'
$settingsType=$ea.GetType('ARV.ElementViews.SettingsFile')
$path=Join-Path $out 'settings-v6.json';$saveArgs=New-Object object[] 2;$saveArgs[0]=[string]$path;$saveArgs[1]=$saved.PSObject.BaseObject;$settingsType.GetMethod('Save').Invoke($null,$saveArgs)
$loaded=$settingsType.GetMethod('Load').Invoke($null,[object[]]@([string]$path));$element.ScheduleRows[1].DownText='0';$element.ApplySettings($loaded)
Check ($element.ScheduleRows[1].DownText -ceq '12.5' -and $element.Rows[0].TemplateId -eq 3) 'Gap and selected plan template survive real JSON round trip'
$old=$element.CaptureSettings();$old.Version=5;$old.Schedules[1].Down=$null;$element.ApplySettings($old)
Check ($element.ScheduleRows[1].DownText -ceq '0') 'Old version 5 migrates missing gaps to zero'
$bad=$element.CaptureSettings();$bad.Schedules[1].Down='-1';$before=$element.FindName('SheetPrefixTextBox').Text;$bad.SheetPrefix='SHOULD NOT APPLY'
$rejected=$false;try{$element.ApplySettings($bad)}catch{$rejected=$true}
Check ($rejected -and $element.FindName('SheetPrefixTextBox').Text -ceq $before) 'Invalid gap rejected before independent settings mutate'
Check (@($element.FindName('SchedulesGrid').Columns|Where-Object {$_.Header -ceq 'Параметр в свойство спецификации'}).Count -eq 1) 'Requested schedule column label'
Check (@($element.FindName('SchedulesGrid').Columns|Where-Object {$_.Header -ceq 'Вниз от предыдущей, мм'}).Count -eq 1) 'Individual gap column exists'
Render $element 'element-views'
$element.FindName('SettingsTabs').SelectedItem=$element.FindName('SchedulesTab');Render $element 'element-schedules'
$na=[Reflection.Assembly]::LoadFrom((Join-Path $RepositoryRoot 'src/ViewNumberingPlugin/bin/Release/ViewNumberingPlugin.dll'))
$number=[Activator]::CreateInstance($na.GetType('ViewNumberingPlugin.NumberingDialog'))
$prefix=$number.FindName('PrefixTextBox');$prefix.Text='КР-';$prefix.Select(1,1)
$number.GetType().GetMethod('InsertInvisible_Click',[Reflection.BindingFlags]'Instance,NonPublic').Invoke($number,[object[]]@($null,[Windows.RoutedEventArgs]::new()))
Check ($number.Prefix -ceq ('К'+[char]0x202c+'-') -and $prefix.SelectionStart -eq 2 -and $prefix.SelectionLength -eq 0) 'PDF replaces selection and preserves exact code point/caret'
$prefix.Text='';$number.GetType().GetMethod('InsertInvisible_Click',[Reflection.BindingFlags]'Instance,NonPublic').Invoke($number,[object[]]@($null,[Windows.RoutedEventArgs]::new()))
Check ($number.Prefix.Length -eq 1 -and [int]$number.Prefix[0] -eq 0x202c) 'PDF alone is a valid nonempty prefix'
$prefix.Text='КР-'+[char]0x202c;Render $number 'numbering'
$pa=[Reflection.Assembly]::LoadFrom((Join-Path $RepositoryRoot 'src/Productivity/bin/Release/Arv.Productivity.dll'))
$list=[Activator]::CreateInstance([Collections.Generic.List``1].MakeGenericType($pa.GetType('ARV.Productivity.FilterChoice')))
for($i=0;$i -lt 200;$i++){$row=[Activator]::CreateInstance($pa.GetType('ARV.Productivity.FilterChoice'));$row.Id=$i;$row.Name=if($i -lt 20){'АР_Отделка стен '+$i}else{'КР_Очень длинное название фильтра арматуры для проверки прокрутки и сокращения текста '+$i};$list.Add($row)}
$filterArgs=New-Object object[] 1;$filterArgs[0]=$list;$delete=[Activator]::CreateInstance($pa.GetType('ARV.Productivity.DeleteFiltersWindow'),$filterArgs)
$box=$delete.FindName('FiltersList');Check ($box.Items.Count -eq 200 -and $box.SelectionMode -eq 'Extended') 'All filters and extended multiselection present'
$box.SelectedItems.Add($box.Items[0])|Out-Null;$box.SelectedItems.Add($box.Items[1])|Out-Null
Check ($delete.FindName('DeleteButton').IsEnabled -and $box.SelectedItems.Count -eq 2) 'Multiple selection enables delete'
$delete.FindName('SearchTextBox').Text='отДЕЛКа'
Check ($box.Items.Count -eq 20 -and $box.SelectedItems.Count -eq 0 -and -not $delete.FindName('DeleteButton').IsEnabled) 'Substring ignores case and clears hidden selection'
$delete.FindName('SearchTextBox').Text='не существует'
Check ($box.Items.Count -eq 0 -and -not $delete.FindName('DeleteButton').IsEnabled) 'No matches leaves deletion disabled'
Render $delete 'delete-empty'
$delete.FindName('SearchTextBox').Text='';$box.SelectedItems.Add($box.Items[0])|Out-Null;$box.SelectedItems.Add($box.Items[1])|Out-Null
Render $delete 'delete-filters'
Check ($delete.ResizeMode -eq 'NoResize' -and $delete.Height -eq 480) 'Compact fixed filter window'
$filterArgs[0]=[Activator]::CreateInstance($list.GetType());$empty=[Activator]::CreateInstance($pa.GetType('ARV.Productivity.DeleteFiltersWindow'),$filterArgs)
Check ($empty.FindName('FiltersList').Items.Count -eq 0 -and -not $empty.FindName('DeleteButton').IsEnabled) 'Model with no filters remains usable'
foreach($window in @($element,$number,$delete,$empty)){$window.Close()}
'PASS: '+$script:checks+' focused UI/settings checks; 24 renders at 96/120/144/192 DPI. No Revit execution.'
