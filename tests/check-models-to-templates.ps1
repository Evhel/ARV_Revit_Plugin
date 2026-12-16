param([string]$RepositoryRoot = (Split-Path $PSScriptRoot -Parent))
$ErrorActionPreference = 'Stop'
$out = Join-Path $RepositoryRoot 'artifacts\models-to-templates'
New-Item -ItemType Directory -Path $out -Force | Out-Null
$locator = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
$csc = & $locator -latest -products '*' -find 'MSBuild\**\Bin\Roslyn\csc.exe' | Select-Object -First 1
if (-not $csc) { throw 'Visual Studio C# compiler not found.' }
& $csc /nologo /target:exe /r:System.Runtime.Serialization.dll /r:System.Core.dll ("/out:" + (Join-Path $out 'TemplateBatchSettingsTests.exe')) (Join-Path $RepositoryRoot 'tests\TemplateBatchSettingsTests.cs') (Join-Path $RepositoryRoot 'src\Productivity\TemplateBatchSettings.cs')
if ($LASTEXITCODE -ne 0) { throw 'Settings test build failed.' }
& (Join-Path $out 'TemplateBatchSettingsTests.exe')
if ($LASTEXITCODE -ne 0) { throw 'Settings tests failed.' }
$code = [IO.File]::ReadAllText((Join-Path $RepositoryRoot 'src\Productivity\ModelsToTemplatesCommand.cs'))
if ($code -match '00_BIM|DetachAndPreserveWorksets|\.Save\(') { throw 'Outdated workset logic or saving source document.' }
if ($code -notmatch 'File.Copy\(source, copy, false\)' -or $code -notmatch 'doc = app.OpenDocumentFile\(modelPath, options\)') { throw 'Missing copy isolation.' }
if ($code -notmatch 'OST_GenericModel\)\.WhereElementIsNotElementType\(' -or $code -notmatch 'DetachAndDiscardWorksets') { throw 'Conversion scope mismatch.' }
if ($code -notmatch 'doc.SaveAs\(result, save\)' -or $code -notmatch 'File.Replace\(result, destination, null\)') { throw 'Staged template replacement missing.' }
'PASS: source isolation and updated conversion scope checked statically. Revit deletion/detach/RTE behavior requires manual verification.'
