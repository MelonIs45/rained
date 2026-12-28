using System.Numerics;
using ImGuiNET;
using Rained.Rendering;
namespace Rained.EditorGui;

static class BackgroundImageWindow
{
    public static bool IsWindowOpen = false;

    public static void ShowWindow()
    {
        if (!IsWindowOpen || RainEd.Instance.CurrentTab is not LevelTab tab) return;

        ImGuiExt.CenterNextWindow(ImGuiCond.FirstUseEver);
        if (ImGui.Begin("Background Image", ref IsWindowOpen, ImGuiWindowFlags.AlwaysAutoResize))
        {
            var background = tab.Background;
            var opts = background.Options;
            var store = false;

            // the button also displays the path
            ImGui.BeginChild("Path", new Vector2(ImGui.GetTextLineHeight() * 22f, ImGui.GetFrameHeight()));
            string? path = opts.ImagePath == "" ? null : opts.ImagePath;
            if (FileBrowser.Button("Image", FileBrowser.OpenMode.Read, ref path, SetUpFileBrowser, clearButton: true))
            {
                opts.ImagePath = path ?? "";
                store = true;
            }
            ImGui.EndChild();

            if (background.ErrorMessage is not null)
                ImGui.TextColored(new Vector4(1f, 0.3f, 0.3f, 1f), background.ErrorMessage);

            ImGui.BeginDisabled(opts.ImagePath == "");
            ImGui.PushItemWidth(ImGui.GetTextLineHeight() * 12f);

            var visible = opts.Visible;
            if (ImGui.Checkbox("Visible", ref visible))
            {
                opts.Visible = visible;
                store = true;
            }

            var mode = (int)opts.Mode;
            if (ImGui.Combo("Mode", ref mode, "Fit\0Cover\0Stretch\0One pixel per tile\0"))
            {
                opts.Mode = (BackgroundImageMode)mode;
                store = true;
            }

            var scale = opts.Scale * 100f;
            if (ImGui.DragFloat("Scale", ref scale, 0.5f, 1f, 10000f, "%.1f%%", ImGuiSliderFlags.AlwaysClamp))
                opts.Scale = scale / 100f;
            store |= ImGui.IsItemDeactivatedAfterEdit();

            var offset = new Vector2(opts.OffsetX, opts.OffsetY);
            if (ImGui.DragFloat2("Offset", ref offset, 0.1f, -10000f, 10000f, "%.1f"))
            {
                opts.OffsetX = offset.X;
                opts.OffsetY = offset.Y;
            }
            store |= ImGui.IsItemDeactivatedAfterEdit();
            ImGui.SetItemTooltip("In tiles, from the center of the level");

            var opacity = opts.Opacity * 100f;
            if (ImGui.SliderFloat("Opacity", ref opacity, 0f, 100f, "%.0f%%", ImGuiSliderFlags.AlwaysClamp))
                opts.Opacity = opacity / 100f;
            store |= ImGui.IsItemDeactivatedAfterEdit();

            if (ImGui.Button("Reset"))
            {
                opts.Mode = BackgroundImageMode.Fit;
                opts.Scale = opts.Opacity = 1f;
                opts.OffsetX = opts.OffsetY = 0f;
                store = true;
            }

            ImGui.PopItemWidth();
            ImGui.EndDisabled();
            ImGui.TextDisabled("Only shown in the editor. Remembered for\neach level, but not saved in its file.");

            if (store)
                background.Store(tab.FilePath);
        }
        ImGui.End();
    }

    private static void SetUpFileBrowser(FileBrowser fileBrowser)
    {
        fileBrowser.AddFilter("Image", ".png", ".jpg", ".jpeg", ".bmp");
    }
}
