using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using ICE.Ui.MainUi.MissionPages;
using ICE.Utility_Ex.Sheets;
using Lumina.Excel.Sheets;
using System.Collections.Generic;
using Action = System.Action;

namespace ICE.Ui.MainUi.Settings;

/// <summary>
/// Everything that you can spend things on at the hub. Tabs are on top, and below that is whichever one you picked. <br></br>
/// Also has the pieces that more than one of the tabs use
/// </summary>
internal static class Spending
{
    /// <summary>These used to have their own page in the sidebar. Null = it wasn't one of those</summary>
    public static SpendingTab? OldPage(WindowSelection page) => page switch
    {
        WindowSelection.CreditShopping => SpendingTab.Cosmocredits,
        WindowSelection.GambaShopping => SpendingTab.Gamble,
        WindowSelection.DroneShopping => SpendingTab.Dronebits,
        WindowSelection.MountShopping => SpendingTab.MountTokens,
        _ => null,
    };

    public static void Draw()
    {
        using var colors = Theme_Colors.PushChildBg();

        Panel("Tabs", DrawTabs);

        // Only scrolls if the window is too small for it, the tabs always stay on top
        using var page = ImRaii.Child("##SpendingPage", ImGui.GetContentRegionAvail());
        if (!page.Success)
            return;

        switch (C.SpendingTab)
        {
            case SpendingTab.Cosmocredits: Shop_Credits.Draw(); break;
            case SpendingTab.Gamble: GambaWheel.Draw(); break;
            case SpendingTab.Dronebits: Shop_Dronebit.Draw(); break;
            case SpendingTab.MountTokens: Shop_Tokens.Draw(); break;
        }
    }

    #region Tabs

    private const float TabPadding = 18f;
    private const string DotSpace = "    "; // The dot gets painted on top of these

    private static bool IsOn(SpendingTab tab) => tab switch
    {
        SpendingTab.Cosmocredits => C.BuyItems,
        SpendingTab.Gamble => C.GambaBetweenRuns,
        SpendingTab.Dronebits => C.Cosmodrone_Buy || C.Cosmodrone_Run,
        SpendingTab.MountTokens => C.BookletBuy_Enable || C.PlanetMount_Enable,
        _ => false,
    };

    private static string TabLabel(SpendingTab tab) => DotSpace + (tab == SpendingTab.MountTokens ? "Mount Tokens" : tab.ToString());

    private static void DrawTabs()
    {
        var selected = C.SpendingTab;
        if (IceGui.SegmentedControl("##SpendingTabs", ref selected, TabLabel, TabPadding))
        {
            C.SpendingTab = selected;
            C.SaveDebounced();
        }

        // Filled in = that one is on
        var min = ImGui.GetItemRectMin();
        var max = ImGui.GetItemRectMax();
        var scale = ImGuiHelpers.GlobalScale;
        var radius = 4f * scale;
        var draw = ImGui.GetWindowDrawList();
        var x = min.X;
        foreach (var tab in Enum.GetValues<SpendingTab>())
        {
            var width = ImGui.CalcTextSize(TabLabel(tab)).X + TabPadding * 2f * scale;
            var center = new Vector2(x + TabPadding * scale + radius, (min.Y + max.Y) * 0.5f);
            if (IsOn(tab))
                draw.AddCircleFilled(center, radius, ImGui.GetColorU32(MissionUi.Green));
            else
                draw.AddCircle(center, radius, ImGui.GetColorU32(ImGuiCol.TextDisabled), 0, scale);

            if (ImGui.IsMouseHoveringRect(new Vector2(x, min.Y), new Vector2(x + width, max.Y)) && ImGui.IsWindowHovered())
                ImGui.SetTooltip(IsOn(tab) ? "On" : "Off");
            x += width;
        }
    }

    #endregion

    #region Pieces

    // From the last frame, so the boxes always fit what's in them
    private static readonly Dictionary<string, float> Heights = new();

    /// <summary>A box that's as tall as whatever you put in it</summary>
    /// <param name="width">0 = everything that's left</param>
    public static void Panel(string id, Action draw, float width = 0)
    {
        using var panel = ImRaii.Child($"##Spending{id}", new Vector2(width, Heights.GetValueOrDefault(id, 100f)), true,
            ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse);
        if (!panel.Success)
            return;

        draw();
        Heights[id] = ImGui.GetCursorPosY() - ImGui.GetStyle().ItemSpacing.Y + ImGui.GetStyle().WindowPadding.Y;
    }

    /// <summary>The box on top of the tabs: if it's on, how much you have, and when it goes</summary>
    /// <param name="have">Null = you're not somewhere that has this</param>
    /// <param name="unit">What it's called, ex: "cosmocredits"</param>
    /// <param name="blocked">In case it's not going to go no matter how much you have</param>
    /// <param name="settings">What goes next to it. All of these get their own column if there's room</param>
    public static void Header(string title, bool on, Action<bool> set, string help, int? have, int goAt, string unit, string going, string blocked, params Action[] settings)
    {
        Panel("Header", () =>
        {
            var columns = settings.Length + 1;
            if (ImGui.GetContentRegionAvail().X < columns * 230f * ImGuiHelpers.GlobalScale)
                columns = 1;

            using var table = ImRaii.Table($"##Header{C.SpendingTab}{columns}", columns, ImGuiTableFlags.SizingStretchProp | ImGuiTableFlags.PadOuterX | ImGuiTableFlags.NoSavedSettings);
            if (!table.Success)
                return;
            for (var i = 0; i < columns; i++)
                ImGui.TableSetupColumn($"##{i}", ImGuiTableColumnFlags.WidthStretch, i == 0 ? 1.4f : 1f);

            ImGui.TableNextColumn();
            Toggle(title, on, set, help);
            DrawProgress(on, have, goAt, unit, going, blocked);
            foreach (var setting in settings)
            {
                ImGui.TableNextColumn();
                setting();
            }
        });
    }

    private static void DrawProgress(bool on, int? have, int goAt, string unit, string going, string blocked)
    {
        var dim = ImGui.GetStyle().Colors[(int)ImGuiCol.TextDisabled];
        if (have is not { } amount)
        {
            using var wrapped = ImRaii.TextWrapPos(0f);
            IceGui.Text(dim, blocked);
            return;
        }

        ImGui.TextUnformatted($"{amount:N0} {unit}");
        TextOnRight($"Goes at {goAt:N0}", dim);
        Bar(goAt > 0 ? (float)amount / goAt : 1f, on ? null : dim);

        using var wrap = ImRaii.TextWrapPos(0f);
        if (!on)
            IceGui.Text(dim, "Off, so nothing gets spent");
        else if (blocked.Length > 0)
            IceGui.Text(MissionUi.Orange, blocked);
        else
            IceGui.Text(MissionUi.Green, amount >= goAt ? $"{going} after the next mission" : $"{going} in {goAt - amount:N0} more");
    }

    /// <summary>Thin bar without any text on it, gold once it's full</summary>
    public static void Bar(float fraction, Vector4? color = null)
    {
        using var push = ImRaii.PushColor(ImGuiCol.PlotHistogram, color ?? (fraction >= 1f ? MissionUi.Orange : Theme_Colors.ButtonHovered));
        ImGui.ProgressBar(Math.Clamp(fraction, 0f, 1f), new Vector2(-1f, 8f * ImGuiHelpers.GlobalScale), string.Empty);
    }

    public static void TextOnRight(string text, Vector4 color)
    {
        ImGui.SameLine();
        ImGui.SetCursorPosX(MathF.Max(ImGui.GetCursorPosX(), ImGui.GetCursorPosX() + ImGui.GetContentRegionAvail().X - ImGui.CalcTextSize(text).X));
        IceGui.Text(color, text);
    }

    public static void Toggle(string label, bool on, Action<bool> set, string help = "")
    {
        if (ImGui.Checkbox(label, ref on))
        {
            set(on);
            C.Save();
        }
        if (help.Length > 0)
            IceGui.HelpMarker(help);
    }

    /// <summary>Slider with its label on top, always ends up on a multiple of <paramref name="step"/></summary>
    public static void Slider(string label, int value, int min, int max, int step, Action<int> set, string help = "")
    {
        max = Math.Max(min, max);
        ImGui.TextUnformatted(label);
        if (help.Length > 0)
            IceGui.HelpMarker(help);

        ImGui.SetNextItemWidth(-1f);
        if (ImGui.SliderInt($"##{label}", ref value, min, max, "%d", ImGuiSliderFlags.AlwaysClamp))
        {
            set(Math.Clamp((int)Math.Round(value / (double)step) * step, min, max));
            C.SaveDebounced();
        }
    }

    /// <summary>Needs ctrl held, since there's no undo for these</summary>
    public static bool CtrlButton(string label, string tooltip)
    {
        var clicked = IceGui.Button(label, ImGui.GetIO().KeyCtrl);
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip($"{tooltip}\nHold ctrl to click it");
        return clicked;
    }

    /// <summary>Puts the next thing against the right side, or on a new line if there's no room</summary>
    public static void NextOnRight(float width)
    {
        MissionUi.NextItem(width);
        ImGui.SetCursorPosX(ImGui.GetCursorPosX() + MathF.Max(0f, ImGui.GetContentRegionAvail().X - width));
    }

    /// <summary>Chips where only one can be on. Null = all of them</summary>
    public static void KindChips<T>(ref T? selected, IEnumerable<T> kinds) where T : struct, Enum
    {
        var all = selected == null;
        if (IceGui.ToggleChip("All", ref all))
            selected = null;

        foreach (var kind in kinds)
        {
            var on = EqualityComparer<T?>.Default.Equals(selected, kind);
            if (MissionUi.Chip(kind.ToString(), ref on))
                selected = on ? kind : null;
        }
    }

    /// <summary>Icon + the next thing goes next to it</summary>
    public static void ItemIcon(uint itemId)
    {
        var size = new Vector2(ImGui.GetFrameHeight());
        if (TryGetItem(itemId, out var item) && Svc.Texture.TryGetFromGameIcon((int)item.Icon, out var texture))
            ImGui.Image(texture.GetWrapOrEmpty().Handle, size);
        else
            ImGui.Dummy(size);

        if (ImGui.IsItemHovered())
            ImGui.SetTooltip(ItemName(itemId));
        ImGui.SameLine();
    }

    public static bool TryGetItem(uint itemId, out Item item)
    {
        item = default;
        return ExcelHelper.ItemSheet != null && ExcelHelper.ItemSheet.TryGetRow(itemId, out item);
    }

    private static readonly Dictionary<uint, string> Names = new();

    public static string ItemName(uint itemId)
    {
        if (!Names.TryGetValue(itemId, out var name))
            Names[itemId] = name = TryGetItem(itemId, out var item) ? item.Name.ToString() : $"#{itemId}";
        return name;
    }

    private static readonly Dictionary<uint, (long Until, bool? Unlocked)> Unlocks = new();

    /// <summary>Null = there's nothing to unlock. Only asks the game once a second</summary>
    public static bool? Unlocked(uint itemId)
    {
        var now = Environment.TickCount64;
        if (Unlocks.TryGetValue(itemId, out var known) && now < known.Until)
            return known.Unlocked;

        bool? unlocked = TryGetItem(itemId, out var item) && UnlockState.IsItemUnlockable(item) ? UnlockState.IsItemUnlocked(item) : null;
        Unlocks[itemId] = (now + 1000, unlocked);
        return unlocked;
    }

    #endregion
}
