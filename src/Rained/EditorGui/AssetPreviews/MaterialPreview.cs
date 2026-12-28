namespace Rained.EditorGui.AssetPreviews;
using System.Numerics;
using ImGuiNET;
using Raylib_cs;
using Rained.Drizzle;

class MaterialPreview : IDisposable
{
    private RlManaged.Texture2D? _loadedMatPreview;
    private string? _activeMatPreview = null;

    // for previews that were rendered on this computer. these have the palette applied to them.
    private bool _isRender = false;
    private int _revision = 0;
    private RlManaged.RenderTexture2D? _coloredPreview = null;
    private (int, int, float, int)? _paletteState = null;

    public void Dispose()
    {
        _loadedMatPreview?.Dispose();
        _loadedMatPreview = null;
        _coloredPreview?.Dispose();
        _coloredPreview = null;
        _activeMatPreview = null;
    }

    public void RenderPreviewTooltip(string materialName)
    {
        if (_activeMatPreview != materialName || _revision != MaterialPreviewRenderer.Revision)
        {
            _activeMatPreview = materialName;
            _revision = MaterialPreviewRenderer.Revision;
            _paletteState = null;

            var renderPath = MaterialPreviewRenderer.GetPreviewPath(materialName);
            _isRender = renderPath is not null;

            _loadedMatPreview?.Dispose();
            _loadedMatPreview = RlManaged.Texture2D.Load(renderPath ?? Path.Combine(Boot.AssetsPath, "mat-previews", materialName + ".png"));
        }

        if (_loadedMatPreview is null || !Raylib.IsTextureReady(_loadedMatPreview)) return;

        if (_isRender)
        {
            UpdateColoredPreview();
            var size = new Vector2(MaterialPreviewRenderer.Width, MaterialPreviewRenderer.Height) * Boot.PixelIconScale;
            SetTooltipPosition(size);
            ImGui.BeginTooltip();
            ImGuiExt.ImageRenderTextureScaled(_coloredPreview!, new Vector2(Boot.PixelIconScale, Boot.PixelIconScale));
            ImGui.EndTooltip();
        }
        else
        {
            ImGui.BeginTooltip();
            ImGuiExt.ImageSize(_loadedMatPreview, _loadedMatPreview.Width * Boot.PixelIconScale, _loadedMatPreview.Height * Boot.PixelIconScale);
            ImGui.EndTooltip();
        }
    }

    /// <summary>
    /// Place the tooltip next to the list, so that it doesn't cover the names of the materials.
    /// </summary>
    private static void SetTooltipPosition(Vector2 size)
    {
        size += ImGui.GetStyle().WindowPadding * 2f;
        var viewport = ImGui.GetMainViewport();
        var windowLeft = ImGui.GetWindowPos().X;
        var windowRight = windowLeft + ImGui.GetWindowWidth();

        float x;
        if (windowLeft - size.X >= viewport.Pos.X)
            x = windowLeft - size.X;
        else if (windowRight + size.X <= viewport.Pos.X + viewport.Size.X)
            x = windowRight;
        else
            return;

        var maxY = Math.Max(viewport.Pos.Y, viewport.Pos.Y + viewport.Size.Y - size.Y);
        ImGui.SetNextWindowPos(new Vector2(x, Math.Clamp(ImGui.GetMousePos().Y - size.Y / 2f, viewport.Pos.Y, maxY)));
    }

    private void UpdateColoredPreview()
    {
        var palette = RainEd.Instance.LevelView.Renderer.Palette;
        if (_paletteState == palette.State) return;
        _paletteState = palette.State;

        _coloredPreview ??= RlManaged.RenderTexture2D.Load(MaterialPreviewRenderer.Width, MaterialPreviewRenderer.Height);
        _loadedMatPreview!.GlibTexture.FilterMode = Glib.TextureFilterMode.Nearest;

        var rect = new Rectangle(0f, 0f, MaterialPreviewRenderer.Width, MaterialPreviewRenderer.Height);
        Raylib.BeginTextureMode(_coloredPreview);
        Raylib.ClearBackground(Color.Black);
        palette.BeginLevelColorsShaderMode();
        Raylib.DrawTexturePro(_loadedMatPreview, rect, rect, Vector2.Zero, 0f, Color.White);
        Raylib.EndShaderMode();
        Raylib.EndTextureMode();
    }
}
