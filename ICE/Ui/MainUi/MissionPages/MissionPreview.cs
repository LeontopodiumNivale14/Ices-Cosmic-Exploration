#if DEBUG
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using ICE.Scheduler;
using ICE.Scheduler.Tasks;
using ICE.Ui.MainUi.Settings;
using ICE.Utilities.Cosmic_Helper;
using ICE.Utility_Ex;
using System.Collections.Generic;

namespace ICE.Ui.MainUi.MissionPages;

/// <summary>
/// Debug builds only. Lets the mission pages pretend that you're a different class/level/planet, so you don't have to level a character to see what they look like. <br></br>
/// Only the pages ask for this. The scheduler always makes its own MissionPlayer from your real character, so a run can't pick any of this up. Never gets saved
/// </summary>
internal static class MissionPreview
{
    private static bool On;
    private static uint Job = 8;
    private static int Level = 50;
    private static bool EveryClass;
    private static uint Territory;
    private static bool FakeXp;
    private static readonly int[] XpDone = new int[7]; // In %, for I - VII

    /// <summary>Who to pretend to be, or null if it's off. Turns itself off once something is running</summary>
    public static MissionPlayer? Active
    {
        get
        {
            if (On && SchedulerMain.State != IceState.Idle)
                On = false;

            return On ? new MissionPlayer(Job, Territory, GetLevel, GetTool, true) : null;
        }
    }

    private static int GetLevel(uint job) => job == Job || EveryClass ? Level : Player.GetLevel((Job)job);

    private static CosmicHelper.ClassInfo GetTool(uint job)
    {
        if (!FakeXp || job != Job)
            return CosmicHelper.Cosmic_ClassInfo()[job];

        var tool = new CosmicHelper.ClassInfo { Stage_Current = 1, Stage_Next = 2 };
        for (var i = 0; i < XpDone.Length; i++)
            tool.CurrentExp[i + 1] = new() { Current = XpDone[i], Needed = 100, Max = 100 };
        return tool;
    }

    /// <summary>Goes on the right side of the tabs</summary>
    public static void DrawButton()
    {
        const string label = "Preview as...";
        Spending.NextOnRight(MissionUi.ButtonWidth(label));
        if (ImGui.Button(label))
            OpenSettings();
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("Debug build only. Pretend that you're a different class/level on the mission pages");

        DrawPopup();
    }

    /// <summary>Only there while it's on, so you don't forget that you're not looking at your real character</summary>
    public static void DrawBanner()
    {
        if (!On)
            return;

        if (ImGui.SmallButton("Turn off preview"))
            On = false;
        ImGui.SameLine();
        using var wrap = ImRaii.TextWrapPos(0f);
        ImGui.TextColored(MissionUi.Orange, $"Previewing {CosmicHelper.GetJobName(Job)} Lv {Level} on {MoonRegistery.GetDisplayName(Territory)}, not your real character. The eye icons, gold and completions are still your real ones.");
    }

    public static void OpenSettings()
    {
        if (Territory == 0)
            Territory = MoonRegistery.TryGetMoon(Player.Territory.RowId, out var moon) ? moon.TerritoryId : MoonRegistery.All[0].TerritoryId;
        ImGui.OpenPopup("##MissionPreview");
    }

    public static void DrawPopup()
    {
        using var popup = ImRaii.Popup("##MissionPreview");
        if (popup.Success)
            DrawSettings();
    }

    private static void DrawSettings()
    {
        using (ImRaii.Disabled(SchedulerMain.State != IceState.Idle))
            ImGui.Checkbox("Preview on", ref On);
        ImGui.TextDisabled("Only changes what these pages show. Turns off when you start a run");
        ImGui.Separator();

        var width = 180f * ImGuiHelpers.GlobalScale;
        ImGui.SetNextItemWidth(width);
        using (var combo = ImRaii.Combo("Class", CosmicHelper.GetJobName(Job)))
        {
            if (combo.Success)
            {
                foreach (var job in CosmicHelper.ClassInfoDict.Keys)
                {
                    if (ImGui.Selectable(CosmicHelper.GetJobName(job), job == Job))
                        Job = job;
                }
            }
        }

        ImGui.SetNextItemWidth(width);
        ImGui.SliderInt("Level", ref Level, 1, 100, flags: ImGuiSliderFlags.AlwaysClamp);
        ImGui.Checkbox("Every class is this level", ref EveryClass);
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("Off = your other classes stay at their real level.\nMatters for missions with two classes, and for when all classes are allowed");

        ImGui.SetNextItemWidth(width);
        using (var combo = ImRaii.Combo("Planet", MoonRegistery.GetDisplayName(Territory)))
        {
            if (combo.Success)
            {
                foreach (var moon in MoonRegistery.All)
                {
                    if (ImGui.Selectable(moon.DisplayName, moon.TerritoryId == Territory))
                        Territory = moon.TerritoryId;
                }
            }
        }

        ImGui.Separator();
        ImGui.Checkbox("Fake tool xp", ref FakeXp);
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("For Relic Grind. How much of each kind is done, so 100% = doesn't need it anymore");
        if (!FakeXp)
            return;

        for (var i = 0; i < XpDone.Length; i++)
        {
            ImGui.SetNextItemWidth(width);
            ImGui.SliderInt($"{CosmicHelper.ExpDictionary.GetValueOrDefault(i + 1, "?")}##Xp{i}", ref XpDone[i], 0, 100, "%d%%", ImGuiSliderFlags.AlwaysClamp);
        }
    }
}
#endif
