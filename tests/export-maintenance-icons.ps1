param([string]$RepositoryRoot=(Split-Path $PSScriptRoot -Parent))
$ErrorActionPreference='Stop'
Add-Type -AssemblyName PresentationCore,WindowsBase
$inv=[Globalization.CultureInfo]::InvariantCulture
$icons=Join-Path $RepositoryRoot 'src/ARV_Ribbon/Images'
$symbols=Join-Path $RepositoryRoot 'assets/icon-standard-20261026'
$export=Join-Path $RepositoryRoot 'docs/design/export-path-icon.ps1'
function Write-Icon($name,$parts){
 $svg='<svg xmlns="http://www.w3.org/2000/svg" width="32" height="32" viewBox="0 0 32 32">'+$parts+'</svg>'
 $path=Join-Path $icons ($name+'.svg');[IO.File]::WriteAllText($path,$svg,[Text.UTF8Encoding]::new($false))
 & $export -SvgPath $path -ApprovedSymbolDirectory $symbols
}
# New refresh action requested by the owner; two blue circular arrows in the lower-right corner.
$refresh='<g data-action="refresh"><path d="M21.5 24 A4 4 0 0 1 28.5 22 M28.5 19.8 V22.5 H26.2 M28.5 26 A4 4 0 0 1 21.5 28 M21.5 30.2 V27.5 H23.8" fill="none" stroke="#2878C8" stroke-width="1.5" stroke-linecap="round" stroke-linejoin="round"/></g>'
[xml]$base=[IO.File]::ReadAllText((Join-Path $icons 'FinishCheck.svg'))
[xml]$cross=[IO.File]::ReadAllText((Join-Path $symbols 'CrossSmall.svg'))
$main=($base.DocumentElement.ChildNodes|Where-Object LocalName -ne 'title'|ForEach-Object OuterXml)-join ''
$symbol=($cross.DocumentElement.ChildNodes|Where-Object LocalName -ne 'title'|ForEach-Object OuterXml)-join ''
Write-Icon 'ResetFinishCheck' ($main+'<g data-approved-symbol="CrossSmall" transform="translate(0 0)">'+$symbol+'</g>')
$face=[Windows.Media.Typeface]::new([Windows.Media.FontFamily]::new('Segoe UI'),[Windows.FontStyles]::Normal,[Windows.FontWeights]::SemiBold,[Windows.FontStretches]::Normal)
$formatted=[Windows.Media.FormattedText]::new('№',$inv,[Windows.FlowDirection]::LeftToRight,$face,26,[Windows.Media.Brushes]::Black,1.0)
$geometry=$formatted.BuildGeometry([Windows.Point]::new(0,0));$bounds=$geometry.Bounds
$geometry.Transform=[Windows.Media.TranslateTransform]::new(.5-$bounds.X,1.5-$bounds.Y)
$data=$geometry.GetOutlinedPathGeometry().ToString($inv) -replace '^F[01]',''
Write-Icon 'UpdateRoomNumbers' ('<path data-approved-font="Segoe UI Semibold" data-text="№" d="'+$data+'" fill="#57007F" stroke="none"/>'+$refresh)
[xml]$floor=[IO.File]::ReadAllText((Join-Path $icons 'FloorSchedule.svg'))
$plane=($floor.DocumentElement.ChildNodes|Where-Object LocalName -ne 'title'|ForEach-Object OuterXml)-join ''
Write-Icon 'UpdateFinishContours' ($plane+$refresh)
[xml]$walls=[IO.File]::ReadAllText((Join-Path $icons 'WallFinish.svg'))
$body=($walls.DocumentElement.ChildNodes|Where-Object {$_.LocalName -eq 'g' -and $_.HasAttribute('data-original-layer')}|ForEach-Object OuterXml)-join ''
$body=$body.Replace('V23.5 L16.5 29.5 Z" fill="#FFFFFF"','V23.5 L16.5 29.5 Z" fill="#AF70CD"')
$lens='<g data-action="search"><path d="M27.8 24.1 A3.7 3.7 0 1 1 20.4 24.1 A3.7 3.7 0 1 1 27.8 24.1 Z" fill="#FFFFFF" stroke="#57007F" stroke-width="1.5"/><path d="M26.7 26.7 L29.5 29.5" fill="none" stroke="#57007F" stroke-width="1.5" stroke-linecap="round"/></g>'
Write-Icon 'CheckFinishWalls' ($body+$lens)

Write-Icon 'FinishChanges' ('<g data-action="refresh"><path d="M5 13 A10.5 10.5 0 0 1 25.5 11 M25.5 4.5 V11.5 H19 M27 19 A10.5 10.5 0 0 1 6.5 21 M6.5 27.5 V20.5 H13" fill="none" stroke="#2878C8" stroke-width="1.5" stroke-linecap="round" stroke-linejoin="round"/></g>')
