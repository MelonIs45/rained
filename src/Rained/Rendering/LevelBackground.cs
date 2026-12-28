using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;
using Raylib_cs;
using Rained.EditorGui;
using Rained.LevelData;
namespace Rained.Rendering;

enum BackgroundImageMode
{
    Fit, Cover, Stretch, PixelPerTile
}

/// <summary>
/// An image shown behind a level in the editor, i.e. a sketch that is being traced.
/// </summary>
class LevelBackground : IDisposable
{
    public class Settings
    {
        public string ImagePath { get; set; } = "";
        public bool Visible { get; set; } = true;
        public BackgroundImageMode Mode { get; set; } = BackgroundImageMode.Fit;
        public float Scale { get; set; } = 1f;
        public float Opacity { get; set; } = 1f;

        /// <summary>
        /// Offset from the center of the level, in tiles.
        /// </summary>
        public float OffsetX { get; set; } = 0f;
        public float OffsetY { get; set; } = 0f;
    }

    public Settings Options { get; private set; } = new();

    private RlManaged.Texture2D? texture = null;
    private string loadedPath = "";
    public string? ErrorMessage { get; private set; } = null;
    public Vector2 ImageSize => texture is null ? Vector2.Zero : new Vector2(texture.Width, texture.Height);

    public void Dispose()
    {
        texture?.Dispose();
        texture = null;
        loadedPath = "";
    }

    private void UpdateTexture()
    {
        if (loadedPath == Options.ImagePath) return;

        Dispose();
        loadedPath = Options.ImagePath;
        ErrorMessage = null;
        if (loadedPath == "") return;

        try
        {
            if (!File.Exists(loadedPath))
            {
                ErrorMessage = "The image file does not exist.";
                return;
            }

            using var image = RlManaged.Image.Load(loadedPath);
            if (!Raylib.IsImageReady(image))
            {
                ErrorMessage = "Could not read the image file.";
                return;
            }

            texture = RlManaged.Texture2D.LoadFromImage(image);
        }
        catch (Exception e)
        {
            Log.Error("Could not load background image {Path}:\n{Error}", loadedPath, e);
            ErrorMessage = "Could not load the image.";
        }
    }

    /// <summary>
    /// Draw the background of the level that is currently open.
    /// </summary>
    public static void DrawCurrent()
    {
        var tab = RainEd.Instance.CurrentTab!;
        var levelSize = new Vector2(tab.Level.Width, tab.Level.Height) * Level.TileSize;
        Raylib.DrawRectangle(0, 0, (int)levelSize.X, (int)levelSize.Y, LevelWindow.BackgroundColor);
        tab.Background.Draw(levelSize);
    }

    private void Draw(Vector2 levelSize)
    {
        if (!Options.Visible) return;

        UpdateTexture();
        if (texture is null) return;

        var ratio = levelSize / ImageSize;
        var scale = Options.Scale * Options.Mode switch
        {
            BackgroundImageMode.Fit => new Vector2(Math.Min(ratio.X, ratio.Y)),
            BackgroundImageMode.Cover => new Vector2(Math.Max(ratio.X, ratio.Y)),
            BackgroundImageMode.Stretch => ratio,
            BackgroundImageMode.PixelPerTile => new Vector2(Level.TileSize),
            _ => throw new Exception("Invalid background image mode")
        };

        if (scale.X <= 0f || scale.Y <= 0f) return;

        var size = ImageSize * scale;
        var min = (levelSize - size) / 2f + new Vector2(Options.OffsetX, Options.OffsetY) * Level.TileSize;

        // cut off the parts that are outside of the level
        var clipMin = Vector2.Max(min, Vector2.Zero);
        var clipMax = Vector2.Min(min + size, levelSize);
        if (clipMin.X >= clipMax.X || clipMin.Y >= clipMax.Y) return;

        var srcMin = (clipMin - min) / scale;
        var srcSize = (clipMax - clipMin) / scale;

        texture.GlibTexture.FilterMode = Options.Mode == BackgroundImageMode.PixelPerTile
            ? Glib.TextureFilterMode.Nearest
            : Glib.TextureFilterMode.Linear;

        Raylib.DrawTexturePro(
            texture,
            new Rectangle(srcMin.X, srcMin.Y, srcSize.X, srcSize.Y),
            new Rectangle(clipMin.X, clipMin.Y, clipMax.X - clipMin.X, clipMax.Y - clipMin.Y),
            Vector2.Zero, 0f,
            new Color(255, 255, 255, (int)(Math.Clamp(Options.Opacity, 0f, 1f) * 255f))
        );
    }

    #region Storage

    // the settings are not part of the level file, since the image only exists
    // on the user's computer and other editors wouldn't know what to do with it.
    private static readonly JsonSerializerOptions jsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    private static string StoragePath => Path.Combine(Boot.ConfigPath, "level-backgrounds.json");

    private static Dictionary<string, Settings> ReadStorage()
    {
        if (!File.Exists(StoragePath)) return [];
        return JsonSerializer.Deserialize<Dictionary<string, Settings>>(File.ReadAllText(StoragePath), jsonOptions) ?? [];
    }

    /// <summary>
    /// Load the settings that were stored for a level.
    /// </summary>
    public void Load(string levelPath)
    {
        if (string.IsNullOrWhiteSpace(levelPath)) return;

        try
        {
            if (ReadStorage().TryGetValue(Path.GetFullPath(levelPath), out var settings))
                Options = settings;
        }
        catch (Exception e)
        {
            Log.Warning("Could not read level backgrounds: {Message}", e.Message);
        }
    }

    /// <summary>
    /// Store the settings for a level. Does nothing if the level was not saved to a file yet.
    /// </summary>
    public void Store(string levelPath)
    {
        if (string.IsNullOrWhiteSpace(levelPath)) return;

        try
        {
            var storage = ReadStorage();
            levelPath = Path.GetFullPath(levelPath);

            if (Options.ImagePath == "")
            {
                if (!storage.Remove(levelPath)) return;
            }
            else
            {
                storage[levelPath] = Options;
            }

            File.WriteAllText(StoragePath, JsonSerializer.Serialize(storage, jsonOptions));
        }
        catch (Exception e)
        {
            Log.Warning("Could not store level background: {Message}", e.Message);
        }
    }

    #endregion
}
