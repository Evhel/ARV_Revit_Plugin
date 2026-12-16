param([string]$RepositoryRoot=(Split-Path $PSScriptRoot -Parent))
$ErrorActionPreference='Stop'
Add-Type -AssemblyName PresentationFramework,PresentationCore,WindowsBase
[AppDomain]::CurrentDomain.add_AssemblyResolve({param($sender,$eventArgs)
 $name=([Reflection.AssemblyName]::new($eventArgs.Name)).Name
 $path=Join-Path 'C:\Program Files\Autodesk\Revit 2022' ($name+'.dll')
 if(Test-Path -LiteralPath $path){return [Reflection.Assembly]::LoadFrom($path)}
 return $null
})
$assembly=[Reflection.Assembly]::LoadFrom((Join-Path $RepositoryRoot 'src\LayerFlag\bin\Release\LayerFlag.dll'))
function New-ObjectOf($name){return [Activator]::CreateInstance($assembly.GetType('ARV.LayerFlag.'+$name,$true))}
function New-ListOf($name){return ,([Activator]::CreateInstance([System.Collections.Generic.List``1].MakeGenericType($assembly.GetType('ARV.LayerFlag.'+$name,$true))))}
$parameters=New-ListOf 'ParameterChoice'
$p=New-ObjectOf 'ParameterChoice';$p.Key='name';$p.Name='Имя материала';$parameters.Add($p)
$p=New-ObjectOf 'ParameterChoice';$p.Key='id:-1';$p.Name='Модель';$parameters.Add($p)
$materials=New-ListOf 'MaterialChoice'
foreach($name in @('ADSK_Бетон','Кирпич керамический полнотелый — длинное имя материала для проверки','Утеплитель','Штукатурка')){
 $m=New-ObjectOf 'MaterialChoice';$m.Key=$name;$m.Name=$name;$m.Excluded=($name -eq 'Утеплитель');$materials.Add($m)
}
$settings=New-ObjectOf 'FlagSettings';$settings.ParameterKey='id:-1';$settings.CompactText=$true
$settingsWindow=[Activator]::CreateInstance($assembly.GetType('ARV.LayerFlag.SettingsWindow'),[object[]]@($parameters,$materials,$settings))
if($settingsWindow.FindName('CompactTextBox').IsChecked -ne $true){throw 'Saved compact option lost'}
$settingsWindow.FindName('CompactTextBox').IsChecked=$false
if($settingsWindow.FindName('CompactTextBox').IsChecked -ne $false){throw 'Normal option cannot be selected'}
$settingsWindow.FindName('CompactTextBox').IsChecked=$true
if($settingsWindow.FindName('ParameterBox').SelectedValue -cne 'id:-1'){throw 'Saved material parameter selection lost'}
if($settingsWindow.FindName('MaterialsGrid').IsReadOnly){throw 'Exclusions grid must allow editing'}
$settingsWindow.FindName('SearchBox').Text='Бетон'
$view=[Windows.Data.CollectionViewSource]::GetDefaultView($materials)
if(@($view).Count -ne 1 -or -not $materials[2].Excluded){throw 'Search must filter without dropping hidden exclusions'}
$settingsWindow.FindName('SearchBox').Text=''
if(@($view).Count -ne 4 -or -not $materials[2].Excluded){throw 'Search clearing must retain checkboxes'}
$out=Join-Path $RepositoryRoot 'artifacts\layer-flag-ui'
New-Item -ItemType Directory -Path $out -Force | Out-Null
function Render($window,$name,$width,$height,$dpi){
 $content=$window.Content;$content.Background=$window.FindResource('Arv.Background')
 $content.Measure([Windows.Size]::new($width,$height));$content.Arrange([Windows.Rect]::new(0,0,$width,$height));$content.UpdateLayout()
 $content.Dispatcher.Invoke([Action]{},[Windows.Threading.DispatcherPriority]::ApplicationIdle)
 $bitmap=[Windows.Media.Imaging.RenderTargetBitmap]::new([int]($width*$dpi/96),[int]($height*$dpi/96),$dpi,$dpi,[Windows.Media.PixelFormats]::Pbgra32)
 $bitmap.Render($content);$encoder=[Windows.Media.Imaging.PngBitmapEncoder]::new();$encoder.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($bitmap))
 $path=Join-Path $out ($name+'-'+$dpi+'.png');$stream=[IO.File]::Create($path)
 try{$encoder.Save($stream)}finally{$stream.Dispose()}
 foreach($button in @(Find-Buttons $content)) {if(-not [string]::IsNullOrWhiteSpace([string]$button.Content) -and $button.ActualHeight -lt 28){throw ("Clipped action button: "+$button.Content+" "+$button.ActualHeight+"; render "+$name)}}
}
function Find-Buttons($node){
 if($node -is [Windows.Controls.Button]){Write-Output $node}
 for($i=0;$i -lt [Windows.Media.VisualTreeHelper]::GetChildrenCount($node);$i++){Find-Buttons ([Windows.Media.VisualTreeHelper]::GetChild($node,$i))}
}
foreach($dpi in @(96,120,144,192)){Render $settingsWindow 'settings' 660 530 $dpi}
Render $settingsWindow 'settings-compact' 660 440 96
function Find-Checkboxes($node){
 if($node -is [Windows.Controls.CheckBox]){Write-Output $node}
 for($i=0;$i -lt [Windows.Media.VisualTreeHelper]::GetChildrenCount($node);$i++){Find-Checkboxes ([Windows.Media.VisualTreeHelper]::GetChild($node,$i))}
}
if($settingsWindow.ResizeMode -ne 'NoResize'){throw 'Settings must not resize'}
Render $settingsWindow 'settings-scrolled' 660 530 96
$checkbox=@(Find-Checkboxes $settingsWindow.Content | Where-Object {$_.DataContext.Key -ceq 'Утеплитель'})[0]
if(-not $checkbox){throw 'Missing bound exclusion checkbox'}
$checkbox.IsChecked=$false
if($materials[2].Excluded){throw 'Checkbox did not update material exclusion'}
$checkbox.IsChecked=$true
if(-not $materials[2].Excluded){throw 'Checkbox cannot restore material exclusion'}

Render $settingsWindow 'settings' 660 530 96
$save=$settingsWindow.GetType().GetMethod('SaveClick',[Reflection.BindingFlags]'Instance,NonPublic')
try { $null=$save.Invoke($settingsWindow,[object[]]@($settingsWindow.FindName('OkButton'),[Windows.RoutedEventArgs]::new())) }
catch {
    # Standalone render does not show a modal window, so only this final DialogResult error is expected.
    $cause=$_.Exception.GetBaseException()
    if(-not ($cause -is [InvalidOperationException]) -or $cause.Message -notlike '*DialogResult*' -or $null -eq $settingsWindow.Settings){throw}
}
if(-not $settingsWindow.Settings.CompactText -or $settingsWindow.Settings.ParameterKey -cne 'id:-1'){throw 'Saved settings must include compact option and material parameter'}
$settingsWindow.Close()
'PASS: settings UI normal/compact persistence, parameter/search/exclusions; 5 layout variants at 100/125/150/200 percent and compact size. Revit not launched.'
