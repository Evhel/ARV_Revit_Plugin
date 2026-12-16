param(
 [string]$SvgPath=(Join-Path (Split-Path (Split-Path $PSScriptRoot -Parent) -Parent) 'src/ARV_Ribbon/Images/OriginToZero.svg'),
 [string]$PngPath,
 [string]$ApprovedSymbolDirectory
)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName PresentationCore,WindowsBase
if(-not $PngPath){$PngPath=[IO.Path]::ChangeExtension($SvgPath,'.png')}
[xml]$svg=Get-Content -LiteralPath $SvgPath -Raw -Encoding UTF8
if($svg.DocumentElement.viewBox -ne '0 0 32 32'){throw 'Expected 32px icon'}
$visual=[Windows.Media.DrawingVisual]::new();$drawing=$visual.RenderOpen()
function Draw-Node($node,[hashtable]$inherited){
 if($node.NodeType -ne [Xml.XmlNodeType]::Element -or $node.LocalName -eq 'title'){return}
 # Composite exact approved PNGs; SVG paths remain independently editable.
 if($ApprovedSymbolDirectory -and $node.LocalName -eq 'g' -and $node.HasAttribute('data-approved-symbol')){
  $symbol=$node.GetAttribute('data-approved-symbol')
  if($node.GetAttribute('transform') -notmatch '^translate\((-?\d+) (-?\d+)\)$'){throw 'Expected approved symbol translation'}
  $dx=[int]$matches[1];$dy=[int]$matches[2]
  $image=[Windows.Media.Imaging.BitmapImage]::new();$image.BeginInit();$image.CacheOption='OnLoad';$image.UriSource=[Uri]::new((Join-Path $ApprovedSymbolDirectory ($symbol+'.png')));$image.EndInit();$image.Freeze()
  $drawing.DrawImage($image,[Windows.Rect]::new($dx,$dy,32,32));return
 }
 $style=$inherited.Clone()
 foreach($key in @('fill','stroke','stroke-width','stroke-linecap','stroke-linejoin','fill-rule','fill-opacity')){if($node.HasAttribute($key)){$style[$key]=$node.GetAttribute($key)}}
 $transformed=$false
 if($node.HasAttribute('transform')){
  $group=[Windows.Media.TransformGroup]::new()
  $transformText=$node.GetAttribute('transform')
  $operations=[regex]::Matches($transformText,'(translate|scale|matrix)\(([^)]+)\)')
  if(-not $operations.Count -or ([regex]::Replace($transformText,'(translate|scale|matrix)\(([^)]+)\)','')).Trim()){throw 'Unsupported SVG transform'}
  foreach($operation in $operations){
   $values=@($operation.Groups[2].Value -split '[,\s]+'|Where-Object {$_}|ForEach-Object {[double]::Parse($_,[Globalization.CultureInfo]::InvariantCulture)})
   switch($operation.Groups[1].Value){
    'translate' {$dy=0;if($values.Count -gt 1){$dy=$values[1]};$transform=[Windows.Media.TranslateTransform]::new($values[0],$dy)}
    'scale' {$sy=$values[0];if($values.Count -gt 1){$sy=$values[1]};$transform=[Windows.Media.ScaleTransform]::new($values[0],$sy)}
    'matrix' {if($values.Count -ne 6){throw 'Expected six matrix values'};$transform=[Windows.Media.MatrixTransform]::new([Windows.Media.Matrix]::new($values[0],$values[1],$values[2],$values[3],$values[4],$values[5]))}
   }
   # SVG transform lists act on points from right to left.
   $group.Children.Insert(0,$transform)
  }
  $drawing.PushTransform($group);$transformed=$true
 }
 try {
  if($node.LocalName -eq 'g'){foreach($child in $node.ChildNodes){Draw-Node $child $style};return}
  if($node.LocalName -ne 'path'){throw ('Unsupported SVG element: '+$node.LocalName)}
  $fill=$null;$pen=$null
  if($style['fill'] -ne 'none'){$fill=[Windows.Media.BrushConverter]::new().ConvertFromInvariantString($style['fill']);$fill.Opacity=[double]::Parse($style['fill-opacity'],[Globalization.CultureInfo]::InvariantCulture)}
  if($style['stroke'] -ne 'none'){
   $pen=[Windows.Media.Pen]::new([Windows.Media.BrushConverter]::new().ConvertFromInvariantString($style['stroke']),[double]::Parse($style['stroke-width'],[Globalization.CultureInfo]::InvariantCulture))
   if($style['stroke-linecap'] -eq 'round'){$pen.StartLineCap='Round';$pen.EndLineCap='Round'}
   if($style['stroke-linejoin'] -eq 'round'){$pen.LineJoin='Round'}
  }
  $geometry=[Windows.Media.PathGeometry]::CreateFromGeometry([Windows.Media.Geometry]::Parse($node.d))
  if($style['fill-rule'] -eq 'evenodd'){$geometry.FillRule='EvenOdd'}else{$geometry.FillRule='Nonzero'}
  $drawing.DrawGeometry($fill,$pen,$geometry)
 }finally{if($transformed){$drawing.Pop()}}
}
$defaults=@{'fill'='#000000';'stroke'='none';'stroke-width'='1';'stroke-linecap'='butt';'stroke-linejoin'='miter';'fill-rule'='nonzero';'fill-opacity'='1'}
try{foreach($node in $svg.DocumentElement.ChildNodes){Draw-Node $node $defaults}}finally{$drawing.Close()}
$bitmap=[Windows.Media.Imaging.RenderTargetBitmap]::new(32,32,96,96,[Windows.Media.PixelFormats]::Pbgra32);$bitmap.Render($visual)
$encoder=[Windows.Media.Imaging.PngBitmapEncoder]::new();$encoder.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($bitmap));$stream=[IO.File]::Create($PngPath);try{$encoder.Save($stream)}finally{$stream.Dispose()}
'Exported SVG to PNG: '+$PngPath
