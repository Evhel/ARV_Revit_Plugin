param([string]$RepositoryRoot=(Split-Path $PSScriptRoot -Parent))
$ErrorActionPreference='Stop'
$out=Join-Path $RepositoryRoot 'artifacts/revit-version-tests';New-Item -ItemType Directory -Force $out|Out-Null
$support=[IO.File]::ReadAllText((Join-Path $RepositoryRoot 'src/Common/RevitSupport.cs'))
$start=$support.IndexOf('internal static class ElementIds');$open=$support.IndexOf('{',$start);$end=$open+1;$depth=1
while($depth){if($support[$end] -eq '{'){$depth++}elseif($support[$end] -eq '}'){$depth--};$end++}
$helper=Join-Path $out 'ActualElementIds.cs'
[IO.File]::WriteAllText($helper,'using Autodesk.Revit.DB;namespace ARV.Common {'+$support.Substring($start,$end-$start)+'}',[Text.UTF8Encoding]::new($false))
$locator=Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio/Installer/vswhere.exe';$msbuild=& $locator -latest -products '*' -find 'MSBuild\**\Bin\MSBuild.exe'|Select-Object -First 1;$csc=Join-Path (Split-Path $msbuild -Parent) 'Roslyn/csc.exe'
$sources=@('tests/RevitVersionTests.cs','src/ElementViews/ElementViewMath.cs','src/ElementViews/Models.cs','src/ElementViews/ScheduleModels.cs','src/ElementViews/SettingsFile.cs','src/Productivity/ToolMath.cs','src/Productivity/TemplateBatchSettings.cs','src/AreaReinforcementHosts/HostMatchingMath.cs')|ForEach-Object{Join-Path $RepositoryRoot $_}
foreach($year in '2022','2024'){
 $runner=Join-Path $out ("Revit$year.exe");$defines=if($year -eq '2024'){'/define:REVIT2024'}else{'/define:REVIT2022'}
 & $csc /nologo /target:exe /langversion:7.3 /r:System.Core.dll /r:System.Runtime.Serialization.dll $defines "/out:$runner" $helper $sources
 if($LASTEXITCODE -ne 0){throw "ID tests compile failed for $year"}
 & $runner (Join-Path $out ("settings-$year.json"));if($LASTEXITCODE -ne 0){throw "ID tests failed for $year"}
}
