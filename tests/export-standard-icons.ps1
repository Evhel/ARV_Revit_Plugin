param([string]$RepositoryRoot=(Split-Path $PSScriptRoot -Parent))
# Only replace owner-requested symbols and type. Keep the original 1.17.0 main drawings.
$ErrorActionPreference='Stop'
Add-Type -AssemblyName PresentationCore,WindowsBase,System.Drawing
$inv=[Globalization.CultureInfo]::InvariantCulture
$root=Join-Path $RepositoryRoot 'src/ARV_Ribbon/Images'
$originals=Join-Path $RepositoryRoot 'assets/icon-originals-1.17.0'
$symbols=Join-Path $RepositoryRoot 'assets/icon-standard-20261026'
$ownerIcons=Join-Path $RepositoryRoot 'assets/owner-icons-20261027'
foreach($file in Get-ChildItem -LiteralPath $originals -File){if($file.Extension -in '.png','.svg'){[IO.File]::Copy($file.FullName,(Join-Path $root $file.Name),$true)}}
# Owner-supplied PNGs are authoritative and must survive regeneration unchanged.
foreach($file in Get-ChildItem -LiteralPath $ownerIcons -File){if($file.Extension -in '.png','.svg'){[IO.File]::Copy($file.FullName,(Join-Path $root $file.Name),$true)}}
function Symbol([string]$name,[int]$x=0,[int]$y=0){
 $path=Join-Path $symbols ($name+'.svg')
 if(Test-Path -LiteralPath $path){
  [xml]$xml=[IO.File]::ReadAllText($path)
  $inner=($xml.DocumentElement.ChildNodes|Where-Object LocalName -ne 'title'|ForEach-Object OuterXml)-join ''
  $script:parts.Add('<g data-approved-symbol="'+$name+'" transform="translate('+$x+' '+$y+')">'+$inner+'</g>')
 }else{
  $bitmap=[Drawing.Bitmap]::new((Join-Path $symbols ($name+'.png')))
  try{for($j=0;$j -lt 7;$j++){for($i=0;$i -lt 7;$i++){$c=$bitmap.GetPixel($i,$j);if($c.A){$hex='#{0:X2}{1:X2}{2:X2}' -f $c.R,$c.G,$c.B;$opacity=($c.A/255.0).ToString('0.########',$inv);$script:parts.Add('<path data-approved-symbol="CreationStar" d="M'+($i+$x)+' '+($j+$y)+'h1v1h-1Z" fill="'+$hex+'" fill-opacity="'+$opacity+'" stroke="none"/>')}}}}finally{$bitmap.Dispose()}
 }
}
function Letter([string]$text,[double]$size,[double]$x,[double]$baseline) {
 $face=[Windows.Media.Typeface]::new([Windows.Media.FontFamily]::new('Segoe UI'),[Windows.FontStyles]::Normal,[Windows.FontWeights]::SemiBold,[Windows.FontStretches]::Normal)
 $formatted=[Windows.Media.FormattedText]::new($text,$inv,[Windows.FlowDirection]::LeftToRight,$face,$size,[Windows.Media.Brushes]::Black,1.0)
 $geometry=$formatted.BuildGeometry([Windows.Point]::new($x,$baseline-$formatted.Baseline))
 $data=$geometry.GetOutlinedPathGeometry().ToString($inv) -replace '^F[01]',''
 $script:parts.Add('<path data-approved-font="Segoe UI Semibold" data-text="'+$text+'" d="'+$data+'" fill="#57007F" stroke="none"/>')
}
$starNames=@('CeilingFinish','CopyView','CurtainViews','DoorsViews','ElementViews','FloorFinish','LayerFlag','MasonryDimensions','NewSheet','Plinth','RoomElevations','WallFinish','Worksets')
$fontNames=@('Category','SubCategory','HideKat','HideSubK','ShowCategory','ShowSubCategory','Worksets','ViewNumber')
$badgeNames=@('AnalyticalOn','AnalyticalOff','RebarRelease','RebarReset','LayerFlagSettings')
$lampNames=@('HideKat','ShowCategory','HideSubK','ShowSubCategory','SignaturesShow','SignaturesHide')
$redrawnNames=@('ParameterBrush')
$changed=@($starNames+$fontNames+$badgeNames+$lampNames+$redrawnNames|Sort-Object -Unique)
foreach($name in $changed){
 if(Test-Path -LiteralPath (Join-Path $ownerIcons ($name+'.png'))){continue}
 $script:parts=[Collections.Generic.List[string]]::new()
 $mainSource=Join-Path $originals ($name+'.svg')
 $mainLabel='1.17.0'
 if($name -in @('AnalyticalOn','AnalyticalOff')){$mainSource=Join-Path $ownerIcons 'Analytical.svg';$mainLabel='owner-20261027'}
 [xml]$xml=[IO.File]::ReadAllText($mainSource)
 $nodes=@($xml.DocumentElement.ChildNodes|Where-Object {$_.NodeType -eq [Xml.XmlNodeType]::Element})
 $main=@($nodes|Where-Object {$_.GetAttribute('id') -notlike 'ref-CreationStar-*'})
 if($name -in @('RebarRelease','RebarReset')){$main=@($main|Select-Object -First 3)}
 if($name -eq 'LayerFlagSettings'){$main=@($main|Select-Object -First 2)}
 if($name -eq 'ParameterBrush'){
  $main=@()
  $script:parts.Add('<path d="M12.7 18.4 L26.2 3.3 C27.4 1.8 30 3.6 28.7 5.1 L15.4 20.8 Z" fill="#FFFFFF" stroke="#57007F" stroke-width="1" stroke-linejoin="round" stroke-linecap="round"/>')
  $script:parts.Add('<path d="M11.2 20.5 C7.3 19.4 6.3 22.7 6.3 25.2 C6.3 27 4.4 28.2 3.2 28.9 C6.5 29.4 9.8 29 11.4 26.7 C12.6 25.1 12.9 23.1 13.5 22.6 Z" fill="#FFFFFF" stroke="#57007F" stroke-width="1" stroke-linejoin="round"/>')
  $script:parts.Add('<path d="M12.2 18.5 L15.5 21.6 L13.9 23.2 L10.7 20.1 Z" fill="#C0ABD6" stroke="#57007F" stroke-width="1" stroke-linejoin="round"/>')
 }

 if($name -in @('SignaturesShow','SignaturesHide')){$main=@($main|Select-Object -First 1)}
 if($name -in $fontNames){
  switch($name){
   'Category' {$main=@();Letter 'К' 24 7 26}
   'SubCategory' {$main=@();Letter 'пК' 21 2 25}
   'HideKat' {$main=@();Letter 'К' 24 2 26;Symbol 'LampSmallOff'}
   'ShowCategory' {$main=@();Letter 'К' 24 2 26;Symbol 'LampSmallOn'}
   'HideSubK' {$main=@();Letter 'пК' 21 0 26;Symbol 'LampSmallOff'}
   'ShowSubCategory' {$main=@();Letter 'пК' 21 0 26;Symbol 'LampSmallOn'}
   'Worksets' {
    # Original sheet outline remains intact. Remove only the raster glyph pixels inside it.
    foreach($node in $main){
     $node.SetAttribute('d',[regex]::Replace($node.d,'M(\d+) (\d+) h1 v1 h-1 Z\s*',{
      param($m)
      $px=[int]$m.Groups[1].Value;$py=[int]$m.Groups[2].Value
      if($px -ge 7 -and $px -le 21 -and $py -ge 9 -and $py -le 19){return ''};return $m.Value
     }))
    }
   }
   'ViewNumber' {
    foreach($node in $main){
     $node.SetAttribute('d',[regex]::Replace($node.d,'M(\d+) (\d+)h1v1h-1Z\s*',{
      param($m)
      $px=[int]$m.Groups[1].Value;$py=[int]$m.Groups[2].Value
      if($px -ge 7 -and $px -le 20 -and $py -ge 7 -and $py -le 13){return ''};return $m.Value
     }))
    }
   }
  }
 }
 if($main.Count){$script:parts.Add('<g data-original-layer="'+$mainLabel+'">'+(($main|Where-Object {$_.d}|ForEach-Object OuterXml)-join '')+'</g>')}
 if($name -eq 'Worksets'){$script:parts.Add('<path data-letter-background="opaque" d="M4 8 H25 V23 H4 Z" fill="#FFFFFF" stroke="none"/>');Letter 'РН' 18 2 22}
 if($name -eq 'ViewNumber'){Letter '1–1' 12 6 16}
 switch($name){
  'AnalyticalOn' {Symbol 'CheckSmall'}
  'AnalyticalOff' {Symbol 'CrossSmall'}
  'RebarRelease' {Symbol 'LockOpenYellow12'}
  'RebarReset' {Symbol 'LockClosedBlue12'}
  'LayerFlagSettings' {Symbol 'GearSmall'}
  'SignaturesShow' {Symbol 'LampSmallOn'}
  'SignaturesHide' {Symbol 'LampSmallOff'}
 }
 if($name -in $starNames){Symbol 'CreationStar' 2 2}
 $path=Join-Path $root ($name+'.svg')
 [IO.File]::WriteAllText($path,('<svg xmlns="http://www.w3.org/2000/svg" width="32" height="32" viewBox="0 0 32 32">'+[Environment]::NewLine+($script:parts -join [Environment]::NewLine)+[Environment]::NewLine+'</svg>'),[Text.UTF8Encoding]::new($false))
 & (Join-Path $RepositoryRoot 'docs/design/export-path-icon.ps1') -SvgPath $path -ApprovedSymbolDirectory $symbols|Out-Null
}
'Updated requested symbol/font compositions; owner PNGs copied unchanged with priority over historical artwork.'

# New commands have their own editable drawings and no creation badge.
foreach($name in @('FloorSchedule','FinishCheck')){& (Join-Path $RepositoryRoot 'docs/design/export-path-icon.ps1') -SvgPath (Join-Path $root ($name+'.svg'))|Out-Null}
