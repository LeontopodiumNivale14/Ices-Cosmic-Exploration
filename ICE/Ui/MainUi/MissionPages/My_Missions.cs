using Dalamud.Interface;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using ICE.Scheduler;
using ICE.Scheduler.Tasks;
using ICE.Ui.MainUi.ModeSelect_Modes;
using ICE.Ui.MainUi.Settings;
using ICE.Ui.MainUi.Settings.Settings_Misc;
using ICE.Utilities.Cosmic_Helper;
using ICE.Utility_Ex;
using System.Collections.Generic;

namespace ICE.Ui.MainUi.MissionPages;

/// <summary>
/// ONLY the missions that you've added (or the ones that leveling/relic goes for, if you're on those). Start/stop on top, what's going to run next + why, and then the missions in the order they get checked in. <br></br>
/// The goals for the agenda are in here too, on their own tab. Best missions + the history are on All Missions, since those are only for looking
/// </summary>
internal static class My_Missions
{
    private static uint SelectedId;
    private static bool ScrollDetailsToTop;
    private static string PresetName = string.Empty;

    // Both are from the last frame, so they get taller when stuff wraps
    private static float topHeight = 80f;
    private static float nextHeight = 60f;

    private enum Tab { Missions, Goals }
    private static Tab Current;
    private static Tab LastActive;
    private static Tab? OpenNext;
    private static int LastFrame = -10;
    private static float tabNoteHeight = 40f;

    /// <summary>The one that start goes for, or that's running already. A relic run from another plugin doesn't use your goals, so that's never the Goals one</summary>
    private static Tab Active => C.SelectedMode == ModeSelect.AgendaMode && Mission_Settings.RelicRun == null ? Tab.Goals : Tab.Missions;

    /// <summary>Only opens the tab, this doesn't change the mode</summary>
    public static void ShowGoals() => OpenNext = Tab.Goals;

    public static void Draw()
    {
        using var colors = Theme_Colors.PushChildBg();

        MissionData.Refresh();
        if (MissionData.Rows.Count == 0)
        {
            ImGui.TextDisabled("Loading missions...");
            return;
        }
        MissionPlan.Refresh();

        Spending.Panel("MyMissionsTabs", DrawTabs);
#if DEBUG
        MissionPreview.DrawBanner();
#endif
        AutoHeightPanel("##MyMissionsTop", ref topHeight, DrawTop);
        if (Current != Active)
            AutoHeightPanel("##MyMissionsTabNote", ref tabNoteHeight, DrawTabNote);

        if (Current == Tab.Goals)
        {
            Cosmic_Agenda.Draw();
            return;
        }
        AutoHeightPanel("##MyMissionsNext", ref nextHeight, DrawUpNext);
        DrawBody();
    }

    private static string TabLabel(Tab tab) => $"{tab}{(SchedulerMain.State != IceState.Idle && Active == tab ? " (running)" : "")}";

    private static void DrawTabs()
    {
        // Goes to the tab of the mode that you're on when you open the page, or when something else changed the mode
        var frame = ImGui.GetFrameCount();
        if (frame - LastFrame > 1 || LastActive != Active)
            OpenNext ??= Active;
        LastFrame = frame;
        LastActive = Active;

        if (OpenNext is { } wanted)
        {
            Current = wanted;
            OpenNext = null;
        }

        // While it's running you're only looking at it
        if (IceGui.SegmentedControl("##MyMissionsTabs", ref Current, TabLabel) && SchedulerMain.State == IceState.Idle)
            UseTab(Current);

        if (Current == Tab.Missions && MissionPlan.AddedCount > 0)
            DrawClearAll();
    }

    private static void DrawClearAll()
    {
        var label = $"Clear all enabled ({MissionPlan.AddedCount:N0})";
        Spending.NextOnRight(MissionUi.ButtonWidth(label));
        if (Spending.CtrlButton($"{label}###ClearAll", "Takes every mission off your list, for all classes and planets. Your presets and the settings of each mission stay"))
            MissionData.SetOnlyAdded([]);
    }

    private static void UseTab(Tab tab)
    {
        C.SelectedMode = tab == Tab.Goals ? ModeSelect.AgendaMode : C.LastMissionMode;
        C.SaveDebounced();
        LastActive = Active;
        GoalView.SetDirty(); // My Missions goes by the mode too, and this does both
    }

    /// <summary>You're looking at the one that start doesn't go for</summary>
    private static void DrawTabNote()
    {
        ImGui.AlignTextToFramePadding();
        var other = Active == Tab.Goals ? "your goals" : Mission_Settings.RelicRun != null ? "a relic run from another plugin" : ModeInfo(C.SelectedMode).Name;
        if (SchedulerMain.State != IceState.Idle)
        {
            ImGui.TextColored(MissionUi.Orange, $"It's running {other} right now, so you're only looking at this one.");
            return;
        }

        ImGui.TextColored(MissionUi.Orange, $"Start runs {other} right now, not this one.");
        var label = Current == Tab.Goals ? "Use my goals instead" : $"Use {ModeInfo(C.LastMissionMode).Name} instead";
        MissionUi.NextItem(MissionUi.ButtonWidth(label));
        if (ImGui.Button(label))
            UseTab(Current);
    }

    internal static void AutoHeightPanel(string id, ref float height, Action draw)
    {
        using var panel = ImRaii.Child(id, new Vector2(0, height), true, ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse);
        if (!panel.Success)
            return;

        draw();
        height = ImGui.GetCursorPosY() - ImGui.GetStyle().ItemSpacing.Y + ImGui.GetStyle().WindowPadding.Y;
    }

    #region Mode + start/stop

    public static (FontAwesomeIcon Icon, string Name) ModeInfo(ModeSelect mode) => mode switch
    {
        ModeSelect.Standard => (FontAwesomeIcon.List, "Standard"),
        ModeSelect.RelicMode => (FontAwesomeIcon.ArrowUpRightDots, "Relic Grind"),
        ModeSelect.LevelMode => (FontAwesomeIcon.Leaf, "Leveling Grind"),
        ModeSelect.AgendaMode => (FontAwesomeIcon.ClipboardList, "Cosmic Agenda"),
        _ => (FontAwesomeIcon.Question, mode.ToString()),
    };

    /// <summary>Why you can't start right now, null if you can. The overlay uses this too</summary>
    public static string? StartProblem()
    {
        // The goals swap to the class that they need by themselves
        if (C.SelectedMode == ModeSelect.AgendaMode)
            return C.Agenda_Goals.Count > 0 ? null : "You don't have any goals yet, add one on the Goals tab of My Missions first.";

        if (!PlayerHelper.UsingSupportedJob())
            return "You need to be on a crafter or gatherer to start.";

        if (C.SelectedMode == ModeSelect.LevelMode
            && MoonRegistery.TryGetMoon(Player.Territory.RowId, out var moon)
            && !MoonRegistery.HasLevelingContent(moon))
            return $"{MoonRegistery.GetDisplayName(Player.Territory.RowId)} isn't supported for leveling yet. It still needs leveling missions{(CosmicMoonContent.HasGatheringRoutes(Player.Territory.RowId) ? "" : " + gathering routes")}.";

        return null;
    }

    private static void DrawTop()
    {
        var scale = ImGuiHelpers.GlobalScale;
        var idle = SchedulerMain.State == IceState.Idle;
        var startProblem = StartProblem();

        var (icon, name) = ModeInfo(C.SelectedMode);
        if (ImGui.Button($"{MissionUi.IconSpace()}{name}###Mode"))
            ImGui.OpenPopup("##ModePopup");
        MissionUi.PaintIconCentered(ImGui.GetWindowDrawList(), icon, ImGui.GetItemRectMin(), new Vector2(ImGui.GetItemRectSize().Y + ImGui.GetStyle().FramePadding.X), ImGui.GetStyle().Colors[(int)ImGuiCol.Text]);
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("Click to change the mode");
        DrawPopup("##ModePopup", () => MainWindow.ModeSelection(false)); // The agenda is the other tab

        // Only one of these ever works at a time, so it's the same button
        var buttonWidth = 110f * scale;
        MissionUi.NextItem(buttonWidth);
        if (idle)
        {
            using (ImRaii.Disabled(startProblem != null))
            {
                if (ImGui.Button("Start###StartStop", new Vector2(buttonWidth, 0)))
                    SchedulerMain.EnablePlugin();
            }
        }
        else
        {
            using (ImRaii.PushColor(ImGuiCol.Button, new Vector4(0.8f, 0.2f, 0.2f, 1.0f)))
            using (ImRaii.PushColor(ImGuiCol.ButtonHovered, new Vector4(0.9f, 0.3f, 0.3f, 1.0f)))
            using (ImRaii.PushColor(ImGuiCol.ButtonActive, new Vector4(0.7f, 0.1f, 0.1f, 1.0f)))
            {
                if (ImGui.Button("Stop###StartStop", new Vector2(buttonWidth, 0)))
                    SchedulerMain.DisablePlugin();
            }
        }

        // Doesn't get saved, it turns itself back off after it stopped
        if (MissionUi.IconToggle(FontAwesomeIcon.StepForward, "Stop after this mission", "Finishes the mission that it's on, and then stops", Mission_Settings.StopAfterCurrent))
            Mission_Settings.StopAfterCurrent = !Mission_Settings.StopAfterCurrent;

        // Up here since it happens in every mode, not just relic
        if (MissionUi.IconToggle(FontAwesomeIcon.Hammer, "Turn in the relic when it's ready", RelicTurninHelp, C.TurninRelic))
        {
            C.TurninRelic = !C.TurninRelic;
            C.SaveDebounced();
        }

        DrawTopRight();

        var stops = StopConditions();
        if (stops.Count > 0)
        {
            using var wrap = ImRaii.TextWrapPos(0f);
            using var color = ImRaii.PushColor(ImGuiCol.Text, MissionUi.Orange);
            ImGui.TextUnformatted($"Stops {string.Join(", or ", stops)}");
        }

        if (startProblem != null)
            Warning(startProblem);
        if (MissionPlan.NoFishing.Length > 0)
            Warning(MissionPlan.NoFishing);
        if (!FishingHandler.UsingWahTools && !P.AutoHook.UpdatedPlugin() && MoonRegistery.Auxesia.TerritoryId == Player.Territory.RowId)
            Warning("Your version of AutoHook doesn't work on this planet, you need to be on the testing version for it to fish here.");
    }

    private const string RelicTurninHelp =
        "This works in every mode, not just Relic Grind.\n\n" +
        "1: This checks the CLASS that you're actually on for the turnin.\n" +
        "2: You must not have the tool equipped for this to run full auto, that's what the job swap settings are for.\n" +
        "3: This goes before \"Stop once the relic is finished\". So if you have both on, it'll turn it in and keep going instead of stopping.\n" +
        "4: If you're on a crafting class, it can take you back to the spot you were crafting at after the turnin. That part is optional.";

    /// <summary>The ones that just open something, pushed over to the right side</summary>
    private static void DrawTopRight()
    {
#if DEBUG
        const int count = 4;
#else
        const int count = 3;
#endif
        var width = MissionUi.IconSize.X * count + ImGui.GetStyle().ItemSpacing.X * (count - 1);
        MissionUi.NextItem(width);
        ImGui.SetCursorPosX(MathF.Max(ImGui.GetCursorPosX(), ImGui.GetWindowContentRegionMax().X - width));

        if (MissionUi.IconButton(FontAwesomeIcon.FolderOpen, "Presets", "Save + load your added missions"))
            ImGui.OpenPopup("##PresetPopup");
        DrawPopup("##PresetPopup", DrawPresets);

        ImGui.SameLine();
        if (MissionUi.IconButton(FontAwesomeIcon.ExchangeAlt, "Job swap settings", "Opens the Gear & Repair settings, for what to swap to during the relic turnin"))
            SettingsUi.Open(SettingsUi.GearPage);

        ImGui.SameLine();
        if (MissionUi.IconButton(FontAwesomeIcon.InfoCircle, "Status window", "Shows/hides the small window that says what it's doing and why.\nIt's only there while you're on one of the planets"))
            P.statusWindow.Show(!P.statusWindow.IsOpen);

#if DEBUG
        ImGui.SameLine();
        if (MissionUi.IconButton(FontAwesomeIcon.Bug, "Preview as...", "Debug build only. Pretend that you're a different class/level on the mission pages"))
            MissionPreview.OpenSettings();
        MissionPreview.DrawPopup();
#endif
    }

    private static void DrawPopup(string popupId, Action draw)
    {
        using var popup = ImRaii.Popup(popupId);
        if (popup.Success)
            draw();
    }

    private static void Warning(string text)
    {
        IceGui.Icon(MissionUi.Red, FontAwesomeIcon.ExclamationTriangle);
        ImGui.SameLine();
        ImGui.TextWrapped(text);
    }

    private static List<string> StopConditions()
    {
        var stops = new List<string>();
        if (Mission_Settings.StopAfterCurrent) stops.Add("after the current mission");
        if (C.SelectedMode == ModeSelect.AgendaMode)
        {
            // It goes by the goals, the rest of these don't do anything there
            stops.Add("once all of your goals are done (or can't be done)");
            return stops;
        }
        if (C.StopWhenLevel) stops.Add($"at Lv {C.TargetLevel}");
        if (C.StopOnceHitCosmicScore) stops.Add($"at {C.CosmicScoreCap:N0} cosmic score");
        if (C.StopOnceHitCosmoCredits) stops.Add($"at {C.CosmoCreditsCap:N0} cosmocredits");
        if (C.StopOnceHitLunarCredits) stops.Add($"at {C.LunarCreditsCap:N0} planetary credits");
        if (C.StopOnceRelicFinished) stops.Add("once the relic is finished");
        if (C.StopAtRelicLv) stops.Add($"at tool stage {C.RelicLv}");
        if (C.StopWhenMasteryComplete) stops.Add($"at {C.MasteryCap:N0} mastery score");
        if (C.StopOnceStandardMissionsGolded) stops.Add("once all of the standard missions are gold");
        return stops;
    }

    #endregion

    #region Presets

    private static void DrawPresets()
    {
        ImGui.TextDisabled("Save what you have added right now");
        ImGui.SetNextItemWidth(200f * ImGuiHelpers.GlobalScale);
        ImGui.InputTextWithHint("##PresetName", "Preset name", ref PresetName, 64);
        ImGui.SameLine();

        var replaces = C.Mission_Playlist.ContainsKey(PresetName);
        using (ImRaii.Disabled(string.IsNullOrWhiteSpace(PresetName)))
        {
            if (ImGui.Button(replaces ? "Replace###SavePreset" : "Save###SavePreset"))
            {
                C.Mission_Playlist[PresetName] = C.MissionConfig.Where(x => x.Value.Enabled).Select(x => x.Key).ToList();
                C.SaveDebounced();
            }
        }

        ImGui.Separator();
        if (C.Mission_Playlist.Count == 0)
            ImGui.TextDisabled("No presets saved yet");

        // ToList, since deleting one would mess with the loop
        foreach (var (name, missions) in C.Mission_Playlist.ToList())
        {
            using var id = ImRaii.PushId(name);

            if (ImGui.Button("Load"))
            {
                MissionData.SetOnlyAdded(missions);
                ImGui.CloseCurrentPopup();
            }
            if (ImGui.IsItemHovered())
                ImGui.SetTooltip("Swaps your added missions out for these");

            ImGui.SameLine();
            using (ImRaii.Disabled(!ImGui.GetIO().KeyCtrl))
            {
                if (IceGui.IconButton(FontAwesomeIcon.Trash, "Delete"))
                {
                    C.Mission_Playlist.Remove(name);
                    C.SaveDebounced();
                }
            }
            if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
                ImGui.SetTooltip("Hold ctrl to delete this preset");

            ImGui.SameLine();
            ImGui.TextUnformatted(name);
            ImGui.SameLine();
            ImGui.TextDisabled($"{missions.Count}");
        }

        ImGui.Separator();
        using (ImRaii.Disabled(!ImGui.GetIO().KeyCtrl))
        {
            if (ImGui.Button("Remove everything"))
            {
                MissionData.SetOnlyAdded([]);
                ImGui.CloseCurrentPopup();
            }
        }
        if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            ImGui.SetTooltip("Hold ctrl to remove all of your added missions. Your presets stay");
    }

    #endregion

    #region Up next

    private static void DrawUpNext()
    {
        var next = MissionPlan.Next;

        ImGui.AlignTextToFramePadding();
        if (CosmicInfo.Missions.TryGetValue(next.MissionId, out var info))
        {
            ImGui.TextColored(MissionUi.Green, next.Title);
            ImGui.SameLine();

            var iconSize = new Vector2(ImGui.GetFrameHeight());
            MissionUi.PaintTypeIcon(ImGui.GetWindowDrawList(), info, ImGui.GetCursorScreenPos(), iconSize);
            ImGui.Dummy(iconSize);
            ImGui.SameLine();
            if (ImGui.Button($"{info.Name}##NextMission"))
                Select(next.MissionId);
            if (ImGui.IsItemHovered())
                ImGui.SetTooltip("Click to see the details");
        }
        else
        {
            ImGui.TextColored(MissionUi.Orange, next.Title);
        }

        using var wrap = ImRaii.TextWrapPos(0f);
        ImGui.TextUnformatted(next.Text);
    }

    #endregion

    #region List + details

    private static void Select(uint missionId)
    {
        SelectedId = missionId;
        ScrollDetailsToTop = true;
        Window_ExternalDetails.SelectedMission = missionId;
    }

    private static void DrawBody() => MissionUi.DrawSplit(DrawList, DrawDetails, 0.5f);

    private static void DrawDetails()
    {
        using var panel = ImRaii.Child("##MyMissionDetails", Vector2.Zero, true);
        if (!panel.Success)
            return;

        if (ScrollDetailsToTop)
        {
            ScrollDetailsToTop = false;
            ImGui.SetScrollY(0);
        }
        MissionDetails.Draw(SelectedId, Select);
    }

    private static void DrawList(Vector2 size)
    {
        using var panel = ImRaii.Child("##MyMissionList", size, true);
        if (!panel.Success)
            return;

        DrawModeNote();
        DrawRemoveOptions();

        if (MissionPlan.AddedCount == 0 && MissionPlan.Mode is not (ModeSelect.LevelMode or ModeSelect.RelicMode))
        {
            ImGui.TextWrapped("You haven't added any missions yet.");
            if (ImGui.Button("Browse all missions"))
            {
                All_Missions.ShowList();
                P.mainWindow.OpenTab(WindowSelection.AllMissions);
            }
            if (MissionPlan.Mode == ModeSelect.AgendaMode)
                return;

            // The drone search doesn't need any missions, and this is the only spot for the orders
            ImGui.Separator();
        }

        // Something to look at when you first open the page
        if (SelectedId == 0 && MissionPlan.Groups.SelectMany(x => x.Rows).FirstOrDefault().Row is { } first)
            Select(MissionPlan.Next.MissionId != 0 ? MissionPlan.Next.MissionId : first.Id);

        var number = 0;
        foreach (var group in MissionPlan.Groups)
            DrawGroup(group, group.Type == null ? 0 : ++number);
    }

    // Shows whenever the list is what's being used
    private static void DrawRemoveOptions()
    {
        if (!MissionPlan.UsesList && MissionPlan.Mode != ModeSelect.AgendaMode)
            return;

        Toggle("Take missions off the list once they're gold", C.RemoveAfterGold, x => C.RemoveAfterGold = x,
            "If it's part of a sequence, it waits until the entire chain is gold.\nSame setting as \"Remove Mission Upon Gold Completion\"");
        if (C.RemoveAfterGold)
        {
            Toggle("But keep the normal ones", C.KeepARanks, x => C.KeepARanks = x,
                "Only takes off red alerts + weather/timed/sequence missions.\nSame setting as \"Keep A Rank missions and below\"", true);
        }
        ImGui.Separator();
    }

    private static void RelicToggles()
    {
        Toggle("Only use my missions", C.XPRelicOnlyEnabled, x => C.XPRelicOnlyEnabled = x, "Same setting as \"Relic Mode: Only Enabled\"");
        Toggle("Allow red alerts", C.Relic_IncludeCriticals, x => C.Relic_IncludeCriticals = x, "Same setting as \"Relic Mode: Allow Red Alerts\"", true);
    }

    /// <summary>Most of the modes don't care about what you've added, so that needs to be the first thing that you see</summary>
    private static void DrawModeNote()
    {
        var note = MissionPlan.Mode switch
        {
            ModeSelect.LevelMode => "Leveling picks one of these based on your level, and turns it in as soon as it has bronze. It doesn't use your added missions.",
            ModeSelect.AgendaMode => "Agenda goes by your goals. This list only gets used for the ones that are on \"Only my missions\", the other goals can take anything.",
            ModeSelect.RelicMode when MissionPlan.UsesList => "Out of your missions, these are the ones that Relic Grind can use. It goes through the groups in order, and takes the available one that's highest up.",
            ModeSelect.RelicMode => "Everything on this planet that Relic Grind can use for your class, best tool xp first. It goes through the groups in order, and takes the available one that's highest up.",
            _ => null,
        };
        if (note == null)
            return;

        using (ImRaii.PushColor(ImGuiCol.Text, MissionUi.Orange, !MissionPlan.UsesList && MissionPlan.Mode != ModeSelect.RelicMode))
            ImGui.TextWrapped(note);

        if (MissionPlan.Mode == ModeSelect.RelicMode)
        {
            RelicToggles();
            MissionUi.DrawStillNeeded(); // Has its own separator
            return;
        }

        if (MissionPlan.Mode == ModeSelect.AgendaMode)
        {
            if (ImGui.Button("Open your goals"))
                ShowGoals();
        }
        ImGui.Separator();
    }

    /// <summary>Same thing for every section: header, then a line of settings, then the missions</summary>
    private static void DrawGroup(PlanGroup group, int number)
    {
        using var id = ImRaii.PushId(group.Title);

        if (!DrawGroupHeader(group, number))
            return;

        if (group.Type is { } type)
            DrawGroupSettings(type);
        DrawGroupRows(group);
        ImGui.Spacing();
    }

    /// <returns>If the section is open</returns>
    private static bool DrawGroupHeader(PlanGroup group, int number)
    {
        var key = group.Type?.ToString() ?? group.Title;
        var open = group.Collapsed == C.MissionGroups_Toggled.Contains(key);
        var icon = GroupIcon(group.Type);

        var label = $"{(icon != null ? MissionUi.IconSpace() : "")}{(number > 0 ? $"{number}. " : "")}{group.Title}";
        if (group.Status.Length > 0)
            label += $"  ·  {group.Status}";

        // Overlap is so the arrows on top of it still get their own clicks
        ImGui.SetNextItemOpen(open);
        var nowOpen = ImGui.CollapsingHeader($"{label}###Header", ImGuiTreeNodeFlags.AllowItemOverlap);
        var min = ImGui.GetItemRectMin();
        var max = ImGui.GetItemRectMax();

        if (nowOpen != open)
        {
            if (!C.MissionGroups_Toggled.Remove(key))
                C.MissionGroups_Toggled.Add(key);
            C.SaveDebounced();
        }

        if (icon is { } groupIcon)
        {
            var x = min.X + ImGui.GetFontSize() + ImGui.GetStyle().FramePadding.X * 3;
            var size = new Vector2(max.Y - min.Y);
            MissionUi.PaintIconCentered(ImGui.GetWindowDrawList(), groupIcon, new Vector2(x, min.Y), size, ImGui.GetStyle().Colors[(int)ImGuiCol.Text]);
        }
        if (group.Type is { } type)
            DrawMoveButtons(type, min, max);

        return nowOpen;
    }

    private static FontAwesomeIcon? GroupIcon(MissionTypes? type) => type switch
    {
        MissionTypes.DroneSearch => FontAwesomeIcon.Robot,
        MissionTypes.Critical => FontAwesomeIcon.ExclamationTriangle,
        MissionTypes.Provisional => FontAwesomeIcon.CloudSun,
        MissionTypes.Standard => FontAwesomeIcon.List,
        MissionTypes.ToolMastery => FontAwesomeIcon.Wrench,
        _ => null,
    };

    #region Section settings

    // Everything in here is the same setting that's on the other pages, just closer to what it changes
    private static void DrawGroupSettings(MissionTypes type)
    {
        var relic = MissionPlan.Mode == ModeSelect.RelicMode;
        switch (type)
        {
            case MissionTypes.DroneSearch:
                DrawDroneSettings();
                break;

            case MissionTypes.Critical when relic:
                ImGui.TextDisabled(C.Relic_IncludeCriticals ? "Best tool xp first" : "Red alerts are turned off for Relic Grind");
                break;

            case MissionTypes.Critical:
                Toggle("Allow all classes", C.GrindOffClassRedAlert, x => C.GrindOffClassRedAlert = x, "Swaps over to a different class if one of its red alerts is up");
                break;

            case MissionTypes.Provisional:
                DrawProvisionalSettings();
                break;

            case MissionTypes.Standard:
                ImGui.TextDisabled(relic ? "Best tool xp first" : "Goes from the highest rank to the lowest: EX, A, B, C, D");
                if (!relic && ImGui.IsItemHovered())
                    ImGui.SetTooltip("The class you start on goes first, and then the other ones by the class order (that's in Provisional).\n" +
                        "If none of them have one available, it goes back to the class you started on and rerolls for that one.\nEach class needs a gearset");
                break;

            case MissionTypes.ToolMastery:
                ImGui.TextDisabled(C.MissionTypePrio.LastOrDefault() == MissionTypes.ToolMastery
                    ? "Gets checked at the very end"
                    : "Gets checked here, and one more time at the very end");
                break;
        }
    }

    private static void DrawDroneSettings()
    {
        Toggle("Do drone searches", C.Cosmodrone_Run, x => C.Cosmodrone_Run = x,
            "PLEASE NOTE. DO. NOT. LEAVE. THIS. ALONE. This is still being worked on heavily");

        MissionUi.NextItem(MissionUi.ButtonWidth("Dronebit settings"));
        if (ImGui.Button("Dronebit settings"))
            P.mainWindow.OpenTab(WindowSelection.DroneShopping);

        var text = "This planet doesn't have drone search";
        if (MoonRegistery.TryGetDronebit(MissionPlan.Who.Territory, out var dronebit))
        {
            PlayerHelper.GetItemCount(dronebit.boxId, out var boxes);
            text = $"Goes to the drone if there's one out, otherwise it uses one of your boxes (you have {boxes})";
        }
        using var wrap = ImRaii.TextWrapPos(0f);
        using var dim = ImRaii.PushColor(ImGuiCol.Text, ImGui.GetStyle().Colors[(int)ImGuiCol.TextDisabled]);
        ImGui.TextUnformatted(text);
    }

    private static void DrawProvisionalSettings()
    {
        DrawOtherPlanetSettings();

        ImGui.AlignTextToFramePadding();
        ImGui.TextDisabled("Type order");
        var changed = MissionUi.OrderStrip("ICE_TypeOrder", C.MissionPrio, x => ProvisionalInfo(x).Name,
            x => ImGui.GetFrameHeight() + ImGui.CalcTextSize(ProvisionalInfo(x).Name).X + ImGui.GetStyle().FramePadding.X * 2,
            (draw, x, pos, size) =>
            {
                var (icon, name) = ProvisionalInfo(x);
                var text = ImGui.GetStyle().Colors[(int)ImGuiCol.Text];
                MissionUi.PaintIconCentered(draw, icon, pos, new Vector2(size.Y), text);
                draw.AddText(pos + new Vector2(size.Y + ImGui.GetStyle().FramePadding.X, (size.Y - ImGui.GetTextLineHeight()) * 0.5f), ImGui.GetColorU32(text), name);
            });

        // Goes next to the type order if the entire thing fits
        changed |= DrawClassOrder("Which class goes first when there's multiple of the same type up.\nThe other sections sort by this too, but for the normal missions the class you start on always goes first");
        if (changed)
        {
            C.SaveDebounced();
            MissionPlan.SetDirty();
        }
    }

    /// <summary>The agenda goals go by this too. You need to save it yourself if it changed</summary>
    internal static bool DrawClassOrder(string tooltip, bool newLine = false)
    {
        if (!newLine)
            MissionUi.NextItem(ImGui.CalcTextSize("Class order").X + C.JobPrio.Count * (ImGui.GetFrameHeight() + ImGui.GetStyle().ItemSpacing.X));
        ImGui.AlignTextToFramePadding();
        ImGui.TextDisabled("Class order");
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip(tooltip);

        return MissionUi.OrderStrip("ICE_ClassOrder", C.JobPrio, CosmicHelper.GetJobName, _ => ImGui.GetFrameHeight(), (draw, job, pos, size) =>
        {
            if (CosmicHelper.ClassInfoDict.TryGetValue(job, out var info))
                draw.AddImage(info.JobIcon.GetWrapOrEmpty().Handle, pos, pos + size, Vector2.Zero, Vector2.One, ImGui.GetColorU32(Vector4.One));
        });
    }

    private static void DrawOtherPlanetSettings()
    {
        // Neither of these would do anything without it
        if (MissionPlan.NeedsMtr)
        {
            ImGui.TextDisabled("Needs MappingTheRealm for the other planets");
            if (ImGui.IsItemHovered())
                ImGui.SetTooltip("With it, it also goes to the other planets for your weather/timed/sequence missions.\nWithout it, it only does the ones on the planet you're on");
            return;
        }

        ButtonToggle(FontAwesomeIcon.Tasks, "Everything there", C.OtherPlanet_DoEverything, x => C.OtherPlanet_DoEverything = x,
            "When one of your weather/timed/sequence missions is up on another planet, it goes there and keeps doing those until the weather/time is over.\n" +
            "With this on it also does the rest of your missions on that planet: the normal ones to fill the time, and red alerts if one is up while it's there.\n" +
            "Once there's nothing left to do on your planet, it also goes to the other ones just for those (one time each).", true);

        var early = C.OtherPlanet_LeaveEarly;
        if (MissionUi.LabelToggle(FontAwesomeIcon.HourglassHalf, "LeaveEarly", early > 0 ? $"Early: {early} min" : "Early: off",
            "How long before the weather/time starts it can already head over, so it's at the right spot once it does.\nIt still finishes the mission that it's on first. Off = waits until it's up\nClick to change it", early > 0))
            ImGui.OpenPopup("##LeaveEarlyPopup");
        DrawPopup("##LeaveEarlyPopup", DrawLeaveEarly);
    }

    private static void DrawLeaveEarly()
    {
        ImGui.TextDisabled("Minutes to leave early");

        var minutes = C.OtherPlanet_LeaveEarly;
        ImGui.SetNextItemWidth(200f * ImGuiHelpers.GlobalScale);
        if (ImGui.SliderInt("##LeaveEarly", ref minutes, 0, 15, minutes > 0 ? "%d min" : "Off", ImGuiSliderFlags.AlwaysClamp))
        {
            C.OtherPlanet_LeaveEarly = minutes;
            C.SaveDebounced();
            MissionPlan.SetDirty();
        }
    }

    private static void ButtonToggle(FontAwesomeIcon icon, string label, bool value, Action<bool> set, string tooltip, bool newLine = false)
    {
        if (!MissionUi.LabelToggle(icon, label, label, $"{label}: {(value ? "ON" : "OFF")}\n{tooltip}", value, newLine))
            return;

        set(!value);
        C.SaveDebounced();
        MissionPlan.SetDirty();
    }

    private static (FontAwesomeIcon Icon, string Name) ProvisionalInfo(ProvisionalTypes type) => type switch
    {
        ProvisionalTypes.ProvisionalWeather => (FontAwesomeIcon.Cloud, "Weather"),
        ProvisionalTypes.ProvisionalSequential => (FontAwesomeIcon.ListOl, "Sequence"),
        ProvisionalTypes.ProvisionalTimed => (FontAwesomeIcon.Clock, "Timed"),
        _ => (FontAwesomeIcon.Question, type.ToString()),
    };

    private static void Toggle(string label, bool value, Action<bool> set, string tooltip, bool sameLine = false)
    {
        if (sameLine)
            MissionUi.NextItem(ImGui.GetFrameHeight() + ImGui.GetStyle().ItemInnerSpacing.X + ImGui.CalcTextSize(label).X);

        if (ImGui.Checkbox(label, ref value))
        {
            set(value);
            C.SaveDebounced();
            MissionPlan.SetDirty();
        }
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip(tooltip);
    }

    #endregion

    private static void DrawGroupRows(PlanGroup group)
    {
        var rowHeight = ImGui.GetFrameHeight();
        foreach (var (row, value) in group.Rows)
        {
            if (MissionUi.DrawRow(row, value, row.Id == SelectedId, rowHeight, group.Button))
                Select(row.Id);
        }
    }

    /// <summary>Goes on top of the header, on the right side</summary>
    private static void DrawMoveButtons(MissionTypes type, Vector2 headerMin, Vector2 headerMax)
    {
        var index = C.MissionTypePrio.IndexOf(type);
        if (index < 0)
            return;

        // Relic hides some of the sections, so this goes by the ones that you can see
        var shown = MissionPlan.Groups.Where(x => x.Type != null).Select(x => C.MissionTypePrio.IndexOf(x.Type!.Value)).Where(x => x >= 0).ToList();
        var spot = shown.IndexOf(index);
        var above = spot > 0 ? shown[spot - 1] : -1;
        var below = spot >= 0 && spot < shown.Count - 1 ? shown[spot + 1] : -1;

        var cursor = ImGui.GetCursorScreenPos();
        var size = headerMax.Y - headerMin.Y;
        ImGui.SetCursorScreenPos(new Vector2(headerMax.X - size * 2 - 4f * ImGuiHelpers.GlobalScale, headerMin.Y));
        MoveButton("##up", ImGuiDir.Up, index, above, "Check this sooner");
        ImGui.SameLine(0, 2f * ImGuiHelpers.GlobalScale);
        MoveButton("##down", ImGuiDir.Down, index, below, "Check this later");
        ImGui.SetCursorScreenPos(cursor);
    }

    // Not using ImRaii.Disabled here, a disabled button lets the click through and that would fold the section
    private static void MoveButton(string id, ImGuiDir direction, int from, int to, string tooltip)
    {
        var canMove = to >= 0;
        using (ImRaii.PushStyle(ImGuiStyleVar.Alpha, ImGui.GetStyle().Alpha * 0.35f, !canMove))
        {
            if (ImGui.ArrowButton(id, direction) && canMove)
                Swap(from, to);
        }
        if (canMove && ImGui.IsItemHovered())
            ImGui.SetTooltip(tooltip);
    }

    private static void Swap(int from, int to)
    {
        (C.MissionTypePrio[from], C.MissionTypePrio[to]) = (C.MissionTypePrio[to], C.MissionTypePrio[from]);
        C.SaveDebounced();
        MissionPlan.SetDirty();
    }

    #endregion
}
