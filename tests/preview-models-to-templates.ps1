param([string]$RepositoryRoot = (Split-Path $PSScriptRoot -Parent))
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationFramework,PresentationCore,WindowsBase,System.Drawing
[AppDomain]::CurrentDomain.add_AssemblyResolve({
    param($sender,$eventArgs)
    $name=([Reflection.AssemblyName]::new($eventArgs.Name)).Name
    $file=Join-Path 'C:\Program Files\Autodesk\Revit 2022' ($name+'.dll')
    if(Test-Path -LiteralPath $file){return [Reflection.Assembly]::LoadFrom($file)}
    return $null
})
$out=Join-Path $RepositoryRoot 'artifacts\models-to-templates'
New-Item -ItemType Directory -Path $out -Force | Out-Null
$assembly=[Reflection.Assembly]::LoadFrom((Join-Path $RepositoryRoot 'src\Productivity\bin\Release\Arv.Productivity.dll'))
$window=[Activator]::CreateInstance($assembly.GetType('ARV.Productivity.ModelsToTemplatesWindow',$true))
if(-not $window.FindName('RunButton').IsDefault -or -not $window.FindName('CancelButton').IsCancel){throw 'Enter/Escape mappings missing.'}
$window.FindName('ModelsGrid').ItemsSource=@(
    [pscustomobject]@{SourceName='AR_Model.rvt';SourcePath='D:\Models\AR_Model.rvt';TemplateName='AR_Template'},
    [pscustomobject]@{SourceName='KR_Model.rvt';SourcePath='D:\Models\KR_Model.rvt';TemplateName='KR_Template'},
    [pscustomobject]@{SourceName='MEP_Model.rvt';SourcePath='D:\Models\MEP_Model.rvt';TemplateName='MEP_Template'}
)
$window.FindName('CountText').Text='RVT: 3'
$window.FindName('FolderTextBox').Text='D:\Templates\ARV'
$window.FindName('RunButton').IsEnabled=$true
foreach($dpi in @(96,144)){
    $content=$window.Content
    $content.Background=$window.FindResource('Arv.Background')
    $size=[Windows.Size]::new(764,512)
    $content.Measure($size);$content.Arrange([Windows.Rect]::new(0,0,$size.Width,$size.Height));$content.UpdateLayout()
    $content.Dispatcher.Invoke([Action]{},[Windows.Threading.DispatcherPriority]::ApplicationIdle)
    $content.UpdateLayout()
    $bitmap=[Windows.Media.Imaging.RenderTargetBitmap]::new([int]($size.Width*$dpi/96),[int]($size.Height*$dpi/96),$dpi,$dpi,[Windows.Media.PixelFormats]::Pbgra32)
    $bitmap.Render($content)
    $encoder=[Windows.Media.Imaging.PngBitmapEncoder]::new();$encoder.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($bitmap))
    $stream=[IO.File]::Create((Join-Path $out ('window-'+$dpi+'.png')))
    try{$encoder.Save($stream)}finally{$stream.Dispose()}
}
$window.Close()
$icon=[Drawing.Bitmap]::new((Join-Path $RepositoryRoot 'src\ARV_Ribbon\Images\ModelsToTemplates.png'))
if($icon.Width -ne 32 -or $icon.Height -ne 32 -or $icon.GetPixel(31,0).A -ne 0){throw 'Icon dimensions/transparency mismatch.'}
$star=[Drawing.Bitmap]::new((Join-Path $RepositoryRoot 'assets\icon-standard-20261026\CreationStar.png'))
for($y=0;$y -lt 7;$y++){for($x=0;$x -lt 7;$x++){if($icon.GetPixel($x+2,$y+2).ToArgb() -ne $star.GetPixel($x,$y).ToArgb()){throw 'Approved creation star pixels mismatch.'}}}
$star.Dispose()
$sheet=[Drawing.Bitmap]::new(480,190);$g=[Drawing.Graphics]::FromImage($sheet);$g.Clear([Drawing.Color]::White)
$g.InterpolationMode=[Drawing.Drawing2D.InterpolationMode]::NearestNeighbor;$g.PixelOffsetMode=[Drawing.Drawing2D.PixelOffsetMode]::Half
$font=[Drawing.Font]::new('Segoe UI',10)
$names=@('ModelsToTemplates','Worksets','NewSheet')
for($i=0;$i -lt 3;$i++){
    $im=[Drawing.Bitmap]::new((Join-Path $RepositoryRoot ('src\ARV_Ribbon\Images\'+$names[$i]+'.png')))
    for($b=0;$b -lt 3;$b++){
        $brush=[Drawing.SolidBrush]::new(@([Drawing.Color]::White,[Drawing.Color]::FromArgb(230,230,230),[Drawing.Color]::FromArgb(48,48,48))[$b])
        $g.FillRectangle($brush,10+$b*42,8+$i*60,38,38);$g.DrawImage($im,13+$b*42,11+$i*60,32,32);$brush.Dispose()
    }
    $g.DrawImage($im,145,8+$i*60,48,48);$g.DrawString($names[$i],$font,[Drawing.Brushes]::Black,210,18+$i*60);$im.Dispose()
}
$sheet.Save((Join-Path $out 'icons.png'),[Drawing.Imaging.ImageFormat]::Png)
$g.Dispose();$sheet.Dispose();$font.Dispose();$icon.Dispose()
'PASS: actual WPF window rendered at 96/144 DPI; 32px transparent icon and exact approved star checked. No Revit session used.'
