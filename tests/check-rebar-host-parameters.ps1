param([string]$RepositoryRoot=(Split-Path $PSScriptRoot -Parent))
$ErrorActionPreference='Stop'
function Extract($source,$name){$start=$source.IndexOf($name);if($start -lt 0){throw $name};$i=$source.IndexOf('{',$start);$depth=1;$end=$i+1;while($depth){if($source[$end] -eq '{'){$depth++}elseif($source[$end] -eq '}'){$depth--};$end++};$source.Substring($start,$end-$start)}
$source=[IO.File]::ReadAllText((Join-Path $RepositoryRoot 'src/Productivity/ColorCommands.cs'))
$actual='using System;using System.Linq;using System.Collections.Generic;public class Probe{public Document Doc;'+(Extract $source 'private ElementId FindParameter')+(Extract $source 'private static Autodesk.Revit.DB.ElementFilter RebarRule').Replace('Autodesk.Revit.DB.ElementFilter','ElementFilter')+'public ElementId Find(string n,ICollection<ElementId> c)=>FindParameter(n,c);public static ElementFilter Rule(ElementId f,ElementId c,ElementId h,string m)=>RebarRule(f,c,h,m);}'
$out=Join-Path $RepositoryRoot 'artifacts/rebar-host-parameters';New-Item -ItemType Directory -Force $out|Out-Null
[IO.File]::WriteAllText((Join-Path $out 'ActualRules.cs'),$actual,[Text.UTF8Encoding]::new($true))
$locator=Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio/Installer/vswhere.exe'
$msbuild=& $locator -latest -products '*' -find 'MSBuild\**\Bin\MSBuild.exe'|Select-Object -First 1
$csc=Join-Path (Split-Path $msbuild -Parent) 'Roslyn/csc.exe'
& $csc /nologo /target:exe /langversion:7.3 ('/out:'+(Join-Path $out 'Checks.exe')) (Join-Path $out 'ActualRules.cs') (Join-Path $RepositoryRoot 'tests/RebarHostParameterTests.cs')
if($LASTEXITCODE -ne 0){throw 'Rebar host regression did not compile.'}
& (Join-Path $out 'Checks.exe');if($LASTEXITCODE -ne 0){throw 'Rebar host regression failed.'}
