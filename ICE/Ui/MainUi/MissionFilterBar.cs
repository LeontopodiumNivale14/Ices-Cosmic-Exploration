using Dalamud.Interface;
using Dalamud.Interface.Textures.TextureWraps;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using ECommons.GameHelpers;
using ICE.Ui.MainUi.ModeSelect_Modes;
using ICE.Utilities.Cosmic_Helper;
using ICE.Utilities.ImGuiTools;
using ICE.Utility_Ex;
using System.Reflection;

namespace ICE.Ui.MainUi;

/// <summary>
/// The planet + class pickers and the tool xp, on top of the mission table. <br></br>
/// Used to be in the sidebar. The auto select parts also run from the overlay, so they still work with the main window closed
/// </summary>
internal static class MissionFilterBar
{
    // How tall everything ended up being last frame. The buttons wrap when the window is small, so can't know it up front
    private static float contentHeight;

    public static void Draw()
    {
        var scale = ImGuiHelpers.GlobalScale;
        if (contentHeight <= 0)
            contentHeight = 45 * scale;

        using var child = ImRaii.Child("##mission_FilterBar", new Vector2(0, contentHeight), true, ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse);
        if (!child.Success)
            return;

        // Everything in the row is as tall as a frame, so making that bigger = bigger icons
        using (ImRaii.PushStyle(ImGuiStyleVar.FramePadding, new Vector2(4, 6) * scale))
        using (ImRaii.PushStyle(ImGuiStyleVar.ItemSpacing, new Vector2(4, 4) * scale))
        {
            DrawPlanets();
            DrawClasses(12 * scale);
            DrawTools(12 * scale);
        }

        if (C.ShowToolXp)
            DrawToolXp(C.SelectedJob);

        // The cursor already has the item spacing on it, so taking that back off
        contentHeight = ImGui.GetCursorPosY() - ImGui.GetStyle().ItemSpacing.Y + ImGui.GetStyle().WindowPadding.Y;
    }

    // Stays on the same line if the next button fits, otherwise it goes down to a new one
    private static void NextButton(float spacing = -1)
    {
        var gap = spacing < 0 ? ImGui.GetStyle().ItemSpacing.X : spacing;
        var buttonWidth = ImGui.GetFrameHeight() + 4 * ImGuiHelpers.GlobalScale;
        var rightEdge = ImGui.GetWindowPos().X + ImGui.GetWindowContentRegionMax().X;

        if (ImGui.GetItemRectMax().X + gap + buttonWidth <= rightEdge)
            ImGui.SameLine(0, gap);
    }

    private static void DrawPlanets()
    {
        if (IceGui.IconToggle(FontAwesomeIcon.Moon, "AutoSelectMoon", C.AutoSelectMoon,
            "Auto View Planet\nOnly shows the missions for the planet that you're currently on.\nPicking a planet yourself turns this off."))
        {
            C.AutoSelectMoon = !C.AutoSelectMoon;
            C.Save();
        }

        // Moon list driven by the registry, so a new moon there shows up here by itself
        foreach (var moon in MoonRegistery.All)
        {
            NextButton();

            var isEnabled = C.ItemFilter.HasFlag(moon.PlanetFilter);
            var texture = Svc.Texture.GetFromManifestResource(Assembly.GetExecutingAssembly(), moon.IconResource).GetWrapOrEmpty();
            if (FilterButton(texture, $"planet_{moon.TerritoryId}", isEnabled, $"{moon.DisplayName}\nFilters which planets show up in the mission list and the overlay."))
            {
                C.ItemFilter ^= moon.PlanetFilter;
                C.AutoSelectMoon = false;
                C.Save();
                Mission_Setup.MissionTable?.SetFilterDirty();
            }
        }
    }

    private static void DrawClasses(float groupSpacing)
    {
        NextButton(groupSpacing);
        if (IceGui.IconToggle(FontAwesomeIcon.User, "AutoSelectJob", C.AutoPickCurrentJob,
            "Auto View Job\nOnly shows the missions for the class that you're currently on.\nPicking a class yourself turns this off."))
        {
            C.AutoPickCurrentJob = !C.AutoPickCurrentJob;
            C.Save();
        }

        for (uint jobId = 8; jobId < 19; ++jobId)
        {
            NextButton();

            var classInfo = CosmicHelper.ClassInfoDict[jobId];
            var isEnabled = C.JobFilter.HasFlag(classInfo.JobFlag);
            var texture = isEnabled ? classInfo.JobIcon.GetWrapOrEmpty() : ImGui_Ice.GetGreyscaleJob(jobId);
            if (FilterButton(texture, $"class_{jobId}", isEnabled, classInfo.shortName))
            {
                C.JobFilter ^= classInfo.JobFlag;
                C.AutoPickCurrentJob = false;
                C.Save();
                Mission_Setup.MissionTable?.SetFilterDirty();
            }
        }
    }

    private static void DrawTools(float groupSpacing)
    {
        NextButton(groupSpacing);
        if (IceGui.IconToggle(FontAwesomeIcon.ArrowUpRightDots, "ShowToolXp", C.ShowToolXp, "Show the current tool xp"))
        {
            C.ShowToolXp = !C.ShowToolXp;
            C.SaveDebounced();
        }

        NextButton();
        var buttonSize = new Vector2(ImGui.GetFrameHeight() + 4 * ImGuiHelpers.GlobalScale, ImGui.GetFrameHeight());
        if (IceGui.IconButton(FontAwesomeIcon.Sync, "RefreshClassInfo", buttonSize))
            CosmicHelper.Task_UpdateRelicMissionInfo();
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("Refresh class info");
    }

    private static bool FilterButton(IDalamudTextureWrap? texture, string id, bool isEnabled, string tooltip)
    {
        var clicked = IceGui.ImageButton(texture, id, Vector2.One, isEnabled);
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip(tooltip);
        return clicked;
    }

    private static void DrawToolXp(uint jobId)
    {
        if (!CosmicHelper.Cosmic_ClassInfo().TryGetValue(jobId, out var jobInfo))
            return;

        var jobName = CosmicHelper.ClassInfoDict.TryGetValue(jobId, out var classInfo) ? classInfo.shortName : string.Empty;
        ImGui.TextUnformatted($"{jobName} Relic Lv. {jobInfo.Stage_Current} / 20");

        var bars = jobInfo.CurrentExp.Values.ToList();
        if (bars.Count == 0)
            return;

        // As many next to each other as there's room for
        var perRow = Math.Clamp((int)(ImGui.GetContentRegionAvail().X / (120 * ImGuiHelpers.GlobalScale)), 1, bars.Count);
        using var table = ImRaii.Table("##toolXp", perRow, ImGuiTableFlags.SizingStretchSame);
        if (!table)
            return;

        foreach (var exp in bars)
        {
            ImGui.TableNextColumn();
            ImGui.TextUnformatted($"{exp.Name}: {exp.Current} / {exp.Needed}");
            ImGui_Ice.Draw_XPBar(exp.Current, exp.Needed, exp.Max);
            if (ImGui.IsItemHovered())
                ImGui.SetTooltip($"Type: {exp.Name}\nCurrent: {exp.Current}\nNeed: {exp.Needed}\nMax: {exp.Max}");
        }
    }

    /// <summary>When you land on a hub, only keep that planet in the mission filter</summary>
    public static void AutoSelectMoon(bool autoSelectMoon)
    {
        if (!autoSelectMoon) return;
        if (!MoonRegistery.TryGetMoon(Player.Territory.RowId, out var currentMoon)) return;

        var planetFlags = MoonRegistery.All.Aggregate(ItemFilter.NoItems, (flags, m) => flags | m.PlanetFilter);
        var desired = (C.ItemFilter & ~planetFlags) | currentMoon.PlanetFilter;
        if (C.ItemFilter == desired) return;

        C.ItemFilter = desired;
        C.SaveDebounced();
        Mission_Setup.MissionTable?.SetFilterDirty();
    }

    /// <summary>Only keep the class that you're currently on in the mission filter</summary>
    public static void AutoSelectClass(bool autoSelectClass)
    {
        if (!autoSelectClass) return;
        if (!CosmicHelper.ClassInfoDict.TryGetValue((uint)Player.Job, out var jobClass)) return;
        if (C.JobFilter == jobClass.JobFlag) return;

        C.JobFilter = jobClass.JobFlag;
        C.Save();
        Mission_Setup.MissionTable?.SetFilterDirty();
    }
}
