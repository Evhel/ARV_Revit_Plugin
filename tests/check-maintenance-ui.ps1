param([string]$RepositoryRoot=(Split-Path $PSScriptRoot -Parent))
$ErrorActionPreference='Stop'
Add-Type -AssemblyName PresentationFramework,PresentationCore,WindowsBase
[AppDomain]::CurrentDomain.add_AssemblyResolve({param($sender,$eventArgs) $path=Join-Path 'C:\Program Files\Autodesk\Revit 2022' (([Reflection.AssemblyName]::new($eventArgs.Name)).Name+'.dll');if(Test-Path $path){return [Reflection.Assembly]::LoadFrom($path)};return $null})
$a=[Reflection.Assembly]::LoadFrom((Join-Path $RepositoryRoot 'src/Productivity/bin/Release/Arv.Productivity.dll'))
$flags=[Reflection.BindingFlags]'Public,NonPublic,Instance'
function Make($name,$values){return [Activator]::CreateInstance($a.GetType('ARV.Productivity.'+$name,$true),$flags,$null,[object[]]$values,$null)}
function Field($o,$name){return $o.GetType().GetField($name,$flags).GetValue($o)}
function BaseField($o,$name){return $a.GetType('ARV.Productivity.ToolWindow').GetField($name,$flags).GetValue($o)}
$out=Join-Path $RepositoryRoot 'artifacts/maintenance-ui-review';New-Item -ItemType Directory -Force $out | Out-Null
$pickType=$a.GetType('ARV.Productivity.Pick');$listType=[Collections.Generic.List``1].MakeGenericType($pickType);$categories=[Activator]::CreateInstance($listType)
for($i=0;$i -lt 40;$i++){$categories.Add((Make 'Pick' @($i,('Категория '+$i))))}
$colors=[byte[][]]@([byte[]]@(87,0,127),[byte[]]@(240,90,160),[byte[]]@(255,216,0))
$color=Make 'ColorParametersWindow' @($categories,$colors)
$values=Field $color 'Values';for($i=0;$i -lt 60;$i++){$values.Children.Add([Windows.Controls.Button]@{Content=('Значение параметра '+$i);Height=28;HorizontalContentAlignment='Left'})|Out-Null}
$parameter=Field $color 'Parameter';$parameter.ItemsSource=@((Make 'Pick' @(1,'ADSK_Группирование')));$parameter.SelectedIndex=0
$room=Make 'RoomHeightWindow' @()
$rowType=$a.GetType('ARV.Productivity.FinishWallIssue');$rows=[Activator]::CreateInstance([Collections.Generic.List``1].MakeGenericType($rowType))
for($i=0;$i -lt 25;$i++){$row=Make 'FinishWallIssue' @();$row.RoomLabel='Помещение '+(101+[int]($i/10))+' · Кабинет';$row.ElementId=100000+$i;$row.ElementName='Отделка стен · Штукатурка 20 мм';$row.Reason=if($i%4 -eq 0){'Исходное помещение удалено или больше не существует в текущем документе.'}else{'Не соответствует границе помещения.'};$rows.Add($row)}
$report=Make 'FinishWallsReportWindow' @('Проверено: 120. Не соответствует: 25. Проблемных элементов: 25. Допуск: 1 мм.',$rows)
foreach($case in @(@('color',$color),@('room-height',$room),@('wall-report',$report))){
 $window=$case[1];if($window.ResizeMode -ne 'NoResize'){throw 'Window resizes.'};$scroll=BaseField $window 'BodyScroll';if($scroll.VerticalScrollBarVisibility -ne 'Disabled'){throw 'Outer scrolling must be disabled.'}
 $content=$window.Content;$window.Content=$null;$frame=[Windows.Controls.Border]::new();$frame.Background=$window.FindResource('Arv.Background');$frame.Child=$content
 foreach($dpi in 96,144){$width=$window.Width-16;$height=$window.Height-40;$frame.Measure([Windows.Size]::new($width,$height));$frame.Arrange([Windows.Rect]::new(0,0,$width,$height));$frame.UpdateLayout();$bitmap=[Windows.Media.Imaging.RenderTargetBitmap]::new([int]($width*$dpi/96),[int]($height*$dpi/96),$dpi,$dpi,[Windows.Media.PixelFormats]::Pbgra32);$bitmap.Render($frame);$encoder=[Windows.Media.Imaging.PngBitmapEncoder]::new();$encoder.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($bitmap));$stream=[IO.File]::Create((Join-Path $out ($case[0]+'-'+$dpi+'.png')));try{$encoder.Save($stream)}finally{$stream.Dispose()}}
 if($case[0] -eq 'color'){foreach($name in 'CategoryScroll','ValueScroll'){$s=Field $window $name;if($s.ScrollableHeight -le 0){throw ('List does not scroll: '+$name)}}}
 if($case[0] -eq 'wall-report'){$table=Field $window 'Table';if($table.ItemsSource.Groups.Count -lt 2 -or $table.Columns.Count -ne 3){throw 'Grouped report not built.'}}
 $window.Close()
}
'PASS: three actual compact windows, fixed size, list-only scrolling and grouped report; rendered 96/144 DPI. No Revit execution.'
