[CmdletBinding()]
param(
    [string]$ExtractRoot,
    [string]$RepakPath
)

$ErrorActionPreference = 'Stop'

$projectRoot = Split-Path -Parent $MyInvocation.MyCommand.Path
if ([string]::IsNullOrWhiteSpace($ExtractRoot)) {
    $ExtractRoot = Join-Path $projectRoot '_extract'
}

if ([string]::IsNullOrWhiteSpace($RepakPath)) {
    $repakCommand = Get-Command 'repak.exe' -ErrorAction SilentlyContinue
    $RepakPath = if ($null -ne $repakCommand) { $repakCommand.Source } else { Join-Path $projectRoot 'repak.exe' }
}

$sourceRoot = [IO.Path]::GetFullPath($ExtractRoot)
$scumReRoot = Split-Path -Parent $sourceRoot
$dotnetCommand = Get-Command 'dotnet.exe' -ErrorAction SilentlyContinue
$dotnetPath = if ($null -ne $dotnetCommand) { $dotnetCommand.Source } else { 'C:\Program Files\dotnet\dotnet.exe' }
$projectPath = Join-Path $projectRoot 'NestedClothingPack.csproj'
$builderPath = Join-Path $projectRoot 'bin\Release\net8.0\NestedClothingPack.dll'
$repakPath = [IO.Path]::GetFullPath($RepakPath)

foreach ($path in @($sourceRoot, $dotnetPath, $repakPath, $projectPath)) {
    if (-not (Test-Path -LiteralPath $path)) {
        throw "Required path does not exist: $path"
    }
}

$releaseRoot = Join-Path $projectRoot 'release'
$buildRoot = Join-Path $projectRoot 'build'
New-Item -ItemType Directory -Path $releaseRoot,$buildRoot -Force | Out-Null

& $dotnetPath build $projectPath -c Release --nologo "-p:ScumReRoot=$scumReRoot"
if ($LASTEXITCODE -ne 0) {
    throw "The nested clothing mod builder failed to build with exit code $LASTEXITCODE."
}

$runRoot = Join-Path $buildRoot ('run-' + (Get-Date -Format 'yyyyMMdd-HHmmssfff'))
$stageRoot = Join-Path $runRoot 'stage'
$manifestPath = Join-Path $runRoot 'manifest.tsv'
New-Item -ItemType Directory -Path $runRoot -Force | Out-Null

& $dotnetPath $builderPath $sourceRoot $stageRoot $manifestPath
if ($LASTEXITCODE -ne 0) {
    throw "Asset processing failed with exit code $LASTEXITCODE."
}

$manifestRows = @(Import-Csv -LiteralPath $manifestPath -Delimiter "`t")
$expectedAssetCount = $manifestRows.Count
$stagedUassetCount = @(Get-ChildItem -LiteralPath $stageRoot -File -Recurse -Filter '*.uasset').Count
$stagedUexpCount = @(Get-ChildItem -LiteralPath $stageRoot -File -Recurse -Filter '*.uexp').Count

if ($stagedUassetCount -ne $expectedAssetCount -or $stagedUexpCount -ne $expectedAssetCount) {
    throw "Staged file counts differ from the manifest. Expected $expectedAssetCount asset pairs, found $stagedUassetCount .uasset and $stagedUexpCount .uexp files."
}

Push-Location $runRoot
try {
    & $repakPath pack $stageRoot --mount-point '../../../' --version V8B --compression Zlib
    if ($LASTEXITCODE -ne 0) {
        throw "repak pack failed with exit code $LASTEXITCODE."
    }
}
finally {
    Pop-Location
}

$packedPakPath = Join-Path $runRoot 'stage.pak'
if (-not (Test-Path -LiteralPath $packedPakPath -PathType Leaf)) {
    throw "repak did not produce the expected PAK: $packedPakPath"
}

$pakEntries = @(& $repakPath list $packedPakPath)
if ($LASTEXITCODE -ne 0) {
    throw "repak list failed with exit code $LASTEXITCODE."
}

$pakUassetCount = @($pakEntries | Where-Object { $_.Trim().EndsWith('.uasset', [StringComparison]::OrdinalIgnoreCase) }).Count
$pakUexpCount = @($pakEntries | Where-Object { $_.Trim().EndsWith('.uexp', [StringComparison]::OrdinalIgnoreCase) }).Count
if ($pakUassetCount -ne $expectedAssetCount -or $pakUexpCount -ne $expectedAssetCount) {
    throw "PAK contents differ from the manifest. Expected $expectedAssetCount asset pairs, found $pakUassetCount .uasset and $pakUexpCount .uexp entries."
}

$finalPakPath = Join-Path $releaseRoot 'pakchunk908-套包_P.pak'
$finalManifestPath = Join-Path $releaseRoot 'NestedClothingPack_manifest.tsv'
Copy-Item -LiteralPath $packedPakPath -Destination $finalPakPath -Force
Copy-Item -LiteralPath $manifestPath -Destination $finalManifestPath -Force

Write-Output "Built $finalPakPath with $pakUassetCount verified clothing grid-container asset pairs."
Write-Output "Manifest: $finalManifestPath"
