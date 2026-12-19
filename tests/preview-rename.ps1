param([string]$RepositoryRoot=(Split-Path $PSScriptRoot -Parent))
$ErrorActionPreference='Stop'
Add-Type -AssemblyName PresentationFramework,PresentationCore,WindowsBase
[xml]$xml=Get-Content -LiteralPath (Join-Path $RepositoryRoot 'src/CopyViewsWithRename/RenameWindow.xaml') -Raw -Encoding UTF8
$xml.DocumentElement.RemoveAttribute('Class','http://schemas.microsoft.com/winfx/2006/xaml')
foreach($node in $xml.SelectNodes('//*')){
 foreach($eventName in 'TextChanged','SelectionChanged','Click'){$node.RemoveAttribute($eventName)}
 if($node.LocalName -eq 'ResourceDictionary' -and $node.HasAttribute('Source')){$node.SetAttribute('Source',(Join-Path $RepositoryRoot 'src/Common/ArvTheme.xaml'))}
 if($node.LocalName -eq 'Image'){$node.SetAttribute('Source',(Join-Path $RepositoryRoot 'src/ARV_Ribbon/Images/Rename.png'))}
}
$window=[Windows.Markup.XamlReader]::Parse($xml.OuterXml)
$window.FindName('ContextText').Text='Выбрано видов: 2, листов: 1. Пропущено других элементов и шаблонов: 0.'
$window.FindName('FindText').Text='АР_';$window.FindName('ReplaceText').Text='КР_'
$window.FindName('PrefixText').Text='П_';$window.FindName('SuffixText').Text='_Р'
$window.FindName('PreviewGrid').ItemsSource=@(
 [pscustomobject]@{Kind='Вид';Before='АР_План 1 этажа';After='П_КР_План 1 этажа_Р';Error=''},
 [pscustomobject]@{Kind='Вид';Before='АР_Разрез 1-1';After='П_КР_Разрез 1-1_Р';Error=''},
 [pscustomobject]@{Kind='Лист';Before='АР_Планы этажей';After='П_КР_Планы этажей_Р';Error=''}
)
$window.FindName('StatusText').Text='Будет переименовано: 3. При ошибке отменяется весь пакет.'
$content=$window.Content;$content.Background=$window.FindResource('Arv.Background')
$content.Measure([Windows.Size]::new(744,511));$content.Arrange([Windows.Rect]::new(0,0,744,511));$content.UpdateLayout();$content.Dispatcher.Invoke([Action]{},[Windows.Threading.DispatcherPriority]::ApplicationIdle);$content.UpdateLayout()
function Save-Png($visual,$width,$height,$file){
 $bitmap=[Windows.Media.Imaging.RenderTargetBitmap]::new($width,$height,96,96,[Windows.Media.PixelFormats]::Pbgra32);$bitmap.Render($visual)
 $encoder=[Windows.Media.Imaging.PngBitmapEncoder]::new();$encoder.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($bitmap))
 $stream=[IO.File]::Create($file);try{$encoder.Save($stream)}finally{$stream.Dispose()}
}
Save-Png $content 744 511 (Join-Path $RepositoryRoot 'artifacts/rename-window-preview.png')
$visual=[Windows.Media.DrawingVisual]::new();$dc=$visual.RenderOpen()
$colors=@('#FFFFFF','#E6E6E6','#303030');$icons=@('CopyView.png','Rename.png','NewSheet.png')
for($r=0;$r -lt 3;$r++){
 $brush=[Windows.Media.BrushConverter]::new().ConvertFromString($colors[$r]);$dc.DrawRectangle($brush,$null,[Windows.Rect]::new(0,($r*56),160,56))
 for($c=0;$c -lt 3;$c++){$img=[Windows.Media.Imaging.BitmapImage]::new([Uri](Join-Path $RepositoryRoot ('src/ARV_Ribbon/Images/'+$icons[$c])));if($img.PixelWidth -ne 32 -or $img.PixelHeight -ne 32){throw 'Wrong icon size'};$dc.DrawImage($img,[Windows.Rect]::new((8+$c*52),(12+$r*56),32,32))}
}
$dc.Close();Save-Png $visual 160 168 (Join-Path $RepositoryRoot 'artifacts/rename-icon-preview.png')
$window.Close()
'PASS: actual XAML rendered with sample data, icons at 100% on three backgrounds; no Revit execution'
