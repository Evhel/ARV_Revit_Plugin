param([string]$RepositoryRoot=(Split-Path $PSScriptRoot -Parent))
$ErrorActionPreference='Stop'
Add-Type -AssemblyName PresentationFramework,PresentationCore,WindowsBase
$source=[IO.File]::ReadAllText((Join-Path $RepositoryRoot 'src/Productivity/SessionServices.cs'))
$start=$source.IndexOf('var button=new ToggleButton{');$end=$source.IndexOf('button.Template=template;',$start)+'button.Template=template;'.Length
$builder=$source.Substring($start,$end-$start).Replace('IsMouseOverProperty','UIElement.IsMouseOverProperty')
$hookStart=$source.IndexOf('private static IntPtr FirstClick');$hookEnd=$source.IndexOf('private void Status',$hookStart)
$hook=$source.Substring($hookStart,$hookEnd-$hookStart).Replace('private static','public static')
$code='using System;using System.Collections.Generic;using System.Windows;using System.Windows.Controls;using System.Windows.Controls.Primitives;using System.Windows.Media;public class ClickFixture{public class Choice{public int Id;public string Name;}public static ToggleButton Create(bool selected){var c=new Choice{Id=1,Name="Walls"};var enabled=new HashSet<int>();if(selected)enabled.Add(1);'+$builder+'button.Content="W";return button;}'+$hook+'}'
Add-Type -TypeDefinition $code -ReferencedAssemblies PresentationFramework,PresentationCore,WindowsBase,System.Xaml
$button=[ClickFixture]::Create($false)
if($button.ClickMode -ne 'Press' -or $button.Focusable -or $button.Width -lt 28 -or $button.MinWidth -gt $button.Width){throw 'Category button click/hit area regression'}
$click=[Windows.Controls.Primitives.ToggleButton].GetMethod('OnClick',[Reflection.BindingFlags]'Instance,NonPublic')
$click.Invoke($button,@())|Out-Null;if(-not $button.IsChecked){throw 'First click must enable'}
$click.Invoke($button,@())|Out-Null;if($button.IsChecked){throw 'Second click must disable'}
$arguments=[object[]]@([IntPtr]::Zero,[int]0x0021,[IntPtr]::Zero,[IntPtr]::Zero,$false)
$value=[ClickFixture].GetMethod('FirstClick').Invoke($null,$arguments)
if($value.ToInt32() -ne 1 -or -not $arguments[4]){throw 'Mouse activation consumes initial click'}
$assembly=[Reflection.Assembly]::LoadFrom((Join-Path $RepositoryRoot 'src/Productivity/bin/Release/Arv.Productivity.dll'))
$help=$assembly.GetType('ARV.Common.FinishHelpLink');$flags=[Reflection.BindingFlags]'Static,NonPublic'
foreach($title in 'Отделка стен','Отделка полов','Отделка потолков','Плинтусы','ВО_Чистовая отделка','ВО_Черновая отделка','ВО_Полы','Проверка отделки','Сбросить фильтры проверки отделки','Обновить контуры отделки','Обновить № помещений','Проверить стены и плинтуса'){
 if(-not $help.GetMethod('ForTitle',$flags).Invoke($null,@($title))){throw ('Missing F1 title '+$title)}
}
foreach($command in 'WallStartSchedule.Command','FinishingSchedulePlugin.Command','ARV.Productivity.WallFinishCommand','ARV.Productivity.CeilingFinishCommand','ARV.Productivity.FloorFinishCommand','ARV.Productivity.PlinthCommand','ARV.Productivity.FloorScheduleCommand','ARV.Productivity.FinishCheckCommand','ARV.Productivity.ResetFinishCheckCommand','ARV.Productivity.UpdateRoomNumbersCommand','ARV.Productivity.UpdateFinishContoursCommand','ARV.Productivity.CheckFinishWallsCommand'){
 if(-not $help.GetMethod('ForCommand',$flags).Invoke($null,@($command))){throw ('Missing F1 command '+$command)}
}
if($help.GetMethod('ForTitle',$flags).Invoke($null,@('Копировать виды'))){throw 'Unrelated tool linked to finishing help'}
'PASS: actual category-button builder toggles both ways, press hit area and first-click hook; F1 covers 12 finishing commands and windows. Browser and Revit not launched.'
