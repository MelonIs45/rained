using ImGuiNET;
using Rained.LevelData.FileFormats;
namespace Rained.EditorGui;

static class LevelLoadFailedWindow
{
    public const string WindowName = "Unrecognized Assets";
    public static bool IsWindowOpen = false;

    public static LevelLoadResult? LoadResult = null;

    public static Action? LoadAnywayCallback = null;

    private static string levelName = "";
    private static readonly Queue<Action> queue = [];

    /// <summary>
    /// Ask the user if a level should be opened. If this is already being asked for another level,
    /// it will show up after that one.
    /// </summary>
    public static void Show(LevelLoadResult loadResult, string filePath, Action loadAnywayCallback)
    {
        queue.Enqueue(() =>
        {
            LoadResult = loadResult;
            LoadAnywayCallback = loadAnywayCallback;
            levelName = Path.GetFileName(filePath);
            IsWindowOpen = true;
        });
    }

    public static void ShowWindow()
    {
        // prevent both windows from showing up simultaneously
        if (!IsWindowOpen && !ImGui.IsPopupOpen(WindowName) && !EmergencySaveWindow.IsWindowOpen && !InitErrorsWindow.IsWindowOpen
            && queue.TryDequeue(out var showNext))
        {
            showNext();
        }

        if (!ImGui.IsPopupOpen(WindowName) && IsWindowOpen)
        {
            ImGui.OpenPopup(WindowName);

            // center popup modal
            ImGuiExt.CenterNextWindow(ImGuiCond.Appearing);
        }

        if (ImGui.BeginPopupModal(WindowName, ref IsWindowOpen, ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoSavedSettings))
        {
            ImGui.PushTextWrapPos(ImGui.GetFontSize() * 35f);
            ImGui.TextUnformatted(levelName);
            ImGui.TextWrapped("The level contains unrecognized assets. Trying to load the level in this state will have the asset instances removed.");

            // show unknown props
            if (LoadResult!.UnrecognizedProps.Length > 0)
            {
                ImGui.SeparatorText("Unrecognized Props");
                foreach (var name in LoadResult.UnrecognizedProps)
                {
                    ImGui.BulletText(name);
                }
            }

            // show unknown tiles
            if (LoadResult!.UnrecognizedTiles.Length > 0)
            {
                ImGui.SeparatorText("Unrecognized Tiles");
                foreach (var name in LoadResult.UnrecognizedTiles)
                {
                    ImGui.BulletText(name);
                }
            }

            // show unknown materials
            if (LoadResult!.UnrecognizedMaterials.Length > 0)
            {
                ImGui.SeparatorText("Unrecognized Materials");
                foreach (var name in LoadResult.UnrecognizedMaterials)
                {
                    ImGui.BulletText(name);
                }
            }

            // show unknown effects
            if (LoadResult!.UnrecognizedEffects.Length > 0)
            {
                ImGui.SeparatorText("Unrecognized Effects");
                foreach (var name in LoadResult.UnrecognizedEffects)
                {
                    ImGui.BulletText(name);
                }
            }

            if (LoadResult!.UnrecognizedTiles.Length > 0)
            {
                ImGui.TextWrapped("You will need to turn off \"Optimized Tile Previews\" to see the bodies of the affected tiles.");
            }

            ImGui.PopTextWrapPos();
            ImGui.Separator();

            if (ImGui.Button("Load anyway", StandardPopupButtons.ButtonSize))
            {
                LoadAnywayCallback?.Invoke();

                ImGui.CloseCurrentPopup();
                IsWindowOpen = false;
            }

            ImGui.SameLine();
            if (ImGui.Button("Cancel", StandardPopupButtons.ButtonSize))
            {
                ImGui.CloseCurrentPopup();
                IsWindowOpen = false;
            }

            ImGui.EndPopup();
        }
        else
        {
            LoadResult = null;
        }
    }
}