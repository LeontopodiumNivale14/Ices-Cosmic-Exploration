using ChillCore.Gui.Settings;
using System.Collections.Generic;

namespace ICE.Ui.MainUi.Settings.Settings_Misc;

public static partial class SettingsUi
{
    private static List<SettingEntry> BuildRegistry() =>
    [
        // Theme, sidebar + animations. These come with ChillCore
        .. IceUiSettings.All(),

        // Overlay Window
        Overlay_AutoOpen,
        Status_Show,
        Overlay_CogsIcon,
        Overlay_ShowSeconds,
        Overlay_ExpBars,
        Overlay_Scores,
        Overlay_AutoResize,
        Overlay_HighlightWeather,
        Overlay_WeatherSelected,
        Overlay_Planets,
        Overlay_JobFilter,
        Overlay_HudClipping,

        // Auto-Use
        AutoUse_RemoveStellar,
        AutoUse_StartOnMoon,

        // Post Mission Settings
        Post_GoldRemover,

        // Safety Settings
        Safety_MissionDelay,
        Safety_CraftDelay,
        Safety_RelicDelay,
        Safety_GatherDelay,
        Safety_CloseReward,

        // Record Settings
        Record_TimeHistory,

        // Post Mission Commands
        Post_Commands,

        // Notification Master Settings
        Notification_Flash,
        Notification_Toast,
        Notification_Foreground,

        // Dev Favorites
        Fun_CrazyTaxi,
        Fun_Placebo,
        Fun_FakeFisher,

#if DEBUG
        // Debug
        Debug_Forecast,
        Debug_GatherInfo,
        Debug_HighlightMissions,
        Debug_OnlyGrab,
#endif
    ];

    private static List<SettingEntry>? _allSettings;
    private static List<SettingEntry> AllSettings => _allSettings ??= BuildRegistry();

    private static readonly Dictionary<string, List<SettingEntry>> _categoryCache = new();

    private static SettingsPanel? _panel;
    public static void Draw() => (_panel ??= new(AllSettings, "Settings Ui: Window")).Draw();

    // I need a way to keep the old way of viewing the overlay but still allowing for it to be here
    // Honestly, this is just good to have so I can quickly grab sections of blocks for other areas... hmm things to consider
    public static void OverlaySettings() => DrawCategory(OverlayCategory);
    public static void DrawCategory(string category)
    {
        if (!_categoryCache.TryGetValue(category, out var entries))
        {
            entries = AllSettings.Where(s => s.Category == category).ToList();
            _categoryCache[category] = entries;
        }

        foreach (var entry in entries)
            entry.Draw();
    }

    /// <summary>
    /// Just an easy way for me to wire up all the checkboxes... since a lot of these are just simple
    /// </summary>
    private static SettingEntry Toggle(string label, string category, string[] keywords, Func<bool> get, Action<bool> set, string? tooltip = null)
    {
        return SettingEntry.Checkbox(label, category, get, v => { set(v); C.Save(); }, tooltip, keywords);
    }
}
