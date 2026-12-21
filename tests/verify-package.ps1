param([string]$RepositoryRoot = (Split-Path $PSScriptRoot -Parent),[ValidateSet('2022','2024')][string]$RevitYear='2022',[string]$Version='1.35.10',
    [string]$DistributionPath = (Join-Path $RepositoryRoot 'dist'))
$script:VerificationApiPath = "C:\Program Files\Autodesk\Revit $RevitYear"
$ErrorActionPreference = 'Stop'
[AppDomain]::CurrentDomain.add_ReflectionOnlyAssemblyResolve({
    param($sender, $eventArgs)
    $simple = ([Reflection.AssemblyName]::new($eventArgs.Name)).Name
    $path = Join-Path $script:VerificationApiPath ($simple + '.dll')
    if (Test-Path -LiteralPath $path) { return [Reflection.Assembly]::ReflectionOnlyLoadFrom($path) }
    return [Reflection.Assembly]::ReflectionOnlyLoad($eventArgs.Name)
})
$package = Join-Path $DistributionPath ("Revit$RevitYear")
$plugins = Join-Path $package 'ARV'
$zipPath = Join-Path $DistributionPath ("ARV_Revit_Plugin_Revit${RevitYear}_v$Version.zip")
$expectedZipHash = ((Get-Content -LiteralPath ($zipPath+'.sha256') -Raw).Trim() -split '\s+')[0]
if ((Get-FileHash -LiteralPath $zipPath -Algorithm SHA256).Hash -ne $expectedZipHash) { throw 'ZIP sidecar hash mismatch.' }
$source = [IO.File]::ReadAllText((Join-Path $RepositoryRoot 'src\ARV_Ribbon\Class1.cs'))
$buttons = [regex]::Matches($source, 'Add\(app, "([^"]+)", "([^"]+)", "([^"]+)", "([^"]+)"')
if ($buttons.Count -ne 54) { throw 'Expected 54 ribbon mappings.' }
# Revit rejects duplicate internal item names even when command classes differ.
if ($source -notmatch 'new PushButtonData\(assembly \+ "\." \+ command,') { throw 'Button identity must include assembly and command.' }
$identities = @($buttons | ForEach-Object { $_.Groups[2].Value + '.' + $_.Groups[3].Value })
if (@($identities | Select-Object -Unique).Count -ne 54) { throw 'Duplicate ribbon item names.' }
$assemblies = @{}
$metadata = foreach ($file in Get-ChildItem -LiteralPath $plugins -Filter *.dll | Sort-Object Name) {
    $assembly = [Reflection.Assembly]::ReflectionOnlyLoadFrom($file.FullName)
    $assemblies[$file.BaseName] = $assembly
    if ($assembly.GetName().Version.ToString() -ne ($Version+'.0')) { throw ('Unexpected version: ' + $file.Name) }
    if ($assembly.GetName().ProcessorArchitecture.ToString() -ne 'Amd64') { throw ('Unexpected architecture: ' + $file.Name) }
    $refs = @($assembly.GetReferencedAssemblies() | Where-Object { $_.Name -in 'RevitAPI', 'RevitAPIUI' })
    if ($refs.Count -ne 2 -or @($refs | Where-Object {$_.Version.Major -ne ([int]$RevitYear-2000)}).Count) { throw ('Unexpected Revit references: ' + $file.Name) }
    $compiledYear=$assembly.GetType('ARV.Common.RevitSupport',$true).GetField('TargetYear').GetRawConstantValue()
    if ($compiledYear -ne $RevitYear) { throw ('Wrong conditional compilation target: '+$file.Name) }
    $idMethod=$assembly.GetType('ARV.Common.ElementIds',$true).GetMethod('GetIdValue',[Reflection.BindingFlags]'Static,NonPublic')
    $expectedIdType=if($RevitYear -eq '2024'){'System.Int64'}else{'System.Int32'}
    if($idMethod.ReturnType.FullName -ne $expectedIdType){throw ('Wrong ID width: '+$file.Name)}
    $commands = @($assembly.GetExportedTypes() | Where-Object { -not $_.IsAbstract -and @($_.GetInterfaces().FullName) -contains 'Autodesk.Revit.UI.IExternalCommand' })
    $expectedCommands = if ($file.BaseName -eq 'ARV_Ribbon') {0} elseif ($file.BaseName -eq 'Arv.Productivity') {32} elseif ($file.BaseName -in 'HideCategory','HideSubCategory') {2} elseif ($file.BaseName -eq 'CopyViewsWithRename') {2} elseif ($file.BaseName -eq 'LayerFlag') {3} elseif ($file.BaseName -eq 'AreaReinforcementHosts') {2} else {1}
    if ($commands.Count -ne $expectedCommands) { throw ('Unexpected command count: ' + $file.Name) }
    [pscustomobject]@{File=$file.Name;Version=$assembly.GetName().Version.ToString();Architecture=$assembly.GetName().ProcessorArchitecture.ToString();Commands=@($commands.FullName);SHA256=(Get-FileHash -LiteralPath $file.FullName).Hash.ToLowerInvariant()}
}
if ($metadata.Count -ne 18) { throw 'Expected 18 production DLLs.' }
if ($assemblies['LayerFlag'].GetType('ARV.LayerFlag.PreviewWindow')) {throw 'Removed layer-order preview must not enter the package.'}
if ($assemblies['ElementViews'].GetType('ARV.ElementViews.TitleBlockDiagnostics')) {throw 'Removed titleblock diagnostics must not enter the package.'}
$diagnostics = @($assemblies['Arv.OriginRelocator'].GetTypes() | Where-Object { $_.Name -match 'SelfTest|Diagnostics|SectionProbe|SectionOrderProbe|GroupProbe' })
if ($diagnostics.Count) { throw 'Diagnostic types must not enter the production relocation assembly.' }
$expectedIdType=if($RevitYear -eq '2024'){'System.Int64'}else{'System.Int32'}
$fields=@('ARV.ElementViews.ElementData/Id','ARV.ElementViews.ElementCandidate/Id','ARV.ElementViews.ViewRequest/TemplateId','ARV.ElementViews.Options/SectionTypeId','ARV.ElementViews.SavedChoice/Id','ARV.ElementViews.ScheduleRequest/SourceId')
foreach($entry in $fields){$parts=$entry.Split('/');$field=$assemblies['ElementViews'].GetType($parts[0],$true).GetField($parts[1]);if($field.FieldType.FullName -ne $expectedIdType){throw ('Wrong persisted/model ID width: '+$entry)}}
foreach($entry in @('ARV.Productivity.DrawingSettings/Level','ARV.Productivity.WallGraphicsSnapshot/SurfacePattern')){$parts=$entry.Split('/');$field=$assemblies['Arv.Productivity'].GetType($parts[0],$true).GetField($parts[1],[Reflection.BindingFlags]'Instance,Public,NonPublic');if($field.FieldType.FullName -ne $expectedIdType){throw ('Wrong model/graphics ID width: '+$entry)}}
foreach ($button in $buttons) {
    $name = $button.Groups[2].Value
    $type = $assemblies[$name].GetType($button.Groups[3].Value, $true)
    if (@($type.GetInterfaces().FullName) -notcontains 'Autodesk.Revit.UI.IExternalCommand') { throw ('Not a command: ' + $type.FullName) }
    if (-not $type.GetConstructor([type[]]@())) { throw ('No public default constructor: ' + $type.FullName) }
    $availabilityName = if ($name -eq 'BuildinOpener') {'BuildinOpener.SiteAvailability'} elseif ($button.Groups[3].Value -eq 'ARV.Productivity.ModelsToTemplatesCommand') {'ARV.Productivity.TemplateBatchAvailability'} else {'ARV.Common.ProjectCommandAvailability'}
    $availability = $assemblies[$name].GetType($availabilityName, $true)
    if (@($availability.GetInterfaces().FullName) -notcontains 'Autodesk.Revit.UI.IExternalCommandAvailability') { throw 'Availability mapping mismatch.' }
    if (-not (Test-Path -LiteralPath (Join-Path $plugins $button.Groups[4].Value))) { throw 'Missing button icon.' }
}
foreach ($family in 'ARV_Флажок.rfa','ARV_Флажок_0.85.rfa') {
    $familySource = Join-Path $RepositoryRoot ('src\LayerFlag\Families\'+$family)
    $familyPackage = Join-Path $plugins ('Families\'+$family)
    if ((Get-FileHash -LiteralPath $familySource).Hash -ne (Get-FileHash -LiteralPath $familyPackage).Hash) { throw ('RFA source/package hash mismatch: '+$family) }
}
if (Test-Path -LiteralPath (Join-Path $plugins 'Families\ARV_Флажок_3.rfa')) { throw 'Do not present an unprepared RFA as the finished family.' }
[xml]$flagProject = Get-Content -LiteralPath (Join-Path $RepositoryRoot 'src\LayerFlag\LayerFlag.csproj')
foreach ($compile in $flagProject.Project.ItemGroup.Compile) {
    if (-not $compile.Include) { continue }
    $file = Join-Path (Join-Path $RepositoryRoot 'src\LayerFlag') $compile.Include
    $code = [IO.File]::ReadAllText($file)
    if ($code -match '\.(NewFamilyDocument|SaveAs|RenameParameter|SetFormula)\s*\(') { throw ('Family generation API remains compiled: ' + $file) }
    if ($code -match '\.LoadFamily\s*\(' -and $compile.Include -ne 'FlagFamily.cs') { throw ('Unexpected family loading outside the ready-RFA loader: '+$file) }
}
foreach ($type in 'FlagFamilyRepair','FlagFamilyGrid','FlagFamilyDiagnostics') {
    if ($assemblies['LayerFlag'].GetType('ARV.LayerFlag.' + $type)) { throw ('Family preparation type remains in DLL: ' + $type) }
}
$selectionCode = [IO.File]::ReadAllText((Join-Path $RepositoryRoot 'src\LayerFlag\FlagSelection.cs'))
if ($selectionCode -match 'ObjectType\.(PointOnElement|LinkedElement)|SelectionPreview|SelectionFrame') { throw 'Only native whole-element host selection is allowed.' }
foreach ($type in 'SteppedFlag','FamilyTextLayout','SelectionPreview','SelectionFrame') {
    if ($assemblies['LayerFlag'].GetType('ARV.LayerFlag.' + $type)) { throw ('Post-1.12 layout or custom preview remains compiled: ' + $type) }
}
if (-not (Test-Path -LiteralPath (Join-Path $package 'LAYER_FLAG_RU.md'))) { throw 'Missing layer-flag instruction.' }
[xml]$manifest = Get-Content -LiteralPath (Join-Path $package 'ARV_Ribbon.addin')
if ($manifest.RevitAddIns.AddIn.FullClassName -ne 'ARV_Ribbon.App') { throw 'Manifest class mismatch.' }
$appType = $assemblies['ARV_Ribbon'].GetType('ARV_Ribbon.App', $true)
if (@($appType.GetInterfaces().FullName) -notcontains 'Autodesk.Revit.UI.IExternalApplication') { throw 'Manifest application mismatch.' }
if ($manifest.RevitAddIns.AddIn.Assembly -ne ("C:\ProgramData\Autodesk\Revit\Addins\$RevitYear\ARV\ARV_Ribbon.dll")) { throw 'Install path mismatch.' }
foreach ($line in Get-Content -LiteralPath (Join-Path $package 'SHA256SUMS.txt') -Encoding UTF8) {
    if ($line -notmatch '^([0-9a-f]{64})  (.+)$') { throw 'Invalid checksum line.' }
    $expected=$matches[1];$relative=$matches[2]
    if ((Get-FileHash -LiteralPath (Join-Path $package $relative)).Hash.ToLowerInvariant() -ne $expected) { throw ('Hash mismatch: '+$relative) }
}
Add-Type -AssemblyName System.IO.Compression.FileSystem
$archive = [IO.Compression.ZipFile]::OpenRead($zipPath)
$zipFiles = 0
try {
    foreach ($entry in $archive.Entries) {
        if ($entry.FullName.EndsWith('/')) { continue }
        if ($entry.FullName -match '(^|/)\.\.(/|$)|^[\\/]|:') { throw 'Unsafe archive entry.' }
        $path = Join-Path $package $entry.FullName
        if (-not (Test-Path -LiteralPath $path)) { throw ('Unexpected archive entry: '+$entry.FullName) }
        $stream = $entry.Open();$sha = [Security.Cryptography.SHA256]::Create()
        try { $hash = [BitConverter]::ToString($sha.ComputeHash($stream)).Replace('-','').ToLowerInvariant() }
        finally { $stream.Dispose();$sha.Dispose() }
        if ($hash -ne (Get-FileHash -LiteralPath $path).Hash.ToLowerInvariant()) { throw ('Archive hash mismatch: '+$entry.FullName) }
        $zipFiles++
    }
} finally { $archive.Dispose() }
if ($zipFiles -ne @(Get-ChildItem -LiteralPath $package -Recurse -File).Count) { throw 'Incomplete ZIP.' }
if (Get-ChildItem -LiteralPath $plugins -File | Where-Object { $_.Name -match '^RevitAPI|CreateCeil|FamilyContainerModel|ExportNavis' }) { throw 'Excluded binary in package.' }
$result = [pscustomobject]@{Version=$Version;RevitYear=$RevitYear;FamilyStatus='Owner RFA files from dist on 2026-11-02; auto-load missing variants from ProgramData; native runtime unverified';ButtonMappings=$buttons.Count;Assemblies=$metadata;ZipFiles=$zipFiles;ZipSHA256=(Get-FileHash -LiteralPath $zipPath).Hash.ToLowerInvariant();NativeExecution='Manual verification by owner; automation intentionally not run.'}
$reportFolder = if ([IO.Path]::GetFullPath($DistributionPath) -eq [IO.Path]::GetFullPath((Join-Path $RepositoryRoot 'dist'))) {
    Join-Path $RepositoryRoot 'docs'
} else { $DistributionPath }
$result | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $reportFolder ("release-verification-revit$RevitYear.json")) -Encoding UTF8
("PASS: 18 x64 DLLs for Revit $RevitYear;" )+' 54 command/availability/icon mappings; manifest; checksums; '+$zipFiles+' ZIP files match the package.'
