param([string]$RepositoryRoot=(Split-Path $PSScriptRoot -Parent))
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Drawing
$out=Join-Path $RepositoryRoot 'artifacts\icons-style-v2';New-Item -ItemType Directory -Path $out -Force|Out-Null
$names=[ordered]@{RebarConstraints='Зависимости арматуры';RebarHostColor='Проверка метки основы';Analytical='Аналитика';SelectionFilter='Фильтр выбора';Duplicates='Найти дубли';ParameterBrush='Кисточка параметров';ColorParameters='Цвета по параметрам';Signatures='Подписи';WallFinish='Отделка стен';CeilingFinish='Отделка потолков';FloorFinish='Отделка полов';Plinth='Плинтусы';RoomTagCorner='Марка в угол';RoomHeight='Высота помещений';MasonryDimensions='Кладочные размеры';RoomElevations='Развёртка помещения';WindowsViews='Окна на лист';DoorsViews='Двери на лист';CurtainViews='Витражи на лист'}
$imageRoot=Join-Path $RepositoryRoot 'src\ARV_Ribbon\Images'
$canvas=[Drawing.Bitmap]::new(1200,1040);$g=[Drawing.Graphics]::FromImage($canvas);$g.Clear([Drawing.Color]::FromArgb(247,246,249))
$g.InterpolationMode=[Drawing.Drawing2D.InterpolationMode]::NearestNeighbor;$g.PixelOffsetMode=[Drawing.Drawing2D.PixelOffsetMode]::Half
$font=[Drawing.Font]::new('Segoe UI',11);$small=[Drawing.Font]::new('Segoe UI',9);$heading=[Drawing.Font]::new('Segoe UI',17,[Drawing.FontStyle]::Bold)
$g.DrawString('ARV — исходные иконки и новый набор',$heading,[Drawing.Brushes]::Black,20,14)
$g.DrawString('В каждом блоке: 32×32 на трёх фонах и увеличение ×3 без сглаживания.',$font,[Drawing.Brushes]::DimGray,20,50)
$originals=@('StartWall','FinishWall','NewSheet','CopyView','ViewsToSheets','HideKat')
$i=0;foreach($name in $originals){$x=20+$i*195;$im=[Drawing.Bitmap]::new((Join-Path $imageRoot ($name+'.png')));$g.DrawImage($im,$x,100,32,32);$g.DrawImage($im,$x+55,88,64,64);$g.DrawString($name,$small,[Drawing.Brushes]::DimGray,$x,160);$im.Dispose();$i++}
$g.DrawLine([Drawing.Pens]::LightGray,20,194,1180,194)
$i=0;$metadata=@()
foreach($name in $names.Keys){
 $x=($i%4)*300+12;$y=[Math]::Floor($i/4)*164+212;$im=[Drawing.Bitmap]::new((Join-Path $imageRoot ($name+'.png')))
 if($im.Width -ne 32 -or $im.Height -ne 32){throw ('Wrong size: '+$name)}
 $backgrounds=@([Drawing.Color]::White,[Drawing.Color]::FromArgb(230,230,230),[Drawing.Color]::FromArgb(48,48,48))
 for($b=0;$b -lt 3;$b++){$brush=[Drawing.SolidBrush]::new($backgrounds[$b]);$g.FillRectangle($brush,$x+$b*44,$y+24,40,40);$g.DrawImage($im,$x+$b*44+4,$y+28,32,32);$brush.Dispose()}
 $g.DrawImage($im,$x+176,$y,96,96);$g.DrawString($names[$name],$font,[Drawing.Brushes]::Black,$x,$y+104)
 $g.DrawString($name,$small,[Drawing.Brushes]::DimGray,$x,$y+128)
 $transparent=0;$opaque=0;for($py=0;$py -lt 32;$py++){for($px=0;$px -lt 32;$px++){$c=$im.GetPixel($px,$py);if($c.A -eq 0){$transparent++};if($c.A -eq 255){$opaque++}}}
 if($transparent -lt 10 -or $opaque -lt 30){throw ('Invalid transparency/empty artwork: '+$name)}
 [xml]$svg=Get-Content -LiteralPath (Join-Path $imageRoot ($name+'.svg')) -Raw -Encoding UTF8
 if($svg.DocumentElement.viewBox -ne '0 0 32 32' -or $svg.SelectNodes('//*[local-name()="image" or local-name()="text"]').Count -gt 0){throw ('SVG must be editable self-contained paths: '+$name)}
 $metadata+=[pscustomobject]@{Name=$name;Size='32x32';TransparentPixels=$transparent;OpaquePixels=$opaque;PNG_SHA256=(Get-FileHash -LiteralPath (Join-Path $imageRoot ($name+'.png'))).Hash;SVG_SHA256=(Get-FileHash -LiteralPath (Join-Path $imageRoot ($name+'.svg'))).Hash}
 $im.Dispose();$i++
}
$canvas.Save((Join-Path $out 'ARV_NEW_ICONS_V2.png'),[Drawing.Imaging.ImageFormat]::Png)
$canvas.Save((Join-Path $RepositoryRoot 'docs\design\PRODUCTIVITY_ICONS_V2.png'),[Drawing.Imaging.ImageFormat]::Png)
$g.Dispose();$canvas.Dispose();$font.Dispose();$small.Dispose();$heading.Dispose()
$metadata|ConvertTo-Json|Set-Content -LiteralPath (Join-Path $out 'icon-verification.json') -Encoding UTF8
'PASS: 19 PNG/SVG pairs; size, alpha, self-contained vectors; comparison on three backgrounds.'
