using System.Numerics;
using ImGuiNET;
namespace Rained.EditorGui;

/// <summary>
/// A group of level tabs. The name is optional.
/// </summary>
class LevelTabGroup(string name, Vector3 color)
{
    private static int nextId = 0;

    public readonly int ID = nextId++;
    public string Name = name;
    public Vector3 Color = color;
    public bool Collapsed = false;
}

/// <summary>
/// Handles the order, groups and colors of the level tabs.
/// </summary>
static class LevelTabBar
{
    private const string PayloadType = "LEVEL_TAB";

    private static readonly Vector3[] Colors = [
        new(0.90f, 0.30f, 0.30f),
        new(0.95f, 0.55f, 0.20f),
        new(0.85f, 0.75f, 0.20f),
        new(0.35f, 0.75f, 0.35f),
        new(0.20f, 0.70f, 0.75f),
        new(0.30f, 0.50f, 0.95f),
        new(0.65f, 0.40f, 0.90f),
        new(0.90f, 0.45f, 0.75f),
    ];

    /// <summary>
    /// The tabs in the order that they are displayed. This is separate from RainEd.Tabs,
    /// so that scripts aren't affected by the order.
    /// </summary>
    private static readonly List<LevelTab> tabs = [];
    private static LevelTab? draggedTab = null;
    private static LevelTabGroup? shownGroup = null;
    private static int pushedColors = 0;
    private static int groupCounter = 0;
    private static bool orderChanged = false;

    /// <summary>
    /// Must be called before beginning the tab bar.
    /// </summary>
    /// <param name="flags">Flags for the tab bar.</param>
    public static void Begin(ref ImGuiTabBarFlags flags)
    {
        // imgui keeps its own order of the tabs, and only changes it to the order of submission
        // when a tab was added or when this flag was toggled.
        if (orderChanged)
        {
            orderChanged = false;
            flags |= ImGuiTabBarFlags.Reorderable;
        }

        shownGroup = null;
    }

    /// <summary>
    /// Get the open tabs in the order that they should be submitted.
    /// </summary>
    public static LevelTab[] GetTabs()
    {
        var openTabs = RainEd.Instance.Tabs;
        tabs.RemoveAll(x => !openTabs.Contains(x));
        foreach (var tab in openTabs)
        {
            if (!tabs.Contains(tab)) tabs.Add(tab);
        }

        return [..tabs];
    }

    /// <summary>
    /// Must be called before the item of a tab is submitted. Shows the header of its group if needed.
    /// </summary>
    /// <returns>False if the tab is hidden, because its group is collapsed.</returns>
    public static bool BeginTab(LevelTab tab)
    {
        if (tab.Group is not null && tab.Group != shownGroup && HasHeader(tab.Group))
            ShowGroupHeader(tab.Group);
        shownGroup = tab.Group;

        // the active tab always stays visible
        if (tab.Group is not null && tab.Group.Collapsed && tab != RainEd.Instance.CurrentTab)
            return false;

        PushColor(tab.Color ?? tab.Group?.Color);
        return true;
    }

    /// <summary>
    /// Must be called right after the item of a tab was submitted.
    /// </summary>
    /// <returns>True if the user requested to close the tab.</returns>
    public static bool EndTab(LevelTab tab)
    {
        PopColor();

        var close = false;
        var rectMin = ImGui.GetItemRectMin();
        var rectMax = ImGui.GetItemRectMax();

        if (ImGui.BeginDragDropSource())
        {
            draggedTab = tab;
            ImGui.SetDragDropPayload(PayloadType, 0, 0);
            ImGui.TextUnformatted(tab.Name);
            ImGui.EndDragDropSource();
        }

        if (ImGui.BeginDragDropTarget())
        {
            // drop near the edge to move, and in the middle to group
            var t = (ImGui.GetMousePos().X - rectMin.X) / Math.Max(rectMax.X - rectMin.X, 1f);
            var side = t < 0.25f ? -1 : t > 0.75f ? 1 : 0;

            if (AcceptTab(out var dropped) && dropped != tab)
            {
                var drawList = ImGui.GetForegroundDrawList();
                var color = ImGui.GetColorU32(ImGuiCol.DragDropTarget);

                if (side == 0)
                    drawList.AddRect(rectMin, rectMax, color, 0f, ImDrawFlags.None, 2f);
                else
                {
                    var x = side < 0 ? rectMin.X : rectMax.X;
                    drawList.AddLine(new Vector2(x, rectMin.Y), new Vector2(x, rectMax.Y), color, 3f);
                }

                if (ImGui.IsMouseReleased(ImGuiMouseButton.Left))
                {
                    if (side == 0)
                        GroupTabs(tab, dropped);
                    else
                        MoveTab(dropped, tab, side > 0);
                }
            }

            ImGui.EndDragDropTarget();
        }

        if (ImGui.BeginPopupContextItem("TabContext" + tab.ID))
        {
            if (ImGui.BeginMenu("Add to Group"))
            {
                if (ImGui.MenuItem("New Group"))
                {
                    tab.Group = CreateGroup();
                    Normalize();
                }

                var groups = GetGroups();
                if (groups.Length > 0) ImGui.Separator();
                foreach (var group in groups)
                {
                    var size = ImGui.GetTextLineHeight();
                    ImGui.ColorButton("##Color" + group.ID, new Vector4(group.Color, 1f), ImGuiColorEditFlags.NoTooltip | ImGuiColorEditFlags.NoDragDrop, new Vector2(size, size));
                    ImGui.SameLine();

                    var name = string.IsNullOrWhiteSpace(group.Name) ? GetLevelNames(tabs.Where(x => x.Group == group), ", ", 3) : group.Name;
                    if (ImGui.MenuItem($"{name}###Group{group.ID}", null, tab.Group == group))
                    {
                        tab.Group = group;
                        Normalize();
                    }
                }

                ImGui.EndMenu();
            }

            if (ImGui.MenuItem("Remove from Group", tab.Group is not null))
                RemoveFromGroup(tab);

            if (tab.Group is not null)
            {
                if (ImGui.MenuItem(tab.Group.Collapsed ? "Expand Group" : "Collapse Group"))
                    tab.Group.Collapsed = !tab.Group.Collapsed;

                if (ImGui.BeginMenu("Edit Group"))
                {
                    GroupMenu(tab.Group);
                    ImGui.EndMenu();
                }

                ImGui.Separator();
            }

            if (ImGui.BeginMenu("Color"))
            {
                if (ImGui.MenuItem("Default", null, tab.Color is null))
                    tab.Color = null;

                var color = tab.Color ?? tab.Group?.Color ?? Colors[5];
                if (ColorPicker(ref color))
                    tab.Color = color;

                ImGui.EndMenu();
            }

            ImGui.Separator();
            if (ImGui.MenuItem("Close"))
                close = true;

            ImGui.EndPopup();
        }

        return close;
    }

    private static void ShowGroupHeader(LevelTabGroup group)
    {
        var hidden = tabs.Where(x => x.Group == group && group.Collapsed && x != RainEd.Instance.CurrentTab).ToArray();
        var label = (group.Name.Trim() + (hidden.Length > 0 ? $" +{hidden.Length}" : "")).Trim();
        if (label.Length == 0) label = "+";

        PushColor(group.Color, true);
        var clicked = ImGui.TabItemButton($"{label}###TabGroup{group.ID}");
        PopColor();

        if (hidden.Length > 0)
            ImGui.SetItemTooltip(GetLevelNames(hidden, "\n", 20).Replace("%", "%%"));

        if (clicked)
            group.Collapsed = !group.Collapsed;

        if (ImGui.BeginDragDropTarget())
        {
            if (AcceptTab(out var dropped))
            {
                ImGui.GetForegroundDrawList().AddRect(
                    ImGui.GetItemRectMin(), ImGui.GetItemRectMax(),
                    ImGui.GetColorU32(ImGuiCol.DragDropTarget), 0f, ImDrawFlags.None, 2f
                );

                if (ImGui.IsMouseReleased(ImGuiMouseButton.Left))
                {
                    dropped.Group = group;
                    Normalize();
                }
            }

            ImGui.EndDragDropTarget();
        }

        if (ImGui.BeginPopupContextItem(GetGroupPopupName(group)))
        {
            GroupMenu(group);
            ImGui.EndPopup();
        }
    }

    private static string GetGroupPopupName(LevelTabGroup group) => "GroupContext" + group.ID;

    /// <summary>
    /// Whether the group has its own tab. Otherwise, it is only shown by the color of its levels.
    /// </summary>
    private static bool HasHeader(LevelTabGroup group)
        => group.Collapsed || !string.IsNullOrWhiteSpace(group.Name)
            // the name may be empty for a moment while the user is changing it
            || ImGui.IsPopupOpen(GetGroupPopupName(group));

    private static void GroupMenu(LevelTabGroup group)
    {
        if (ImGui.IsWindowAppearing())
            ImGui.SetKeyboardFocusHere();

        ImGui.SetNextItemWidth(ImGui.GetTextLineHeight() * 12f);
        if (ImGui.InputText("Name", ref group.Name, 64, ImGuiInputTextFlags.EnterReturnsTrue | ImGuiInputTextFlags.AutoSelectAll))
            ImGui.CloseCurrentPopup();

        ColorPicker(ref group.Color);
        ImGui.Separator();

        if (ImGui.MenuItem(group.Collapsed ? "Expand" : "Collapse"))
            group.Collapsed = !group.Collapsed;

        if (ImGui.MenuItem("Ungroup"))
        {
            foreach (var tab in tabs)
            {
                if (tab.Group == group) tab.Group = null;
            }
        }

        if (ImGui.MenuItem("Close Levels"))
            _ = EditorWindow.CloseTabs([..tabs.Where(x => x.Group == group)]);
    }

    private static bool AcceptTab(out LevelTab tab)
    {
        tab = null!;

        unsafe
        {
            var flags = ImGuiDragDropFlags.AcceptBeforeDelivery | ImGuiDragDropFlags.AcceptNoDrawDefaultRect;
            if (ImGui.AcceptDragDropPayload(PayloadType, flags).NativePtr == null) return false;
        }

        if (draggedTab is null || !tabs.Contains(draggedTab)) return false;
        tab = draggedTab;
        return true;
    }

    private static bool ColorPicker(ref Vector3 color)
    {
        var changed = false;

        for (int i = 0; i < Colors.Length; i++)
        {
            if (i > 0) ImGui.SameLine();
            if (ImGui.ColorButton("##" + i, new Vector4(Colors[i], 1f), ImGuiColorEditFlags.NoTooltip | ImGuiColorEditFlags.NoDragDrop))
            {
                color = Colors[i];
                changed = true;
            }
        }

        ImGui.SetNextItemWidth(ImGui.GetTextLineHeight() * 12f);
        changed |= ImGui.ColorEdit3("Color", ref color);
        return changed;
    }

    private static void PushColor(Vector3? color, bool header = false)
    {
        pushedColors = 0;
        if (color is null) return;

        // blend with the color of the window, so that the text is readable with light and dark themes
        var bg = ImGui.GetStyle().Colors[(int)ImGuiCol.WindowBg];
        var background = new Vector3(bg.X, bg.Y, bg.Z);

        void Push(ImGuiCol idx, float amount)
        {
            ImGui.PushStyleColor(idx, new Vector4(Vector3.Lerp(background, color.Value, amount), 1f));
            pushedColors++;
        }

        Push(ImGuiCol.Tab, header ? 0.65f : 0.3f);
        Push(ImGuiCol.TabHovered, 0.75f);
        Push(ImGuiCol.TabSelected, 0.6f);
        Push(ImGuiCol.TabSelectedOverline, 1f);
    }

    private static void PopColor()
    {
        ImGui.PopStyleColor(pushedColors);
        pushedColors = 0;
    }

    private static string GetLevelNames(IEnumerable<LevelTab> levels, string separator, int max)
    {
        var names = levels.Select(x => x.Name).ToArray();
        return string.Join(separator, names.Take(max)) + (names.Length > max ? separator + "..." : "");
    }

    private static LevelTabGroup[] GetGroups()
        => [..tabs.Select(x => x.Group).OfType<LevelTabGroup>().Distinct()];

    private static LevelTabGroup CreateGroup()
    {
        // use a color that isn't used yet, if there is one
        var used = GetGroups().Select(x => x.Color).ToArray();
        var color = Colors.Where(x => !used.Contains(x)).FirstOrDefault(Colors[groupCounter % Colors.Length]);
        groupCounter++;
        return new LevelTabGroup("", color);
    }

    private static void GroupTabs(LevelTab target, LevelTab tab)
    {
        target.Group ??= CreateGroup();
        MoveTab(tab, target, true);
    }

    private static void RemoveFromGroup(LevelTab tab)
    {
        // place it after the remaining tabs of the group
        var last = tabs.FindLastIndex(x => x.Group == tab.Group && x != tab);
        tab.Group = null;

        if (last >= 0)
        {
            var after = tabs[last];
            tabs.Remove(tab);
            tabs.Insert(tabs.IndexOf(after) + 1, tab);
        }

        Normalize();
    }

    /// <summary>
    /// Move a tab next to another one. It will also be put in the same group.
    /// </summary>
    private static void MoveTab(LevelTab tab, LevelTab target, bool after)
    {
        if (tab == target) return;

        tabs.Remove(tab);
        tabs.Insert(tabs.IndexOf(target) + (after ? 1 : 0), tab);
        tab.Group = target.Group;
        Normalize();
    }

    /// <summary>
    /// Make sure that tabs of the same group are next to each other.
    /// </summary>
    public static void Normalize()
    {
        var sorted = new List<LevelTab>();
        foreach (var tab in GetTabs())
        {
            if (sorted.Contains(tab)) continue;

            if (tab.Group is null)
                sorted.Add(tab);
            else
                sorted.AddRange(tabs.Where(x => x.Group == tab.Group));
        }

        tabs.Clear();
        tabs.AddRange(sorted);
        orderChanged = true;
    }
}
