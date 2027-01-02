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

    // Also shows up as the popup on the overlay itself
    private static SettingsPage Overlay() => new(General, "Overlay & Status",
        new("Overlay",
            SettingEntry.Custom("Open by itself", DrawOverlayOpen, "", "auto", "open overlay", "show"),
            Toggle("Resize by itself", () => C.Overlay_AutoResize, v => C.Overlay_AutoResize = v, "", "auto", "size"),
            Toggle("Cogs button instead of home", () => C.Overlay_UseCogsIcon, v => C.Overlay_UseCogsIcon = v, "", "icon"),
            Toggle("Draw over the game's own UI", () => C.DisableHudClipping, v => C.DisableHudClipping = v, "", "disable hud clipping", "native")),
        new("What the overlay shows",
            Toggle("Experience bars", () => C.ShowExpBars, v => C.ShowExpBars = v, "", "exp", "xp"),
            Toggle("Until maxed only", () => C.ShowExpBars_HideWhenMaxed, v => C.ShowExpBars_HideWhenMaxed = v, "", "exp", "xp").Under(() => C.ShowExpBars),
            Toggle("Current class score", () => C.ShowCurrentScore, v => C.ShowCurrentScore = v),
            Toggle("Total score", () => C.ShowTotalScore, v => C.ShowTotalScore = v),
            Toggle("Mastery score", () => C.ShowMasteryScore, v => C.ShowMasteryScore = v),
            Toggle("Seconds on the timers", () => C.ShowSeconds, v => C.ShowSeconds = v, "", "time")),
        new("Weather and timed missions",
            SettingEntry.Custom("Planets to show", DrawOverlayPlanets, "Same planet filter that All Missions uses", "moon", "filter"),
            Toggle("Only the planet that you're on", () => C.AutoSelectMoon, v => C.AutoSelectMoon = v, "Picking a planet yourself turns this off", "moon", "filter", "auto"),
            Toggle("Current class only", () => C.Overlay_FilterByCurrentJob, v => C.Overlay_FilterByCurrentJob = v, "", "filter", "job"),
            SettingEntry.Custom("Classes to show", DrawOverlayClasses, "", "filter", "job").ShownIf(() => !C.Overlay_FilterByCurrentJob),
            Toggle("Highlight EX+ token weathers", () => C.Overlay_HighlightTokenWeather, v => C.Overlay_HighlightTokenWeather = v),
            Toggle("Show enabled missions on hover", () => C.Overlay_WeatherSelected, v => C.Overlay_WeatherSelected = v, "", "selected")),
        new("Status window",
            Toggle("Show the status window", () => C.ShowStatusWindow, v => P.statusWindow.Show(v),
                "Small window that says what it's doing and why. Only there while you're on one of the planets. Same as /ice status", "next")));

    private static void DrawOverlayOpen()
    {
        var showOverlay = C.ShowOverlay;
        if (ImGui.Checkbox("Open by itself", ref showOverlay))
        {
            C.ShowOverlay = showOverlay;
            C.Save();
        }

        if (P.overlayWindow.IsOpen)
            return;

        ImGui.SameLine();
        if (ImGui.Button("Open it now"))
            P.overlayWindow.IsOpen = true;
    }

    private static void DrawOverlayPlanets()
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
                ImGui.SetTooltip(moon.DisplayName);
        }
    }

    private static void DrawOverlayClasses()
    {
        var iconSize = 26 * ImGuiHelpers.GlobalScale;
        const float iconSpacing = 4;
        var first = true;

        foreach (var (jobId, name) in OverlayClassNames)
        {
            var isSelected = C.Overlay_FilterJobs.Contains(jobId);
            var icon = isSelected
                ? CosmicHelper.ClassInfoDict.TryGetValue(jobId, out var tex) ? tex.JobIcon.GetWrapOrEmpty() : null
                : ImGui_Ice.GetGreyscaleJob(jobId);
            if (icon == null)
                continue;

            if (!first)
                ImGui.SameLine(0, iconSpacing);
            first = false;

            if (ImGui_Ice.DrawStyledImageButton(icon, new Vector2(iconSize, iconSize), isSelected))
            {
                if (isSelected)
                    C.Overlay_FilterJobs.Remove(jobId);
                else
                    C.Overlay_FilterJobs.Add(jobId);
                C.Save();
            }

            if (ImGui.IsItemHovered())
                ImGui.SetTooltip(name);
        }

        // The icons might not be loaded yet, and the row needs to have something in it
        if (first)
            ImGui.Dummy(new Vector2(iconSize, iconSize));
    }
}
