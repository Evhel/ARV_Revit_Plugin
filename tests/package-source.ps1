param([string]$RepositoryRoot=(Split-Path $PSScriptRoot -Parent),[string]$Version='1.35.17')
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.IO.Compression,System.IO.Compression.FileSystem
$root=[IO.Path]::GetFullPath($RepositoryRoot)
$zip=Join-Path $root ('dist\ARV_Revit_Plugin_Source_v'+$Version+'.zip')
if(Test-Path -LiteralPath $zip){throw ('Source archive already exists; preserve it or choose a new version: '+$zip)}
$sourceFiles=@()
foreach($directory in @('src','docs','tests','assets')){
 $sourceFiles+=Get-ChildItem -LiteralPath (Join-Path $root $directory) -Recurse -File | Where-Object { $_.FullName -notmatch '\\(bin|obj|\.vs|\.git)\\' -and $_.Extension -notin @('.dll','.exe','.pdb') }
}
foreach($name in @('ARV_Revit_Plugin.sln','Directory.Build.props','Directory.Build.targets','build.ps1','README.md','INSTALL_RU.md','ARV_Ribbon.addin')){$sourceFiles+=Get-Item -LiteralPath (Join-Path $root $name)}
$archive=[IO.Compression.ZipFile]::Open($zip,[IO.Compression.ZipArchiveMode]::Create)
try{foreach($file in $sourceFiles|Sort-Object FullName){$entry=$file.FullName.Substring($root.Length+1).Replace('\','/');[IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive,$file.FullName,$entry,[IO.Compression.CompressionLevel]::Optimal)|Out-Null}}
finally{$archive.Dispose()}
(Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash.ToLowerInvariant()+'  '+(Split-Path $zip -Leaf)|Set-Content -LiteralPath ($zip+'.sha256') -Encoding ascii
$check=[IO.Compression.ZipFile]::OpenRead($zip)
try{
 $entries=@($check.Entries|ForEach-Object FullName)
 foreach($required in @('ARV_Revit_Plugin.sln','build.ps1','src/Productivity/Productivity.csproj','src/Productivity/ModelTools.cs','src/Productivity/ToolWindow.xaml','docs/PRODUCTIVITY_RU.md','src/RoofLayerHost/Command.cs','src/RoofLayerHost/ResultView.cs','src/ARV_Ribbon/Images/ConcreteLayer.svg','src/CopyViewsWithRename/RenameCommand.cs','src/CopyViewsWithRename/RenamePlan.cs','src/CopyViewsWithRename/RenameWindow.xaml','src/ARV_Ribbon/Images/Rename.svg','docs/RENAME_RU.md','src/Productivity/FoundationWaterproofingProjection.cs','tests/check-waterproofing-projection.ps1','tests/WaterproofingProjectionTests.cs','src/Productivity/FoundationWaterproofingSurfaceCopy.cs','tests/check-waterproofing-surface-copy.ps1','tests/WaterproofingSurfaceCopyTests.cs')){if($entries -notcontains $required){throw ('Missing source: '+$required)}}
 if($entries|Where-Object{$_ -match '(^|/)(bin|obj|\.git|\.vs)/|\.(dll|exe|pdb)$'}){throw 'Generated binaries in source archive.'}
 if(@($check.Entries).Count -ne @($sourceFiles).Count){throw 'Incomplete source archive.'}
 foreach($entry in $check.Entries){$stream=$entry.Open();$sha=[Security.Cryptography.SHA256]::Create();try{$hash=[BitConverter]::ToString($sha.ComputeHash($stream)).Replace('-','')}finally{$stream.Dispose();$sha.Dispose()};if($hash -ne (Get-FileHash -LiteralPath (Join-Path $root $entry.FullName)).Hash){throw ('Source ZIP mismatch: '+$entry.FullName)}}
}finally{$check.Dispose()}
'PASS: editable source archive, '+$sourceFiles.Count+' files; contents match source hashes: '+$zip
