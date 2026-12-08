using System.Text;
using UAssetAPI;
using UAssetAPI.ExportTypes;
using UAssetAPI.PropertyTypes.Objects;
using UAssetAPI.UnrealTypes;

const string ComponentClassName = "EntityGridInventoryComponentSetup";
const string NestedEntriesPropertyName = "CanContainNonEmptyEntries";

if (args.Length != 3)
{
    Console.Error.WriteLine("Usage: NestedClothingPack <extract-root> <stage-root> <manifest.tsv>");
    return 2;
}

var sourceRoot = Path.GetFullPath(args[0]);
var stageRoot = Path.GetFullPath(args[1]);
var manifestPath = Path.GetFullPath(args[2]);
var clothesRoot = Path.Combine(sourceRoot, "SCUM", "Content", "ConZ_Files", "Items", "Clothes");

if (!Directory.Exists(clothesRoot))
{
    throw new DirectoryNotFoundException($"SCUM clothing assets were not found at {clothesRoot}.");
}

Directory.CreateDirectory(stageRoot);
var changedAssets = new List<ManifestEntry>();
var gridContainerCount = 0;
var alreadyEnabledCount = 0;
var scannedAssetCount = 0;

foreach (var sourceAssetPath in Directory.EnumerateFiles(clothesRoot, "*_ES.uasset", SearchOption.AllDirectories)
             .OrderBy(path => path, StringComparer.OrdinalIgnoreCase))
{
    scannedAssetCount++;
    var asset = new UAsset(sourceAssetPath, EngineVersion.VER_UE4_27);
    var componentSetups = asset.Exports
        .OfType<NormalExport>()
        .Where(export => string.Equals(
            GetImportObjectName(asset, export.ClassIndex),
            ComponentClassName,
            StringComparison.Ordinal))
        .ToArray();

    if (componentSetups.Length == 0)
    {
        continue;
    }

    gridContainerCount += componentSetups.Length;
    var changedSetupNames = new List<string>();
    var unchangedPropertySignatures = componentSetups.ToDictionary(
        componentSetup => componentSetup.ObjectName.ToString(),
        GetUnchangedPropertySignature,
        StringComparer.Ordinal);

    foreach (var componentSetup in componentSetups)
    {
        var matchingProperties = componentSetup.Data
            .Where(property => string.Equals(
                property.Name?.ToString(),
                NestedEntriesPropertyName,
                StringComparison.Ordinal))
            .ToArray();

        if (matchingProperties.Length > 1)
        {
            throw new InvalidDataException(
                $"{sourceAssetPath} has duplicate {NestedEntriesPropertyName} properties.");
        }

        if (matchingProperties.SingleOrDefault() is BoolPropertyData existingProperty)
        {
            if (existingProperty.Value)
            {
                alreadyEnabledCount++;
                continue;
            }

            existingProperty.Value = true;
        }
        else if (matchingProperties.Length == 0)
        {
            componentSetup.Data.Add(new BoolPropertyData(
                FName.FromString(asset, NestedEntriesPropertyName))
            {
                Value = true,
            });
        }
        else
        {
            throw new InvalidDataException(
                $"{sourceAssetPath} has {NestedEntriesPropertyName} with an unexpected property type.");
        }

        changedSetupNames.Add(componentSetup.ObjectName.ToString());
    }

    if (changedSetupNames.Count == 0)
    {
        continue;
    }

    _ = FName.FromString(asset, "BoolProperty");
    var relativeAssetPath = Path.GetRelativePath(sourceRoot, sourceAssetPath);
    var outputAssetPath = Path.Combine(stageRoot, relativeAssetPath);
    Directory.CreateDirectory(Path.GetDirectoryName(outputAssetPath)!);
    asset.Write(outputAssetPath);
    CopyExternalSidecars(sourceAssetPath, outputAssetPath);
    VerifyOutput(outputAssetPath, changedSetupNames, unchangedPropertySignatures);

    changedAssets.Add(new ManifestEntry(
        ToManifestPath(relativeAssetPath),
        string.Join(",", changedSetupNames)));
}

if (changedAssets.Count == 0)
{
    throw new InvalidDataException("No clothing grid containers needed the nested-entry change.");
}

WriteManifest(manifestPath, changedAssets);
Console.WriteLine($"Scanned {scannedAssetCount} clothing entity-setup assets.");
Console.WriteLine($"Found {gridContainerCount} grid inventory component setups.");
Console.WriteLine($"Enabled nested non-empty containers in {changedAssets.Count} assets.");
Console.WriteLine($"Already enabled setups left unchanged: {alreadyEnabledCount}.");

return 0;

static string GetImportObjectName(UAsset asset, FPackageIndex reference)
{
    if (!reference.IsImport())
    {
        return string.Empty;
    }

    return reference.ToImport(asset)?.ObjectName.ToString() ?? string.Empty;
}

static string GetUnchangedPropertySignature(NormalExport componentSetup)
{
    var serializedProperties = componentSetup.Data
        .Where(property => !string.Equals(
            property.Name?.ToString(),
            NestedEntriesPropertyName,
            StringComparison.Ordinal))
        .Select(property => $"{property.Name}|{property.GetType().Name}|{property}");

    return string.Join("\n", serializedProperties);
}

static void VerifyOutput(
    string assetPath,
    IReadOnlyCollection<string> expectedSetupNames,
    IReadOnlyDictionary<string, string> expectedUnchangedPropertySignatures)
{
    var sidecarPath = Path.ChangeExtension(assetPath, ".uexp");
    if (!File.Exists(assetPath) || !File.Exists(sidecarPath))
    {
        throw new IOException($"UAssetAPI did not write the expected .uasset/.uexp pair for {assetPath}.");
    }

    var asset = new UAsset(assetPath, EngineVersion.VER_UE4_27);
    var setups = asset.Exports
        .OfType<NormalExport>()
        .Where(export => string.Equals(
            GetImportObjectName(asset, export.ClassIndex),
            ComponentClassName,
            StringComparison.Ordinal))
        .ToDictionary(export => export.ObjectName.ToString(), StringComparer.Ordinal);

    foreach (var setupName in expectedSetupNames)
    {
        if (!setups.TryGetValue(setupName, out var componentSetup))
        {
            throw new InvalidDataException($"Grid inventory setup {setupName} disappeared from {assetPath}.");
        }

        var nestedProperty = componentSetup.Data
            .SingleOrDefault(property => string.Equals(
                property.Name?.ToString(),
                NestedEntriesPropertyName,
                StringComparison.Ordinal)) as BoolPropertyData;

        if (nestedProperty?.Value != true)
        {
            throw new InvalidDataException(
                $"{NestedEntriesPropertyName} did not survive serialization for {setupName} in {assetPath}.");
        }

        var actualSignature = GetUnchangedPropertySignature(componentSetup);
        if (!string.Equals(
            actualSignature,
            expectedUnchangedPropertySignatures[setupName],
            StringComparison.Ordinal))
        {
            throw new InvalidDataException(
                $"Existing container properties changed unexpectedly in {setupName} in {assetPath}.");
        }
    }
}

static void CopyExternalSidecars(string sourceAssetPath, string outputAssetPath)
{
    foreach (var extension in new[] { ".ubulk", ".uptnl" })
    {
        var sourceSidecar = Path.ChangeExtension(sourceAssetPath, extension);
        if (File.Exists(sourceSidecar))
        {
            File.Copy(sourceSidecar, Path.ChangeExtension(outputAssetPath, extension), overwrite: true);
        }
    }
}

static string ToManifestPath(string path) => path.Replace(Path.DirectorySeparatorChar, '/');

static void WriteManifest(string manifestPath, IEnumerable<ManifestEntry> entries)
{
    Directory.CreateDirectory(Path.GetDirectoryName(manifestPath)!);
    var lines = new List<string> { "asset_path\tcomponent_setups\tproperty\tvalue" };
    lines.AddRange(entries.Select(entry =>
        $"{entry.AssetPath}\t{entry.ComponentSetups}\t{NestedEntriesPropertyName}\ttrue"));
    File.WriteAllLines(manifestPath, lines, new UTF8Encoding(false));
}

sealed record ManifestEntry(string AssetPath, string ComponentSetups);
