param([string]$RepositoryRoot=(Split-Path $PSScriptRoot -Parent))
$ErrorActionPreference='Stop'
Add-Type -AssemblyName PresentationFramework,PresentationCore,WindowsBase
$out=Join-Path $RepositoryRoot 'artifacts/layer-material-tests/preview'
New-Item -ItemType Directory -Force $out | Out-Null
[AppDomain]::CurrentDomain.add_AssemblyResolve({param($sender,$eventArgs)
 $name=([Reflection.AssemblyName]::new($eventArgs.Name)).Name
 $file=Join-Path 'C:\Program Files\Autodesk\Revit 2022' ($name+'.dll')
 if(Test-Path -LiteralPath $file){return [Reflection.Assembly]::LoadFrom($file)}
 return $null
})
$assembly=[Reflection.Assembly]::LoadFrom((Join-Path $RepositoryRoot 'src/Productivity/bin/Release/Arv.Productivity.dll'))
$type=$assembly.GetType('ARV.Productivity.ToolWindow')
$pick=$assembly.GetType('ARV.Productivity.Pick')
$listType=[Collections.Generic.List[object]].GetGenericTypeDefinition().MakeGenericType($pick)
$flags=[Reflection.BindingFlags]'Instance,NonPublic'
function Call($window,$method,$values){return $type.GetMethod($method,$flags).Invoke($window,[object[]]$values)}
function Choice($window,$label,$value){
 $list=[Activator]::CreateInstance($listType)
 $list.Add([Activator]::CreateInstance($pick,[object[]]@([int]1,[string]$value)))
 return Call $window 'Choice' @($label,$list,1)
}
$w=[Activator]::CreateInstance($type,[object[]]@('Слой под ФП','Слой строится под выбранными элементами. Толщина измеряется перпендикулярно каждой нижней грани.'))
$w.Height=640
Call $w 'Note' @('Основа: Фундаментная плита (ID 12345)') | Out-Null
Call $w 'Text' @('Имя слоя','Бетон') | Out-Null
Call $w 'Text' @('Толщина по нормали, мм','100') | Out-Null
Choice $w 'Материал объем' 'Бетон В7,5' | Out-Null
Choice $w 'Материал краска' 'Площадь нижней поверхности' | Out-Null
Call $w 'Note' @('Краска наносится на всю нижнюю поверхность слоя. Имя: Подготовка_Слой_Имя слоя_Толщина.') | Out-Null
Choice $w 'Построение' 'Единое тело с сопряжением скосов' | Out-Null
Call $w 'Text' @('Допуск упрощения, мм','0.1') | Out-Null
Call $w 'Note' @('В едином теле скосы соединяются по пересечению смещённых плоскостей. Допуск ограничивает выравнивание почти плоских участков.') | Out-Null
$type.GetField('RunButton',$flags).GetValue($w).Content='Создать слой'
foreach($dpi in @(96,144,192)){
 $width=$w.Width-32; $height=$w.Height-48; $content=$w.Content
 $content.Background=$w.FindResource('Arv.Background')
 $content.Measure([Windows.Size]::new($width,$height))
 $content.Arrange([Windows.Rect]::new(0,0,$width,$height)); $content.UpdateLayout()
 $fields=$type.GetField('Fields',$flags).GetValue($w)
 $scroll=$type.GetField('BodyScroll',$flags).GetValue($w)
 if($fields.ActualHeight -gt $scroll.ViewportHeight+1){throw 'Layer settings are clipped.'}
 $bitmap=[Windows.Media.Imaging.RenderTargetBitmap]::new([int]($width*$dpi/96),[int]($height*$dpi/96),$dpi,$dpi,[Windows.Media.PixelFormats]::Pbgra32)
 $bitmap.Render($content)
 $encoder=[Windows.Media.Imaging.PngBitmapEncoder]::new()
 $encoder.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($bitmap))
 $stream=[IO.File]::Create((Join-Path $out ('layer-materials-'+$dpi+'.png')))
 try{$encoder.Save($stream)}finally{$stream.Dispose()}
}
'PASS: layer settings demo rendered at 96/144/192 DPI without clipping. Native Revit was not launched.'
