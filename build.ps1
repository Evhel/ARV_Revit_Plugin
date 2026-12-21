param(
    [ValidateSet('2022','2024')][string]$RevitYear = '2022',
    [string]$RevitApiPath,
    [string]$MSBuildPath,
    [string]$DistributionPath = (Join-Path $PSScriptRoot 'dist')
)
$ErrorActionPreference = 'Stop'
$version = '1.35.10'
if (-not $RevitApiPath) { $RevitApiPath = "C:\Program Files\Autodesk\Revit $RevitYear" }
$releaseZip = Join-Path $DistributionPath ("ARV_Revit_Plugin_Revit${RevitYear}_v$version.zip")
if (Test-Path -LiteralPath $releaseZip) { throw ('Release archive already exists; preserve it or choose a new version: ' + $releaseZip) }
if (-not $MSBuildPath) {
    $locator = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
    if (-not (Test-Path -LiteralPath $locator)) { throw 'Install Visual Studio 2022 with .NET desktop development.' }
    $MSBuildPath = & $locator -latest -products '*' -find 'MSBuild\**\Bin\MSBuild.exe' | Select-Object -First 1
}
if (-not $MSBuildPath -or -not (Test-Path -LiteralPath $MSBuildPath)) { throw 'MSBuild not found.' }
foreach ($name in 'RevitAPI.dll', 'RevitAPIUI.dll') {
    if (-not (Test-Path -LiteralPath (Join-Path $RevitApiPath $name))) { throw ('Missing Revit API: ' + $name) }
}
$output = Join-Path $PSScriptRoot 'artifacts'
New-Item -ItemType Directory -Path $output -Force | Out-Null
$log = Join-Path $output ("solution-build-revit$RevitYear.log")
$apiMajor = [Reflection.AssemblyName]::GetAssemblyName((Join-Path $RevitApiPath 'RevitAPI.dll')).Version.Major
if ($apiMajor -ne ([int]$RevitYear - 2000)) { throw 'RevitApiPath does not match RevitYear.' }
& $MSBuildPath (Join-Path $PSScriptRoot 'ARV_Revit_Plugin.sln') /t:Rebuild /nologo /v:minimal /p:Configuration=Release "/p:RevitApiPath=$RevitApiPath" "/p:RevitYear=$RevitYear" *> $log
if ($LASTEXITCODE -ne 0) { throw ('Build failed: ' + $log) }
if (Select-String -LiteralPath $log -Pattern ': warning ') { throw ('Build has warnings: ' + $log) }
# This directory contains only generated deployment files. Never touch installed add-ins.
$dist = $DistributionPath
$package = [IO.Path]::GetFullPath((Join-Path $dist ("Revit$RevitYear")))
if (-not $package.StartsWith([IO.Path]::GetFullPath($PSScriptRoot) + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) { throw 'Unsafe package path.' }
# Preserve the staging directory itself: Explorer or a shell may be using it as its current directory.
if (Test-Path -LiteralPath $package) {
    foreach ($generatedItem in Get-ChildItem -LiteralPath $package -Force) {
        $generatedPath = [IO.Path]::GetFullPath($generatedItem.FullName)
        if (-not $generatedPath.StartsWith($package + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) { throw 'Unsafe generated-file path.' }
        Remove-Item -LiteralPath $generatedPath -Recurse -Force
    }
}
$pluginFolder = Join-Path $package 'ARV'
New-Item -ItemType Directory -Path $pluginFolder -Force | Out-Null
$projects = Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot 'src') -Recurse -Filter *.csproj
if ($projects.Count -ne 18) { throw 'Expected exactly 18 production projects.' }
foreach ($project in $projects) {
    [xml]$xml = Get-Content -LiteralPath $project.FullName
    $name = @($xml.Project.PropertyGroup.AssemblyName | Where-Object {$_})[0]
    $dll = Join-Path $project.Directory.FullName ($(if ($RevitYear -eq '2024') {"bin\Revit2024\Release\$name.dll"} else {"bin\Release\$name.dll"}))
    if (-not (Test-Path -LiteralPath $dll)) { throw ('Missing output: ' + $dll) }
    Copy-Item -LiteralPath $dll -Destination $pluginFolder -Force
}
$icons = @('Rename.png','ConcreteLayer.png','FoundationWaterproofing.png','ModelsToTemplates.png','DeleteFilters.png','FinishChanges.png','ResetFinishCheck.png','UpdateRoomNumbers.png','UpdateFinishContours.png','CheckFinishWalls.png','FinishCheck.png','FloorSchedule.png','Analytical.png','AnalyticalOff.png','AnalyticalOn.png','ARV.png','Category.png','CeilingFinish.png','ColorParameters.png','CopyView.png','CurtainViews.png','DoorsViews.png','Duplicates.png','ElementViews.png','FinishWall.png','FloorFinish.png','HideKat.png','HideSubK.png','LayerFlag.png','LayerFlagSettings.png','LayerFlagUpdate.png','MasonryDimensions.png','NewSheet.png','OriginToZero.png','ParameterBrush.png','Plinth.png','RebarConstraints.png','RebarHostColor.png','RebarRelease.png','RebarReset.png','RehostArea.png','RehostAreasFloor.png','RoomElevations.png','RoomHeight.png','RoomTagCorner.png','SelectionFilter.png','ShowCategory.png','ShowSubCategory.png','Signatures.png','SignaturesHide.png','SignaturesShow.png','StartWall.png','SubCategory.png','ViewNumber.png','ViewsCut.png','ViewsToSheets.png','WallFinish.png','Worksets.png')
foreach ($icon in $icons) {
    $path = Join-Path $PSScriptRoot ('src\ARV_Ribbon\Images\'+$icon)
    if ($icon -eq 'ARV.png') { $path = Join-Path $PSScriptRoot 'assets\installed-icons\ARV.png' }
    Copy-Item -LiteralPath $path -Destination $pluginFolder
}
New-Item -ItemType Directory -Path (Join-Path $pluginFolder 'Families') -Force | Out-Null
foreach ($family in 'ARV_Флажок.rfa','ARV_Флажок_0.85.rfa') {
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot ('src\LayerFlag\Families\'+$family)) -Destination (Join-Path $pluginFolder ('Families\'+$family))
}
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'docs\LAYER_FLAG_RU.md') -Destination $package
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'docs\PRODUCTIVITY_RU.md') -Destination $package
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'docs\WALL_FINISH_RU.md') -Destination $package
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'docs\VO_FINISH_RU.md') -Destination $package
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'docs\FLOOR_SCHEDULE_RU.md') -Destination $package
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'docs\FINISH_CHECK_RU.md') -Destination $package
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'docs\UPDATE_ROOM_NUMBERS_RU.md') -Destination $package
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'docs\FINISH_CHANGES_RU.md') -Destination $package
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'docs\RELEASE_1.28.0_RU.md') -Destination $package
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'docs\RELEASE_1.29.0_RU.md') -Destination $package
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'docs\RELEASE_1.31.0_RU.md') -Destination $package
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'docs\RELEASE_1.31.1_RU.md') -Destination $package
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'docs\RELEASE_1.31.2_RU.md') -Destination $package
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'docs\RELEASE_1.31.3_RU.md') -Destination $package
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'docs\ELEMENT_VIEWS_RU.md') -Destination $package
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'docs\MODELS_TO_TEMPLATES_RU.md') -Destination $package
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'docs\CONCRETE_LAYER_RU.md') -Destination $package
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'docs\RENAME_RU.md') -Destination $package
$manifest = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'ARV_Ribbon.addin')).Replace('\2022\',("\$RevitYear\"))
[IO.File]::WriteAllText((Join-Path $package 'ARV_Ribbon.addin'),$manifest,[Text.UTF8Encoding]::new($false))
$install = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'INSTALL_RU.md')).Replace('2022',$RevitYear)
[IO.File]::WriteAllText((Join-Path $package 'INSTALL_RU.md'),$install,[Text.UTF8Encoding]::new($false))
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'docs\FOUNDATION_WATERPROOFING_RU.md') -Destination $package
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'docs\REVIT2024_RU.md') -Destination $package
$hashes = Get-ChildItem -LiteralPath $package -Recurse -File | Sort-Object FullName | ForEach-Object {
    (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant() + '  ' + $_.FullName.Substring($package.Length + 1).Replace('\','/')
}
$hashes | Set-Content -LiteralPath (Join-Path $package 'SHA256SUMS.txt') -Encoding utf8
$zip = Join-Path $dist ("ARV_Revit_Plugin_Revit${RevitYear}_v$version.zip")
Compress-Archive -Path (Join-Path $package '*') -DestinationPath $zip -Force
(Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash.ToLowerInvariant() + '  ' + (Split-Path $zip -Leaf) | Set-Content -LiteralPath ($zip+'.sha256') -Encoding ascii
Write-Output ('PASS: 18 projects; package: ' + $package)
Write-Output ('ZIP: ' + $zip)
