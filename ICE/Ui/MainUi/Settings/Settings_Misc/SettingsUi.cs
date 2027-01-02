using ChillCore.Gui.Settings;
using Dalamud.Interface;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using ICE.Utilities.ImGuiTools;
using System.Collections.Generic;

namespace ICE.Ui.MainUi.Settings.Settings_Misc;

// Everything on the settings page. ChillCore does the list, the search and the layout, this is just what goes on there
// To add one: put a Toggle/Slider/... into a group on one of the pages. Anything that isn't a normal kind of setting can use SettingEntry.Custom
//
//   General:  OverlayUi.cs, MiscUi.cs
//   Running:  MiscUi.cs, StopWhen.cs, SafetyUi.cs
//   Travel:   TravelSettings.cs, Character_Settings.cs (mounts)
//   Classes:  Character_Settings.cs (crafting + gear), GatheringUi.cs
public static partial class SettingsUi
{
    // Names of the ones that get opened from somewhere else
    public const string StopWhenPage = "Stop When";
    public const string TravelPage = "Getting Around";
    public const string FishingPage = "Fishing";
    public const string GearPage = "Gear & Repair";

    private const string General = "General";
    private const string Running = "Running";
    private const string Travel = "Travel";
    private const string Classes = "Classes";
    private const string Other = "Other";

    private static List<SettingsPage> BuildPages() =>
    [
        IceUiSettings.Page(General), // Theme, sidebar + animations. These come with ChillCore
        OverlayPage,
        Notifications(),

        Missions(),
        StopWhen(),
        Delays(),
        AfterARun(),

        GettingAround(),
        Mounts(),
        SavedSpots(),

        Crafting(),
        Gathering(),
        Fishing(),
        Gear(),

        DevFavorites(),
#if DEBUG
        DebugOptions(),
#endif
    ];

    // Things that have their own tab, so that the search can still tell you where they are
    private static List<SettingsLink> BuildLinks() =>
    [
        new("Gathering Profile", ["Gathering profiles", "Yield buffs", "Gift buffs", "Tidings buff", "Bountiful Yield", "GP for buffs"],
            () => P.mainWindow.OpenTab(WindowSelection.GatheringProfiles)),
        new("Spending", ["Cosmocredit shopping list", "Gamble wheel", "Dronebits", "Mount tokens"],
            () => P.mainWindow.OpenTab(WindowSelection.Spending)),
        new("My Missions", ["Mission order", "Class order", "Goals", "Presets"],
            () => P.mainWindow.OpenTab(WindowSelection.MyMissions)),
    ];

    private static SettingsPages? _pages;
    private static SettingsPages Pages => _pages ??= MakePages();

    private static SettingsPages MakePages()
    {
        var pages = new SettingsPages(BuildPages(), BuildLinks(), "ICE Settings")
        {
            OnSelected = name =>
            {
                C.SettingsPage = name;
                C.SaveDebounced();
            },
        };
        pages.Open(C.SettingsPage);
        return pages;
    }

    public static void Draw() => Pages.Draw();

    /// <summary>Opens the main window on one of the settings pages</summary>
    public static void Open(string page)
    {
        Pages.Open(page);
        P.mainWindow.OpenTab(WindowSelection.MiscSettings);
    }

    /// <summary>Picks the page without opening anything</summary>
    public static void Select(string page) => Pages.Open(page);

    /// <summary>These used to be their own tab in the sidebar. Gives you the page that they're on now, or null if it wasn't one of them</summary>
    public static string? OldPage(WindowSelection tab) => tab switch
    {
        WindowSelection.StopWhen => StopWhenPage,
        WindowSelection.TravelSettings => TravelPage,
        WindowSelection.CharacterSettings => GearPage,
        _ => null,
    };

    private static SettingsPage? _overlayPage;
    private static SettingsPage OverlayPage => _overlayPage ??= Overlay();

    /// <summary>The same overlay settings, for the popup on the overlay itself</summary>
    public static void OverlaySettings() => OverlayPage.DrawCompact();

    #region The normal settings, but these save for you

    private static SettingEntry Toggle(string label, Func<bool> get, Action<bool> set, string description = "", params string[] keywords)
        => SettingEntry.Toggle(label, get, v => { set(v); C.Save(); }, description, keywords);

    private static SettingEntry Slider(string label, Func<int> get, Action<int> set, int min, int max, string format = "%d", string description = "", params string[] keywords)
        => SettingEntry.SliderInt(label, get, v => { set(v); C.SaveDebounced(); }, min, max, format, description, keywords);

    private static SettingEntry Slider(string label, Func<float> get, Action<float> set, float min, float max, string format, string description = "", params string[] keywords)
        => SettingEntry.SliderFloat(label, get, v => { set(v); C.SaveDebounced(); }, min, max, format, description, keywords);

    private static SettingEntry Number(string label, Func<int> get, Action<int> set, string description = "", params string[] keywords)
        => SettingEntry.InputInt(label, get, v => { set(v); C.SaveDebounced(); }, 1, 10, description, keywords);

    private static SettingEntry Combo(string label, Func<int> get, Action<int> set, string[] options, string description = "", params string[] keywords)
        => SettingEntry.Combo(label, get, v => { set(v); C.Save(); }, options, description, keywords);

    // Just an orange line that says something is off
    private static SettingEntry Warning(string text, Func<bool> shownIf)
        => SettingEntry.Custom(text, () => IceGui.Text(new Vector4(1f, 0.6f, 0.2f, 1f), text)).ShownIf(shownIf);

    #endregion

    #region Picking an item

    private static string ItemLabel(string name, int nq, int hq)
    {
        List<string> parts = [];
        if (hq > 0)
            parts.Add($"{(char)0xE03C} {name} [x{hq}]");
        if (nq > 0)
            parts.Add($"{name} [x{nq}]");
        return parts.Count > 0 ? string.Join(" / ", parts) : $"{name} [x0]";
    }

    private static (int Nq, int Hq) ItemCount(uint id)
    {
        PlayerHelper.GetItemCount(id, out var nq, includeHq: false, includeNq: true);
        PlayerHelper.GetItemCount(id, out var hq, includeHq: true, includeNq: false);
        return (nq, hq);
    }

    /// <summary>List of the items that you have on you right now. <paramref name="set"/> also gets told if you have a HQ one</summary>
    private static SettingEntry ItemPicker(string label, string none, Func<(uint Id, string Name)[]> items, Func<uint> get, Action<uint, bool> set, string description = "", params string[] keywords)
        => SettingEntry.Custom(label, () =>
        {
            SettingEntry.LabelFor(label, 220f);

            var selected = get();
            var preview = none;
            if (selected != 0)
            {
                var (nq, hq) = ItemCount(selected);
                preview = ItemLabel(items().FirstOrDefault(x => x.Id == selected).Name ?? $"Item {selected}", nq, hq);
            }

            using var combo = ImRaii.Combo("##item", preview);
            if (ImGui.IsItemHovered() && selected != 0)
                ImGui.SetTooltip(preview); // It doesn't always fit
            if (!combo)
                return;

            if (ImGui.Selectable(none, selected == 0))
            {
                set(0, false);
                C.Save();
            }
            ImGui.Separator();

            foreach (var (id, name) in items())
            {
                var (nq, hq) = ItemCount(id);
                if (nq == 0 && hq == 0)
                    continue;

                if (ImGui.Selectable($"{ItemLabel(name, nq, hq)}###{id}", selected == id))
                {
                    set(id, hq > 0);
                    C.Save();
                }
                if (selected == id)
                    ImGui.SetItemDefaultFocus();
            }
        }, description, keywords);

    #endregion
}
