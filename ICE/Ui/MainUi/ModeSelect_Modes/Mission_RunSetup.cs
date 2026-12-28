using Dalamud.Interface.Utility.Raii;
using ECommons.GameHelpers;
using ICE.Utilities.Cosmic_Helper;

namespace ICE.Ui.MainUi.ModeSelect_Modes;

internal partial class Mission_Setup
{
    private static long nextPreview;
    private static string preview = "";

    private static void RunSetup()
    {
        bool idle = SchedulerMain.State == IceState.Idle;
        using (ImRaii.Disabled(!idle))
        {
            bool agenda = C.SelectedMode == ModeSelect.AgendaMode;
            bool cycling = SchedulerMain.CycleSelected;
            if (C.SelectedMode == ModeSelect.RelicMode)
                RelicClass();
            else
                ClassOptions(agenda, cycling);

            switch (C.SelectedMode)
            {
                case ModeSelect.Standard:
                    ImGui.TextWrapped("Check missions below to farm them. Unavailable selections may require a board reroll.");
                    break;
                case ModeSelect.RelicMode:
                    RelicOptions();
                    break;
                case ModeSelect.LevelMode:
                    ImGui.TextWrapped("Uses leveling routes for your level bracket. Table selections are ignored. Set the target in Stop When...");
                    break;
                case ModeSelect.MissionGoldMode:
                    ImGui.TextWrapped("Hunts missing gold medals and required sequence steps. Table selections are ignored.");
                    break;
                case ModeSelect.AgendaMode:
                    if (ImGui.Button($"Edit Cosmic Agenda ({C.Cosmic_Agenda.Count})"))
                        C.SelectedTab = WindowSelection.CosmicAgenda;
                    ImGui.SameLine();
                    ImGui.TextWrapped(C.FocusJob == 0 ? "Runs each row in order and skips finished goals." :
                        $"Only runs {(Job)C.FocusJob} rows. Other classes stay in the agenda.");
                    if (C.Cosmic_Agenda.Any(x => x.SelectedMode == ModeSelect.RelicMode))
                        RelicOptions();
                    else if (C.Cosmic_Agenda.Count == 0)
                        ImGui.TextWrapped("Add a class and goal in Cosmic Agenda to start.");

                    break;
            }

            if (cycling || C.SelectedMode is ModeSelect.Standard or ModeSelect.RelicMode or ModeSelect.AgendaMode)
            {
                bool wait = C.WaitForBoard;
                if (ImGui.Checkbox("Wait instead of rerolling", ref wait))
                {
                    C.WaitForBoard = wait;
                    C.Save();
                }
                if (!wait)
                {
                    ImGui.SameLine();
                    int limit = C.RerollLimit;
                    ImGui.SetNextItemWidth(125);
                    if (ImGui.SliderInt("Max rerolls (0 stops)", ref limit, 0, 50))
                    {
                        C.RerollLimit = Math.Clamp(limit, 0, 50);
                        C.SaveDebounced();
                    }
                }
                ImGuiEx.HelpMarker("ICE can accept and abandon a mission to refresh the board. The counter resets after a match. Waiting checks every 15 seconds.");
            }
        }

        if (idle && !SchedulerMain.CycleSelected && Player.Available && PlayerHelper.IsInCosmicZone() &&
            C.SelectedMode is ModeSelect.Standard or ModeSelect.RelicMode)
        {
            if (Environment.TickCount64 >= nextPreview)
            {
                nextPreview = Environment.TickCount64 + 500;
                uint job = SchedulerMain.Focused ? C.FocusJob : (uint)Player.Job;
                uint zone = Player.Territory.RowId;
                preview = "";
                if (C.SelectedMode == ModeSelect.Standard)
                {
                    int enabled = CosmicHelper.SheetMissionDict.Count(x => x.Value.TerritoryId == zone &&
                        x.Value.Jobs.Contains(job) && (C.FocusJob == 0 || x.Value.Jobs.Count == 1) &&
                        !x.Value.IsProvisional && !x.Value.IsCritical && !x.Value.IsMaster &&
                        C.MissionConfig.TryGetValue(x.Key, out var cfg) && cfg.Enabled);
                    preview = $"{(Job)job} · {enabled} basic missions enabled here" +
                        (enabled == 0 ? " · Select missions or wait for enabled special missions." : "");
                }
                else if (CosmicHelper.Cosmic_ClassInfo().TryGetValue(job, out var tool))
                {
                    var cap = CosmicMoonRegistry.GetMaxRelicStage(zone);
                    preview = $"{(Job)job} · Stage {tool.Stage_Current} · Moon cap {cap}";
                    if (tool.CurrentExp.Count == 0) preview += " · Research unavailable";
                    else if (C.StopAtRelicLv && C.RelicLv > cap) preview += " · Target requires another moon";
                    else if (tool.Stage_Current < cap && tool.CurrentExp.Values.All(x => x.Current >= x.Needed))
                        preview += " · Upgrade ready";
                }
            }
            ImGui.TextWrapped(preview);
        }
        if (!string.IsNullOrEmpty(SchedulerMain.RunStatus))
            ImGui.TextWrapped($"{(idle ? "Last run" : SchedulerMain.State.ToString())} · {SchedulerMain.RunStatus}");
        ImGui.Separator();
    }

    private static void ClassOptions(bool agenda, bool cycling)
    {
        const string cycleLabel = "Cycle applicable classes";
        string defaultFocus = agenda ? "All agenda classes" : "Use equipped class";
        string focus = C.FocusJob != 0 ? $"{CosmicHelper.GetJobName(C.FocusJob)} only"
            : cycling ? cycleLabel : defaultFocus;
        ImGui.SetNextItemWidth(220);
        if (ImGui.BeginCombo("Focus class", focus))
        {
            if (ImGui.Selectable(defaultFocus, C.FocusJob == 0 && !cycling))
            {
                C.FocusJob = 0;
                if (!agenda) C.CycleClasses = false;
                C.Save();
            }
            if (!agenda && ImGui.Selectable(cycleLabel, cycling))
            {
                C.FocusJob = 0;
                C.CycleClasses = true;
                C.Save();
            }
            foreach (uint job in Cosmic_Agenda.JobOptions)
            {
                if (ImGui.Selectable($"{CosmicHelper.GetJobName(job)} only", C.FocusJob == job))
                {
                    C.FocusJob = job;
                    C.CycleClasses = false;
                    C.Save();
                }
            }
            ImGui.EndCombo();
        }
        if (cycling)
        {
            ImGui.SameLine();
            ImGuiEx.HelpMarker("Starts with your equipped class, then follows Job Priority. Skips locked classes, missing gearsets and dual-class missions. Table filters only change the view.");
            ImGui.TextWrapped("Rotates after each mission. Skips classes without matching work.");
        }
        else
        {
            ImGui.SameLine();
            ImGui.TextDisabled(C.FocusJob == 0 ? "Table filters only change the view." : "Excludes dual-class and off-class missions.");
        }
    }

    private static void RelicClass()
    {
        ImGui.AlignTextToFramePadding();
        ImGui.Text("Class:");
        ImGui.SameLine();
        ImGui.SetNextItemWidth(ImGui.CalcTextSize("Active").X + 2 * ImGui.GetFrameHeight());
        bool cycle = SchedulerMain.CycleSelected;
        if (ImGui.BeginCombo("##RelicClass", cycle ? "Cycle" : "Active"))
        {
            if (ImGui.Selectable("Cycle", cycle))
            {
                C.CycleRelicClasses = true;
                C.Save();
            }
            if (ImGui.Selectable("Active", !cycle))
            {
                C.CycleRelicClasses = false;
                C.Save();
            }
            ImGui.EndCombo();
        }
        if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            ImGui.SetTooltip("Active uses the class equipped at Start. Cycle starts there, then follows job priority.\nBoth skip dual-class missions. Cycle skips classes without a gearset or useful work.");

        float width = ImGui.CalcTextSize("|").X + ImGui.CalcTextSize("When Ready:").X + ReadyWidth + 3 * ImGui.GetStyle().ItemSpacing.X;
        if (ImGui.GetContentRegionAvail().X > ImGui.GetItemRectMax().X - ImGui.GetCursorScreenPos().X + width)
        {
            ImGui.SameLine();
            ImGui.TextDisabled("|");
            ImGui.SameLine();
        }
    }

    private static float ReadyWidth => ImGui.CalcTextSize("Bank until full").X + 2 * ImGui.GetFrameHeight();

    private static void RelicOptions()
    {
        int policy = C.TurninRelic ? 1 : C.BankRelicXp && !C.StopOnceRelicFinished ? 2 : 0;
        string[] choices = ["Stop", "Auto upgrade", "Bank until full"];
        ImGui.AlignTextToFramePadding();
        ImGui.Text("When Ready:");
        ImGui.SameLine();
        ImGui.SetNextItemWidth(ReadyWidth);
        if (ImGui.BeginCombo("##RelicReady", choices[policy]))
        {
            for (int i = 0; i < choices.Length; i++)
            {
                if (!ImGui.Selectable(choices[i], policy == i)) continue;
                C.TurninRelic = i == 1;
                C.BankRelicXp = i == 2;
                if (i == 2) C.StopOnceRelicFinished = false;
                C.Save();
            }
            ImGui.EndCombo();
        }
        if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            ImGui.SetTooltip(SchedulerMain.CycleSelected
                ? "Stop moves to the next class when an upgrade is ready. Bank until full waits until all XP bars are full."
                : "Stop pauses for a manual upgrade. Bank until full keeps earning research XP until all bars are full.");
        if (C.TurninRelic)
        {
            if (ImGui.GetContentRegionAvail().X > ImGui.GetItemRectMax().X - ImGui.GetCursorScreenPos().X + ImGui.CalcTextSize("Turn-in gearset").X + ImGui.GetFrameHeight())
                ImGui.SameLine();
            if (ImGui.Button("Turn-in gearset")) C.SelectedTab = WindowSelection.CharacterSettings;
            ImGui.TextWrapped(Char_Info.Relic_SwapJob
                ? $"Temporary job: {(Job)Char_Info.Relic_BattleJob}. Automatic turn-in takes priority over Stop @ Relic Complete."
                : "Unequip the relic or configure a temporary battle job for automatic turn-in.");
        }
        if (C.SelectedMode == ModeSelect.AgendaMode) return;
        bool target = C.StopAtRelicLv;
        if (ImGui.Checkbox(SchedulerMain.CycleSelected ? "Target stage per class" : "Stop at stage", ref target))
        {
            C.StopAtRelicLv = target;
            C.Save();
        }
        if (target)
        {
            ImGui.SameLine();
            int stage = C.RelicLv;
            ImGui.SetNextItemWidth(130);
            if (ImGui.SliderInt("##TargetStage", ref stage, 1, CosmicMoonRegistry.HighestMaxRelicStage))
            {
                C.RelicLv = Math.Clamp(stage, 1, CosmicMoonRegistry.HighestMaxRelicStage);
                C.SaveDebounced();
            }
        }
        else ImGuiEx.HelpMarker(SchedulerMain.CycleSelected ? "Moves on at full research." : "Stops when research is full on this moon.");
        bool restrict = C.XPRelicOnlyEnabled;
        if (ImGui.Checkbox("Only checked missions", ref restrict))
        {
            C.XPRelicOnlyEnabled = restrict;
            C.Save();
        }
        if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            ImGui.SetTooltip("Leave unchecked to automatically select research rewards and rank unlocks.");
        ImGui.SameLine();
        bool critical = C.Relic_IncludeCriticals;
        if (ImGui.Checkbox("Include red alerts", ref critical))
        {
            C.Relic_IncludeCriticals = critical;
            C.Save();
        }
    }
}
