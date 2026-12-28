using System.Diagnostics;
using ImGuiNET;
using Rained.Assets;
using Rained.Drizzle;
namespace Rained.EditorGui;

static class MaterialPreviewWindow
{
    private const string WindowName = "Material Previews";
    private static bool shouldOpen = false;
    private static List<MaterialInfo> outdated = [];
    private static MaterialPreviewRenderer? renderer = null;
    private static readonly Stopwatch stopwatch = new();
    private static int threadCount = Math.Clamp(Environment.ProcessorCount / 2, 1, 4);

    public static void OpenWindow()
    {
        shouldOpen = true;
        renderer = null;
    }

    public static void ShowWindow()
    {
        if (shouldOpen)
        {
            shouldOpen = false;
            UpdateOutdated();
            ImGui.OpenPopup(WindowName);
            ImGuiExt.CenterNextWindow(ImGuiCond.Appearing);
        }

        if (!ImGui.BeginPopupModal(WindowName, ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoSavedSettings)) return;

        RainEd.Instance.IsLevelLocked = true;
        var isRendering = renderer is not null && !renderer.Task.IsCompleted;
        var total = RainEd.Instance.MaterialDatabase.Materials.Length;

        ImGui.PushTextWrapPos(ImGui.GetFontSize() * 28f);
        ImGui.TextWrapped("Render a preview of each material, which is shown when hovering over it in the material selector. The colors depend on the palette that is set in View > Palettes.");
        ImGui.PopTextWrapPos();
        ImGui.Separator();

        if (isRendering)
        {
            RainEd.Instance.RequestAnimationFrame(10f);
            ImGui.ProgressBar(renderer!.Progress, new System.Numerics.Vector2(ImGui.GetFontSize() * 28f, 0f));
            ImGui.TextUnformatted(renderer.IsCancelled ? "Cancelling..." : $"{renderer.FinishedCount} of {renderer.TotalCount} materials rendered");
            ImGui.TextUnformatted(stopwatch.Elapsed.ToString(@"mm\:ss", Boot.UserCulture));
        }
        else
        {
            if (stopwatch.IsRunning)
            {
                // finished just now
                stopwatch.Stop();
                UpdateOutdated();
            }

            if (renderer?.Error is not null)
                ImGui.TextUnformatted("An error occured!\nCheck the log file for more info.");

            ImGui.TextUnformatted(outdated.Count == 0
                ? $"All {total} previews are up to date."
                : $"{outdated.Count} of {total} materials are new or have changed.");

            ImGui.SetNextItemWidth(ImGui.GetFontSize() * 6f);
            ImGui.InputInt("Threads", ref threadCount);
            threadCount = Math.Max(threadCount, 1);
            ImGui.SetItemTooltip("Higher values make it faster, but require more CPU cores and RAM.");
        }

        ImGui.Separator();
        ImGui.BeginDisabled(isRendering);

        ImGui.BeginDisabled(outdated.Count == 0);
        if (ImGui.Button("Render Changed"))
            Start(outdated);
        ImGui.EndDisabled();

        ImGui.SameLine();
        if (ImGui.Button("Render All"))
            Start(RainEd.Instance.MaterialDatabase.Materials);
        ImGui.SetItemTooltip("Use this if you changed the tiles that are used by\nmaterials such as Trash or Random Machines.");

        ImGui.EndDisabled();
        ImGui.SameLine();

        if (isRendering)
        {
            ImGui.BeginDisabled(renderer!.IsCancelled);
            if (ImGui.Button("Cancel", StandardPopupButtons.ButtonSize))
                renderer.Cancel();
            ImGui.EndDisabled();
        }
        else if (ImGui.Button("Close", StandardPopupButtons.ButtonSize))
        {
            renderer = null;
            ImGui.CloseCurrentPopup();
        }

        ImGui.EndPopup();
    }

    private static void Start(IEnumerable<MaterialInfo> materials)
    {
        try
        {
            renderer = new MaterialPreviewRenderer([..materials], threadCount);
            stopwatch.Restart();
        }
        catch (Exception e)
        {
            Log.UserLogger.Error("Could not render material previews:\n{Error}", e);
            EditorWindow.ShowNotification("Could not render material previews");
        }
    }

    private static void UpdateOutdated()
    {
        try
        {
            outdated = MaterialPreviewRenderer.GetOutdated();
        }
        catch (Exception e)
        {
            Log.Error("Could not check material previews:\n{Error}", e);
            outdated = [..RainEd.Instance.MaterialDatabase.Materials];
        }
    }
}
