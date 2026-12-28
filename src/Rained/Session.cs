using System.Numerics;
using System.Text.Encodings.Web;
using System.Text.Json;
using Rained.EditorGui;
namespace Rained;

/// <summary>
/// The levels that are open. It is saved to a file, so that they can be
/// reopened the next time Rained starts.
/// </summary>
class Session
{
    public class GroupEntry
    {
        public string Name { get; set; } = "";
        public Vector3 Color { get; set; }
        public bool Collapsed { get; set; }
    }

    public class LevelEntry
    {
        public string FilePath { get; set; } = "";
        public int? Group { get; set; }
        public Vector3? Color { get; set; }

        public Vector2 ViewOffset { get; set; }
        public float ViewZoom { get; set; } = 1f;
        public float ZoomSteps { get; set; }
        public int WorkLayer { get; set; }

        /// <summary>
        /// Apply everything except for the group to an opened level.
        /// </summary>
        public void Apply(LevelTab tab)
        {
            tab.Color = Color;
            tab.WorkLayer = Math.Clamp(WorkLayer, 0, LevelData.Level.LayerCount - 1);

            if (float.IsFinite(ViewZoom) && ViewZoom > 0f)
            {
                tab.ViewOffset = ViewOffset;
                tab.ViewZoom = ViewZoom;
                tab.ZoomSteps = ZoomSteps;
            }
        }
    }

    public List<GroupEntry> Groups { get; set; } = [];
    public List<LevelEntry> Levels { get; set; } = [];

    /// <summary>
    /// Index of the level that was being edited, or -1 if it was the home tab.
    /// </summary>
    public int ActiveLevel { get; set; } = -1;

    private static readonly JsonSerializerOptions jsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        WriteIndented = true,
        IncludeFields = true // for vectors
    };

    public Session() {}

    /// <param name="tabs">The levels, in the order that they are displayed.</param>
    /// <param name="active">The level that is being edited.</param>
    public Session(IEnumerable<LevelTab> tabs, LevelTab? active)
    {
        List<LevelTabGroup> groups = [];

        foreach (var tab in tabs)
        {
            // levels that were never saved can't be reopened, and there is a
            // separate prompt for emergency saves.
            if (tab.IsTemporaryFile) continue;

            if (tab.Group is not null && !groups.Contains(tab.Group))
            {
                groups.Add(tab.Group);
                Groups.Add(new GroupEntry()
                {
                    Name = tab.Group.Name,
                    Color = tab.Group.Color,
                    Collapsed = tab.Group.Collapsed
                });
            }

            if (tab == active)
                ActiveLevel = Levels.Count;

            Levels.Add(new LevelEntry()
            {
                FilePath = Path.GetFullPath(tab.FilePath),
                Group = tab.Group is null ? null : groups.IndexOf(tab.Group),
                Color = tab.Color,
                ViewOffset = tab.ViewOffset,
                ViewZoom = tab.ViewZoom,
                ZoomSteps = tab.ZoomSteps,
                WorkLayer = tab.WorkLayer
            });
        }
    }

    public void SaveToFile(string filePath)
    {
        // write to another file first, so that the old one stays intact if this is interrupted
        var tempPath = filePath + ".tmp";
        File.WriteAllText(tempPath, JsonSerializer.Serialize(this, jsonOptions));
        File.Move(tempPath, filePath, true);
    }

    public static Session? LoadFromFile(string filePath)
        => JsonSerializer.Deserialize<Session>(File.ReadAllText(filePath), jsonOptions);
}
