param([string]$RepositoryRoot=(Split-Path $PSScriptRoot -Parent))
$ErrorActionPreference='Stop'
$locator=Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
$msbuild=& $locator -latest -products '*' -find 'MSBuild\**\Bin\MSBuild.exe' | Select-Object -First 1
$csc=Join-Path (Split-Path $msbuild) 'Roslyn\csc.exe'
$out=Join-Path $RepositoryRoot 'artifacts\brush-review';New-Item -ItemType Directory -Path $out -Force | Out-Null
$source=[IO.File]::ReadAllText((Join-Path $RepositoryRoot 'src\Productivity\ModelTools.cs'))
# Extract the current production command, rather than maintaining a test-only copy.
$classStart=$source.IndexOf('public sealed class ParameterBrushCommand')
$start=$source.LastIndexOf('    [Transaction(TransactionMode.Manual)]',$classStart)
$end=$source.IndexOf('    internal static class GeometryKey',$classStart)
$command='using System;using System.Linq;using System.Collections.Generic;using Autodesk.Revit.Attributes;using Autodesk.Revit.DB;using Autodesk.Revit.UI;using Autodesk.Revit.UI.Selection;namespace ARV.Productivity{'+$source.Substring($start,$end-$start)+'}'
$extracted=Join-Path $out 'ParameterBrushCommand.current.cs';[IO.File]::WriteAllText($extracted,$command,[Text.UTF8Encoding]::new($true))
$runner=Join-Path $out 'BrushBehaviorTests.exe'
& $csc /nologo /target:exe /langversion:7.3 /r:System.Core.dll "/out:$runner" $extracted (Join-Path $RepositoryRoot 'src\Productivity\BrushDuplicateMarkWarnings.cs') (Join-Path $RepositoryRoot 'tests\BrushBehaviorTests.cs')
if($LASTEXITCODE -ne 0){throw 'Brush checks did not compile.'};& $runner;if($LASTEXITCODE -ne 0){throw 'Brush checks failed.'}
