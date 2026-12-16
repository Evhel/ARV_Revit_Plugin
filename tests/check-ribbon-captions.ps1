param([string]$RepositoryRoot=(Split-Path $PSScriptRoot -Parent))
$ErrorActionPreference='Stop'
Add-Type -AssemblyName PresentationFramework,PresentationCore,WindowsBase
[void][Reflection.Assembly]::LoadFrom('C:/Program Files/Autodesk/Revit 2022/AdWindows.dll')
Add-Type -Path (Join-Path $RepositoryRoot 'src/ARV_Ribbon/RibbonCaption.cs') -ReferencedAssemblies PresentationCore,WindowsBase
$helper=[AppDomain]::CurrentDomain.GetAssemblies() | ForEach-Object {$_.GetType('ARV_Ribbon.RibbonCaption')} | Where-Object {$_} | Select-Object -First 1
$apply=$helper.GetMethod('Apply',[Reflection.BindingFlags]'Static,NonPublic')
$labels=@('Отделка потолков','Отделка стен','Отделка полов','Плинтусы','Проверка отделки','ВО_Черновая отделка','ВО_Чистовая отделка','ВО_Полы','Изменение отделки')
foreach($label in $labels){
    $button=New-Object Autodesk.Windows.RibbonButton
    $button.ShowText=$false
    $button.ResizeStyle=[Autodesk.Windows.RibbonItemResizeStyles]::HideText
    $button.Size=[Autodesk.Windows.RibbonItemSize]::Large
    $apply.Invoke($null,[object[]]@($button.PSObject.BaseObject,$label)) | Out-Null
    if(-not $button.ShowText -or $button.Text -ne $label -or $button.ResizeStyle -ne [Autodesk.Windows.RibbonItemResizeStyles]::NoResize -or $button.Size -ne [Autodesk.Windows.RibbonItemSize]::Standard){throw ('Caption can be hidden: '+$label)}
}
$rejected=$false;try{$apply.Invoke($null,[object[]]@($null,'test'))}catch{$rejected=$true};if(-not $rejected){throw 'Missing native button silently accepted.'}
$iconMethod=$helper.GetMethod('ApplyIcon',[Reflection.BindingFlags]'Static,NonPublic')
$icon=[Windows.Media.Imaging.BitmapImage]::new();$icon.BeginInit();$icon.DecodePixelWidth=16;$icon.CacheOption='OnLoad';$icon.UriSource=[Uri](Join-Path $RepositoryRoot 'src/ARV_Ribbon/Images/FinishCheck.png');$icon.EndInit();$icon.Freeze()
$split=New-Object Autodesk.Windows.RibbonSplitButton
$split.IsSynchronizedWithCurrentItem=$true
$split.ImageBinding=[Windows.Data.Binding]::new('Image');$split.LargeImageBinding=[Windows.Data.Binding]::new('LargeImage')
$iconMethod.Invoke($null,[object[]]@($split.PSObject.BaseObject,$icon)) | Out-Null
if($split.IsSynchronizedWithCurrentItem -or -not [object]::ReferenceEquals($split.Image,$icon) -or -not [object]::ReferenceEquals($split.LargeImage,$icon)){throw 'Native split button did not retain the command icon'}
$reset=New-Object Autodesk.Windows.RibbonButton
$reset.Image=[Windows.Media.Imaging.BitmapImage]::new([Uri](Join-Path $RepositoryRoot 'src/ARV_Ribbon/Images/ResetFinishCheck.png'));$reset.LargeImage=$reset.Image
$split.Items.Add($reset);$split.Current=$reset
if(-not [object]::ReferenceEquals($split.Image,$icon) -or -not [object]::ReferenceEquals($split.LargeImage,$icon)){throw 'Selecting reset replaced the parent icon'}
if($split.Image.PixelWidth -ne 16 -or $split.Image.PixelHeight -ne 16){throw 'Compact parent must use 16px artwork, not a clipped 32px image'}
$source=[IO.File]::ReadAllText((Join-Path $RepositoryRoot 'src/ARV_Ribbon/Class1.cs'))
if($source -notmatch 'var checkRibbonImage=checkData.Image' -or $source -notmatch 'errors,checkRibbonImage' -or $source -match 'checkButton.Image=checkMenuImage'){throw 'Ribbon parent must receive the compact image independently of the large menu image'}
if($source -notmatch 'checkMenuItem.Image=checkRibbonImage' -or $source -notmatch 'checkMenuItem.LargeImage=checkMenuImage' -or $source -match 'checkMenuItem.Image=checkMenuImage'){throw 'Revit displays the first child: its small image must be 16px independently of its large menu image'}
'PASS: actual AdWindows split button retains FinishCheck at both sizes after changing current menu item.'
'PASS: nine actual AdWindows captions retain captions and disable HideText resizing; missing native item fails explicitly. No Revit execution.'
