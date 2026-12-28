using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Drizzle.Lingo.Runtime;
using Rained.Assets;
using Rained.LevelData;
using Rained.LevelData.FileFormats;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
namespace Rained.Drizzle;

/// <summary>
/// Renders preview images for materials. The images aren't colored, so that the palette can be applied
/// when they are displayed.
/// </summary>
class MaterialPreviewRenderer
{
    // Rendering a screen takes the same time regardless of the content, so it is filled with
    // as many previews as possible.
    private const int TilesX = 16;
    private const int TilesY = 12;
    private const int Columns = 4;
    private const int Rows = 3;
    private const int PreviewsPerScreen = Columns * Rows;

    public const int Width = TilesX * Level.TileSize;
    public const int Height = TilesY * Level.TileSize;

    // increment to have all previews rendered again
    private const int Version = 1;

    // # solid, - platform, a slope at the top right, c slope at the bottom right
    private static readonly string[][] Geometry = [
        [
            "................",
            ".#######a...#...",
            ".########...#...",
            ".########...#...",
            ".########.......",
            ".########.#####.",
            ".########.......",
            ".########.-----.",
            ".#######c.......",
            "................",
            "................",
            "................",
        ],
        [
            "................",
            "................",
            "................",
            "................",
            "................",
            ".....##########.",
            ".....##########.",
            ".....##########.",
            ".....##########.",
            ".....##########.",
            "................",
            "................",
        ],
        [
            "................",
            "................",
            ".........######.",
            ".........######.",
            ".........######.",
            ".........######.",
            "..#############.",
            "..#############.",
            "..#############.",
            "..#############.",
            "..#############.",
            "................",
        ],
    ];

    public record IndexEntry(string File, string Hash, DateTime RenderedAt);

    private static string DirectoryPath => Path.Combine(Boot.ConfigPath, "material-previews");
    private static string IndexPath => Path.Combine(DirectoryPath, "index.json");

    private static readonly object indexLock = new();
    private static Dictionary<string, IndexEntry>? index = null;

    /// <summary>
    /// Changes when any of the previews did.
    /// </summary>
    public static int Revision { get; private set; } = 0;

    private readonly Dictionary<string, MaterialInfo[]> levels = [];
    private readonly Dictionary<string, float> levelProgress = [];
    private readonly Dictionary<string, string> hashes;
    private readonly CancellationTokenSource cancelSource = new();
    private readonly string tempDirectory;

    public int TotalCount { get; private init; }
    public int FinishedCount { get; private set; } = 0;
    public bool IsCancelled => cancelSource.IsCancellationRequested;
    public Exception? Error { get; private set; } = null;
    public Task Task { get; private init; }

    public float Progress
    {
        get
        {
            lock (levelProgress) return levelProgress.Values.Sum() / levels.Count;
        }
    }

    /// <summary>
    /// Start rendering previews. Must be called from the main thread.
    /// </summary>
    public MaterialPreviewRenderer(IEnumerable<MaterialInfo> materials, int threadCount)
    {
        hashes = GetHashes();
        tempDirectory = Directory.CreateTempSubdirectory("RainedMaterialPreviews").FullName;

        // objects of these materials are large enough to cover the previews next to them
        var separate = materials.ToLookup(x => x.Name is "LargeTrash" or "MegaTrash");

        foreach (var chunk in separate[false].Chunk(PreviewsPerScreen).Concat(separate[true].Chunk(1)))
        {
            var path = Path.Combine(tempDirectory, $"materials{levels.Count}.txt");
            using var level = CreateLevel(chunk);
            new VanillaFileFormat().Save(level, path);
            levels[path] = chunk;
            TotalCount += chunk.Length;
        }

        var useStatic = RainEd.Instance.Preferences.StaticDrizzleLingoRuntime;
        Task = Task.Run(() => Run(threadCount, useStatic));
    }

    public void Cancel()
    {
        cancelSource.Cancel();
    }

    private void Run(int threadCount, bool useStatic)
    {
        try
        {
            var progress = new ProgressNoSync<MassRenderNotification>();
            progress.ProgressChanged += (_, status) =>
            {
                switch (status)
                {
                    case MassRenderLevelProgress level:
                        lock (levelProgress) levelProgress[level.LevelFile] = level.Progress;
                        break;

                    case MassRenderLevelCompleted level:
                        lock (levelProgress) levelProgress[level.LevelFile] = 1f;
                        if (level.Error is not null)
                        {
                            Error ??= level.Error;
                            Log.UserLogger.Error("Could not render material previews for {Materials}:\n{Error}",
                                string.Join(", ", levels[level.LevelFile].Select(x => x.Name)), level.Error);
                        }
                        break;
                }
            };

            using var render = new DrizzleMassRender([..levels.Keys], threadCount, progress, cancelSource.Token)
            {
                ScreenHandler = SavePreviews
            };

            render.StartUp(DrizzleManager.GetRuntime(useStatic));
            while (render.ProcessUpdate())
                render.Wait();
        }
        catch (OperationCanceledException) {}
        catch (Exception e)
        {
            Error = e;
            Log.UserLogger.Error("Could not render material previews:\n{Error}", e);
        }
        finally
        {
            try
            {
                Directory.Delete(tempDirectory, true);
            }
            catch (Exception e)
            {
                Log.Warning("Could not delete temporary directory: {Message}", e.Message);
            }
        }
    }

    private static (int x, int y) GetPosition(int i)
        => (2 + i % Columns * (TilesX + 1), 2 + i / Columns * (TilesY + 1));

    private static Level CreateLevel(MaterialInfo[] materials)
    {
        var level = new Level(72, 43) { TileSeed = 1 };
        level.Cameras.Clear();
        level.Cameras.Add(new Camera(new System.Numerics.Vector2(1f, 1f)));

        for (int i = 0; i < materials.Length; i++)
        {
            var (startX, startY) = GetPosition(i);

            for (int l = 0; l < Level.LayerCount; l++)
            for (int y = 0; y < TilesY; y++)
            for (int x = 0; x < TilesX; x++)
            {
                var geo = Geometry[l][y][x] switch
                {
                    '#' => GeoType.Solid,
                    '-' => GeoType.Platform,
                    'a' => GeoType.SlopeRightUp,
                    'c' => GeoType.SlopeRightDown,
                    _ => GeoType.Air
                };
                if (geo == GeoType.Air) continue;

                ref var cell = ref level.Layers[l, startX + x, startY + y];
                cell.Geo = geo;
                cell.Material = materials[i].ID;
            }
        }

        return level;
    }

    /// <summary>
    /// Cut the previews out of a rendered screen.
    /// </summary>
    private void SavePreviews(string levelPath, int camera, LingoImage screen)
    {
        cancelSource.Token.ThrowIfCancellationRequested();

        using var screenImage = screen.GetImgSharpImage();
        using var source = screenImage.CloneAs<Rgba32>();
        var materials = levels[levelPath];

        Directory.CreateDirectory(DirectoryPath);
        for (int i = 0; i < materials.Length; i++)
        {
            var name = materials[i].Name;
            var (tileX, tileY) = GetPosition(i);
            var startX = (tileX - 1) * Level.TileSize;
            var startY = (tileY - 1) * Level.TileSize;

            // the last row contains the decal colors
            using var preview = new Image<Rgba32>(Width, Height + 1);
            for (int y = 0; y <= Height; y++)
            for (int x = 0; x < Width; x++)
                preview[x, y] = y == Height ? source[x, 0] : source[startX + x, startY + y];

            var fileName = GetFileName(name);
            preview.SaveAsPng(Path.Combine(DirectoryPath, fileName));

            lock (indexLock)
            {
                GetIndex()[name] = new IndexEntry(fileName, hashes[name], DateTime.UtcNow);
                FinishedCount++;
            }
        }

        lock (indexLock)
        {
            File.WriteAllText(IndexPath, JsonSerializer.Serialize(GetIndex(), new JsonSerializerOptions() { WriteIndented = true }));
            Revision++;
        }
    }

    // some materials only differ by characters that can't be used in a file name
    private static string GetFileName(string material)
    {
        var name = string.Concat(material.Select(x => char.IsAsciiLetterOrDigit(x) || x is ' ' or '-' ? x : '_'));
        return $"{name}_{Hash(material)[..6]}.png";
    }

    private static string Hash(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

    private static Dictionary<string, IndexEntry> GetIndex()
    {
        if (index is not null) return index;

        try
        {
            if (File.Exists(IndexPath))
                index = JsonSerializer.Deserialize<Dictionary<string, IndexEntry>>(File.ReadAllText(IndexPath));
        }
        catch (Exception e)
        {
            Log.Warning("Could not read material preview index: {Message}", e.Message);
        }

        return index ??= [];
    }

    /// <summary>
    /// Get the image of a material preview.
    /// </summary>
    /// <returns>The path of the image, or null if it wasn't rendered yet.</returns>
    public static string? GetPreviewPath(string material)
    {
        lock (indexLock)
        {
            if (!GetIndex().TryGetValue(material, out var entry)) return null;
            var path = Path.Combine(DirectoryPath, entry.File);
            return File.Exists(path) ? path : null;
        }
    }

    /// <summary>
    /// List the materials that weren't rendered since they were added or changed.
    /// </summary>
    public static List<MaterialInfo> GetOutdated()
    {
        var current = GetHashes();
        lock (indexLock)
        {
            return RainEd.Instance.MaterialDatabase.Materials
                .Where(x => !GetIndex().TryGetValue(x.Name, out var entry) || entry.Hash != current[x.Name] || !File.Exists(Path.Combine(DirectoryPath, entry.File)))
                .ToList();
        }
    }

    /// <summary>
    /// Get a hash of the definition and the images of each material.
    /// </summary>
    private static Dictionary<string, string> GetHashes()
    {
        var definitions = new Dictionary<string, string>();
        var initFile = AssetPacks.GetFilePath("Materials", "Init.txt");
        if (File.Exists(initFile))
        {
            foreach (var line in File.ReadLines(initFile))
            {
                if (AssetPacks.GetAssetName(line) is string name)
                    definitions[name] = line.Trim();
            }
        }

        var files = AssetPacks.GetFiles("Materials").Select(x => new FileInfo(x)).OrderBy(x => x.Name, StringComparer.Ordinal).ToArray();
        var hashes = new Dictionary<string, string>();

        foreach (var material in RainEd.Instance.MaterialDatabase.Materials)
        {
            var data = new StringBuilder();
            data.Append(Version).Append('\n').Append(definitions.GetValueOrDefault(material.Name, "")).Append('\n');

            foreach (var file in files)
            {
                if (file.Name.StartsWith(material.Name, StringComparison.OrdinalIgnoreCase))
                    data.Append(file.Name).Append(file.Length).Append('/').Append(file.LastWriteTimeUtc.Ticks).Append('\n');
            }

            hashes[material.Name] = Hash(data.ToString());
        }

        return hashes;
    }
}
