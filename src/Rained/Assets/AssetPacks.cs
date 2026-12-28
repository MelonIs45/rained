using System.Text;
using System.Text.RegularExpressions;
namespace Rained.Assets;

/// <summary>
/// Loads tiles, props and materials from separate folders in addition to the Drizzle data folder.
///
/// An asset pack is any folder inside of the asset packs folder that contains a Graphics, Props or
/// Materials folder with an Init.txt. The definitions are merged into generated files outside of the data
/// folder, and image paths are looked up here. The data folder itself is never modified, and neither are
/// the packs.
/// </summary>
static partial class AssetPacks
{
    public record Pack(string Name, string DirectoryPath)
    {
        public int AssetCount = 0;

        /// <summary>
        /// Assets that weren't added because the name was already in use.
        /// </summary>
        public readonly List<string> SkippedAssets = [];
    }

    private static readonly string[] AssetTypes = ["Graphics", "Props", "Materials"];

    public static string PacksPath => Path.Combine(Boot.ConfigPath, "asset-packs");
    private static string GeneratedPath => Path.Combine(Boot.ConfigPath, "asset-packs-merged");

    private static readonly object loadLock = new();
    private static List<Pack>? loadedPacks = null;

    // key is the path relative to the data folder, i.e. "Graphics/Tile Name.png"
    private static readonly Dictionary<string, string> overrides = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The packs that are in use. They are loaded once per session.
    /// </summary>
    public static IReadOnlyList<Pack> LoadedPacks
    {
        get
        {
            lock (loadLock)
            {
                if (loadedPacks is not null) return loadedPacks;
                loadedPacks = [];

                try
                {
                    var prefs = GetPreferences();
                    if (prefs is not null && prefs.UseAssetPacks)
                        Load(prefs);
                }
                catch (Exception e)
                {
                    // continue with only the assets of the data folder
                    Log.UserLogger?.Error("Could not load asset packs:\n{Error}", e);
                    loadedPacks = [];
                    overrides.Clear();
                }

                return loadedPacks;
            }
        }
    }

    private static UserPreferences? GetPreferences()
    {
        if (RainEd.Instance?.Preferences is not null)
            return RainEd.Instance.Preferences;

        var prefFilePath = Path.Combine(Boot.ConfigPath, "preferences.json");
        return File.Exists(prefFilePath) ? UserPreferences.LoadFromFile(prefFilePath) : null;
    }

    /// <summary>
    /// List all packs in the asset packs folder, including ones that are disabled.
    /// </summary>
    public static List<Pack> FindPacks()
    {
        var packs = new List<Pack>();
        if (Directory.Exists(PacksPath)) Search(PacksPath);
        return packs;

        void Search(string directory)
        {
            foreach (var path in Directory.GetDirectories(directory).Order(StringComparer.OrdinalIgnoreCase))
            {
                if (AssetTypes.Any(type => File.Exists(Path.Combine(path, type, "Init.txt"))))
                    packs.Add(new Pack(Path.GetRelativePath(PacksPath, path).Replace('\\', '/'), path));
                else
                    Search(path);
            }
        }
    }

    /// <summary>
    /// Get the path of a file in the data folder. If it is from an asset pack, the path of that one
    /// is returned instead.
    /// </summary>
    /// <param name="type">The name of the subfolder, i.e. Graphics.</param>
    /// <param name="fileName">The name of the file.</param>
    public static string GetFilePath(string type, string fileName)
        => Resolve($"{type}/{fileName}")
            ?? AssetGraphicsProvider.GetFilePath(Path.Combine(AssetDataPath.GetPath(), type), fileName);

    /// <summary>
    /// Get the path of the file from an asset pack that should be used in place of the one in the data folder.
    /// </summary>
    /// <param name="relativePath">The path relative to the data folder.</param>
    /// <returns>The path of the file, or null if it isn't from an asset pack.</returns>
    public static string? Resolve(string relativePath)
    {
        if (LoadedPacks.Count == 0) return null;
        return overrides.GetValueOrDefault(relativePath.Replace('\\', '/'));
    }

    /// <summary>
    /// Get the paths of all files of the given type, including ones from asset packs.
    /// </summary>
    public static IEnumerable<string> GetFiles(string type)
    {
        var dataDir = Path.Combine(AssetDataPath.GetPath(), type);
        if (Directory.Exists(dataDir))
        {
            foreach (var file in Directory.EnumerateFiles(dataDir))
                yield return Resolve($"{type}/{Path.GetFileName(file)}") ?? file;
        }

        if (LoadedPacks.Count == 0) yield break;

        foreach (var (relativePath, file) in overrides)
        {
            if (relativePath.StartsWith(type + "/", StringComparison.OrdinalIgnoreCase) && !File.Exists(Path.Combine(AssetDataPath.GetPath(), relativePath)))
                yield return file;
        }
    }

    private static void Load(UserPreferences prefs)
    {
        var packs = FindPacks().Where(x => !prefs.DisabledAssetPacks.Contains(x.Name)).ToList();
        if (packs.Count == 0) return;

        foreach (var type in AssetTypes)
            Merge(type, packs);

        loadedPacks = packs;

        foreach (var pack in packs)
        {
            Log.UserLogger?.Information("Asset pack {Name}: {Count} assets", pack.Name, pack.AssetCount);
            if (pack.SkippedAssets.Count > 0)
                Log.UserLogger?.Warning("Asset pack {Name}: skipped, already defined: {Assets}", pack.Name, string.Join(", ", pack.SkippedAssets));
        }
    }

    private class Category(string header)
    {
        public readonly string Header = header;
        public readonly List<string> Lines = [];
    }

    private static void Merge(string type, List<Pack> packs)
    {
        var dataDir = Path.Combine(AssetDataPath.GetPath(), type);
        var categories = new List<Category>();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var hasPacks = false;

        var baseInit = Path.Combine(dataDir, "Init.txt");
        if (File.Exists(baseInit))
        {
            foreach (var line in File.ReadLines(baseInit))
            {
                if (string.IsNullOrWhiteSpace(line)) continue;

                // lines before the first header are kept too, so that errors are reported as usual
                if (line[0] == '-' || categories.Count == 0)
                    categories.Add(new Category(line));
                else
                    categories[^1].Lines.Add(line);

                if (GetAssetName(line) is string name)
                    names.Add(name);
            }
        }

        foreach (var pack in packs)
        {
            var packDir = Path.Combine(pack.DirectoryPath, type);
            var packInit = Path.Combine(packDir, "Init.txt");
            if (!File.Exists(packInit)) continue;

            hasPacks = true;
            Category? category = null;
            var skipped = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var line in File.ReadLines(packInit))
            {
                if (string.IsNullOrWhiteSpace(line)) continue;

                if (line[0] == '-')
                {
                    // add to the category if it already exists
                    var categoryName = GetCategoryName(line);
                    category = categories.Find(x => GetCategoryName(x.Header) == categoryName);

                    if (category is null)
                    {
                        category = new Category(line);
                        categories.Add(category);
                    }

                    continue;
                }

                if (category is null)
                {
                    category = new Category(type == "Materials" ? $"-{pack.Name}" : $"-[\"{pack.Name}\", color(127, 127, 127)]");
                    categories.Add(category);
                }

                var name = GetAssetName(line);
                if (name is not null && !names.Add(name))
                {
                    skipped.Add(name);
                    pack.SkippedAssets.Add(name);
                    continue;
                }

                category.Lines.Add(line);
                pack.AssetCount++;
            }

            // use the other files in the folder, except for ones of skipped assets
            foreach (var file in Directory.EnumerateFiles(packDir))
            {
                var fileName = Path.GetFileName(file);
                if (fileName.Equals("Init.txt", StringComparison.OrdinalIgnoreCase)) continue;
                if (skipped.Contains(Path.GetFileNameWithoutExtension(fileName))) continue;

                // files that don't belong to an asset definition may be shared between
                // assets, so don't replace those of the data folder.
                if (!names.Contains(Path.GetFileNameWithoutExtension(fileName)) && File.Exists(Path.Combine(dataDir, fileName)))
                    continue;

                overrides.TryAdd($"{type}/{fileName}", file);
            }
        }

        if (!hasPacks) return;

        var output = new StringBuilder();
        foreach (var category in categories)
        {
            // drizzle doesn't handle empty categories well
            if (category.Lines.Count == 0 && category.Header[0] == '-') continue;

            output.Append(category.Header).Append("\r\n");
            foreach (var line in category.Lines)
                output.Append(line).Append("\r\n");
        }

        Directory.CreateDirectory(GeneratedPath);
        var outputPath = Path.Combine(GeneratedPath, type + ".txt");
        var text = output.ToString();

        // don't touch the file if it is the same, since another instance may be reading it
        if (!File.Exists(outputPath) || File.ReadAllText(outputPath) != text)
            File.WriteAllText(outputPath, text);

        overrides[$"{type}/Init.txt"] = outputPath;
    }

    public static string? GetAssetName(string line)
    {
        var match = AssetNameRegex().Match(line);
        return match.Success ? match.Groups[1].Value : null;
    }

    private static string GetCategoryName(string header)
    {
        // materials have a plain name, others use the format ["Name", color(r, g, b)]
        var match = CategoryNameRegex().Match(header);
        return (match.Success ? match.Groups[1].Value : header[1..]).Trim();
    }

    [GeneratedRegex("#nm\\s*:\\s*\"([^\"]*)\"")]
    private static partial Regex AssetNameRegex();

    [GeneratedRegex("^-\\s*\\[\\s*\"([^\"]*)\"")]
    private static partial Regex CategoryNameRegex();
}
