using ChillCore.Gui.Settings;
using Dalamud.Interface.Utility;
using ICE.Utilities.Cosmic_Helper;
using ICE.Utilities.ImGuiTools;
using ICE.Utility_Ex;
using System.Collections.Generic;
using System.Reflection;

namespace ICE.Ui.MainUi.Settings.Settings_Misc;

public static partial class SettingsUi
{
    private const string OverlayCategory = "Overlay Window";

    private static readonly Dictionary<uint, string> OverlayClassNames = new()
    {
        [8] = "CRP",
        [9] = "BSM",
        [10] = "ARM",
        [11] = "GSM",
        [12] = "LTW",
        [13] = "WVR",
        [14] = "ALC",
        [15] = "CUL",
        [16] = "MIN",
        [17] = "BTN",
        [18] = "FSH",
    };

    private static readonly SettingEntry Overlay_AutoOpen = new()
    {
        Label = "Auto-Open Overlay",
        Category = OverlayCategory,
        Keywords = new[] { "Overlay", "Open", "Auto" },
        Draw = () =>
        {
            var showOverlay = C.ShowOverlay;
            if (ImGui.Checkbox("Auto-Open Overlay", ref showOverlay))
            {
                C.ShowOverlay = showOverlay;
                C.Save();
            }

            ImGui.SameLine();
            if (ImGui.Button("Open Overlay") && !P.overlayWindow.IsOpen)
                P.overlayWindow.IsOpen = true;
        }
    };

    private static readonly SettingEntry Status_Show = Toggle(
        "Show Status Window", OverlayCategory,
        new[] { "Status", "Window", "Why", "Doing", "Next" },
        () => C.ShowStatusWindow,
        v => P.statusWindow.Show(v),
        "Small window that says what it's doing and why.\nOnly there while you're on one of the planets. Same as /ice status");

    // Same planets that All Missions filters by
    private static readonly SettingEntry Overlay_Planets = new()
    {
        Label = "Planets to show",
        Category = OverlayCategory,
        Keywords = new[] { "Overlay", "Planet", "Moon", "Weather", "Timed", "Filter" },
        Draw = () =>
        {
            ImGui.AlignTextToFramePadding();
            ImGui.TextUnformatted("Planets to show");

            foreach (var moon in MoonRegistery.All)
            {
                ImGui.SameLine();
                var isOn = C.ItemFilter.HasFlag(moon.PlanetFilter);
                var texture = Svc.Texture.GetFromManifestResource(Assembly.GetExecutingAssembly(), moon.IconResource).GetWrapOrEmpty();
                if (IceGui.ImageButton(texture, $"OverlayPlanet_{moon.TerritoryId}", Vector2.One, isOn))
                {
                    C.ItemFilter ^= moon.PlanetFilter;
                    C.AutoSelectMoon = false; // Otherwise it'd just get switched right back
                    C.Save();
                }
                if (ImGui.IsItemHovered())
                    ImGui.SetTooltip($"{moon.DisplayName}\nThis is the same planet filter that All Missions uses");
            }

            var follow = C.AutoSelectMoon;
            if (ImGui.Checkbox("Only the planet that you're on", ref follow))
            {
                C.AutoSelectMoon = follow;
                C.Save();
            }
            if (ImGui.IsItemHovered())
                ImGui.SetTooltip("Always switches to the planet that you're on.\nPicking one yourself turns this off");
        }
    };

    private static readonly SettingEntry Overlay_CogsIcon = Toggle(
        "Use cogs button instead of home", OverlayCategory,
        new[] { "Overlay", "Cogs", "Home", "Button", "Icon" },
        () => C.Overlay_UseCogsIcon,
        v => C.Overlay_UseCogsIcon = v);

    private static readonly SettingEntry Overlay_ShowSeconds = Toggle(
        "Show Seconds", OverlayCategory,
        new[] { "Overlay", "Seconds", "Time" },
        () => C.ShowSeconds,
        v => C.ShowSeconds = v);

    private static readonly SettingEntry Overlay_ExpBars = new()
    {
        Label = "Show Experience Bars on Overlay",
        Category = OverlayCategory,
        Keywords = new[] { "Overlay", "Experience", "Exp", "XP", "Bars", "Maxed" },
        Draw = () =>
        {
            var showExp = C.ShowExpBars;
            if (ImGui.Checkbox("Show Experience Bars on Overlay", ref showExp))
            {
                C.ShowExpBars = showExp;
                C.Save();
            }

            if (!showExp)
                return;

            ImGui.SameLine();
            var hideWhenMaxed = C.ShowExpBars_HideWhenMaxed;
            if (ImGui.Checkbox("Until maxed only", ref hideWhenMaxed))
            {
                C.ShowExpBars_HideWhenMaxed = hideWhenMaxed;
                C.Save();
            }
        }
    };

    private static readonly SettingEntry Overlay_Scores = new()
    {
        Label = "Score Display",
        Category = OverlayCategory,
        Keywords = new[] { "Overlay", "Score", "Class", "Total", "Mastery", "Current" },
        Draw = () =>
        {
            var showClassScore = C.ShowCurrentScore;
            if (ImGui.Checkbox("Show Current Class Score", ref showClassScore))
            {
                C.ShowCurrentScore = showClassScore;
                C.Save();
            }

            ImGui.SameLine();
            var showTotalScore = C.ShowTotalScore;
            if (ImGui.Checkbox("Show Total Score", ref showTotalScore))
            {
                C.ShowTotalScore = showTotalScore;
                C.Save();
            }

            ImGui.SameLine();
            var showMasteryScore = C.ShowMasteryScore;
            if (ImGui.Checkbox("Show Mastery Score", ref showMasteryScore))
            {
                C.ShowMasteryScore = showMasteryScore;
                C.Save();
            }
        }
    };

    private static readonly SettingEntry Overlay_AutoResize = Toggle(
        "Auto Resize Overlay", OverlayCategory,
        new[] { "Overlay", "Resize", "Size" },
        () => C.Overlay_AutoResize,
        v => C.Overlay_AutoResize = v);

    private static readonly SettingEntry Overlay_HighlightWeather = Toggle(
        "Highlight EX+ token weathers", OverlayCategory,
        new[] { "Overlay", "Highlight", "Weather", "Token", "EX+" },
        () => C.Overlay_HighlightTokenWeather,
        v => C.Overlay_HighlightTokenWeather = v);

    private static readonly SettingEntry Overlay_WeatherSelected = Toggle(
        "Show enabled missions on weather hover", OverlayCategory,
        new[] { "Overlay", "Weather", "Hover", "Missions", "Enabled", "Selected" },
        () => C.Overlay_WeatherSelected,
        v => C.Overlay_WeatherSelected = v);

    private static readonly SettingEntry Overlay_JobFilter = new()
    {
        Label = "Filter by current job only",
        Category = OverlayCategory,
        Keywords = new[] { "Overlay", "Filter", "Job", "Class", "Current" },
        Draw = () =>
        {
            var filterByCurrentJob = C.Overlay_FilterByCurrentJob;
            if (ImGui.Checkbox("Filter by current job only", ref filterByCurrentJob))
            {
                C.Overlay_FilterByCurrentJob = filterByCurrentJob;
                C.Save();
            }

            if (filterByCurrentJob)
                return;

            var iconSize = 26 * ImGuiHelpers.GlobalScale;
            const float iconSpacing = 4;

            foreach (var (jobId, name) in OverlayClassNames)
            {
                var isSelected = C.Overlay_FilterJobs.Contains(jobId);
                var icon = isSelected
                    ? CosmicHelper.ClassInfoDict.TryGetValue(jobId, out var tex) ? tex.JobIcon.GetWrapOrEmpty() : null
                    : ImGui_Ice.GetGreyscaleJob(jobId);

                if (icon != null && ImGui_Ice.DrawStyledImageButton(icon, new Vector2(iconSize, iconSize), isSelected))
                {
                    if (isSelected)
                        C.Overlay_FilterJobs.Remove(jobId);
                    else
                        C.Overlay_FilterJobs.Add(jobId);
                    C.Save();
                }

                if (ImGui.IsItemHovered())
                    ImGui.SetTooltip(name);

                ImGui.SameLine(0, iconSpacing);
            }
            ImGui.NewLine();
        }
    };

    private static readonly SettingEntry Overlay_HudClipping = Toggle(
        "Disable HUD Clipping", OverlayCategory,
        new[] { "Overlay", "HUD", "Clipping", "Native", "UI" },
        () => C.DisableHudClipping,
        v => C.DisableHudClipping = v,
        "When enabled, overlays will render over the native UI elements");
}
