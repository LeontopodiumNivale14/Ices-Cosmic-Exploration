using Dalamud.Game.ClientState.Conditions;
using ECommons.GameHelpers;
using ICE.Utilities.Cosmic_Helper;
using TerraFX.Interop.Windows;
using static ECommons.UIHelpers.AddonMasterImplementations.AddonMaster;

namespace ICE.Scheduler.Tasks
{
    internal static class Task_CheckState
    {
        public static void Enqueue()
        {

            P.TaskManager.Enqueue(() => CheckStateV2(), "Checking to see what state we should be in");
        }

        private static void UpdateMissionState(uint missionId)
        {
            // Clearing the current mission modifiers.
            SchedulerMain.MissionState = MissionAttributes.None;

            // Grabbing the mission info from the dictionary entry
            var missionDictInfo = CosmicHelper.SheetMissionDict[missionId];

            // Updating the Mission state to be the same as the current mission that's fired.
            SchedulerMain.MissionState = missionDictInfo.Attributes;
        }
        private static bool? CheckStateV2()
        {
            string tag = "Task: Check State";

            IceLogging.Verbose("Updating the mission completion status", tag);
            CosmicHelper.Update_MissionCompletion();

            IceLogging.Verbose("We've started fresh from start (or atleast was in a state to start). So we're going to see where we need to go from here", tag);

            var currentMode = Mission_Settings.RelicRun != null ? ModeSelect.AgendaMode : C.SelectedMode;
            var currentMissionId = CosmicHelper.CurrentLunarMission;
            if (CosmicHelper.CurrentLunarMission != 0)
                UpdateMissionState(currentMissionId);

            if (GenericHelpers.TryGetAddonMaster<WKSLottery>("WKSLottery", out var lottery) && lottery.IsAddonReady)
            {
                IceLogging.Info("We are currently gambling at the wheel, so going to continue on with that and wait for it to finish", tag);
                SchedulerMain.State = IceState.Gambling;
                return true;
            }
            else if (currentMissionId != 0)
            {
                if (SchedulerMain.SingleClassMissions && CosmicHelper.SheetMissionDict.TryGetValue(currentMissionId, out var active) &&
                    (active.Jobs.Count != 1 || active.Jobs[0] != Mission_Settings.SelectedJob))
                    return SchedulerMain.StopRun("The active mission conflicts with class focus. Finish it manually or clear focus.");
                IceLogging.Verbose($"Currently in the middle of a mission: {CosmicHelper.CurrentLunarMission}. Checking the state of what we should do");
                if (GenericHelpers.TryGetAddonMaster<WKSMissionInfomation>("WKSMissionInfomation", out var missionInfo) && missionInfo.IsAddonReady)
                {
                    IceLogging.Debug($"Mission Infomation was active, checking if a mission is timed out.");
                    if (CosmicHandler.IsMissionTimedOut())
                    {
                        // Mission time has reached 0, checking the score/aborting if necessary
                        IceLogging.Info("Mission is currently timed out. Going to abandon the mission state", "[Task: Check State]");
                        SchedulerMain.State = IceState.AbandonMission;
                        P.TaskManager.Tasks.Clear();
                        return true;
                    }
                    else
                    {
                        IceLogging.Debug($"Mission isn't timed out... checking other states");
                        UpdateMissionState(currentMissionId);
                        C.MissionConfig.TryGetValue(currentMissionId, out var config);

                        var s = SchedulerMain.MissionState;
                        bool dualMission = (s.HasFlag(MissionAttributes.Craft) && (s.HasFlag(MissionAttributes.Gather) || s.HasFlag(MissionAttributes.Fish)));
                        // In the middle of a dual mission. 
                        // First, checking to see if you're in the middle of a gathering or crafting action
                        if (C.OnlyGrabMission_Debug || UnsupportedMissions.Ids.Contains(currentMissionId))
                        {
                            // TODO: Remove this once properly coded
                            if (s.HasFlag(MissionAttributes.Fish))
                            {
                                IceLogging.Info("Currently not built in/supported yet. Swapping to manual mode");
                            }
                            else
                            {
                                IceLogging.Info($"You have either manual mode enabled, or you have OnlyGrabMission enabled. Swapping to manual mode state");
                            }
                            SchedulerMain.State = IceState.ManualMode;
                        }
                        else if (dualMission)
                        {
                            IceLogging.Info("We're in a dual craft mission, going to kick it over there", "[Task: Check State]");
                            Mission_Settings.ResetNodeCounter();
                            SchedulerMain.State = IceState.DualClass;
                        }
                        else if (Svc.Condition[ConditionFlag.Crafting] || P.Artisan.IsBusy())
                        {
                            IceLogging.Info("We are on a crafter, and either in the middle of crafting or need to start.", "[Task: Check State]");
                            SchedulerMain.State = IceState.Craft;
                        }
                        else if (Svc.Condition[ConditionFlag.Gathering])
                        {
                            Mission_Settings.ResetNodeCounter();
                            IceLogging.Info("On a gathering class, kicking over to the gathering action", "[Task: Check State]");
                            SchedulerMain.State = IceState.Gather;
                        }
                        else if (s.HasFlag(MissionAttributes.Fish))
                        {
                            IceLogging.Debug("We seem to be in the middle of a fishing mission. Going to check presets");
							var missionConfig = C.MissionConfig[currentMissionId];
							if (config.Use_BuildinPreset)
							{
								IceLogging.Debug("Use Built-In Presets Checked. Resetting/Importing presets.");
								P.AutoHook.DeleteAllAnonymousPresets();
								Task_ExecuteMission.FishingTask(currentMissionId);
							}
							else
							{
								IceLogging.Debug("Use Built-In Presets Unchecked. Setting configured preset.");
								string presetName = missionConfig.AutoHookPresetName;
								P.AutoHook.SetPreset(presetName);
							}
                            SchedulerMain.State = IceState.ScoreCheck;
                        }
                        else
                        {
                            // Not currently in the middle of an action, so time to check score and go from there.
                            IceLogging.Debug("Not in the middle of an action, swapping to score checking", "[Task_CheckState]");
                            SchedulerMain.State = IceState.ScoreCheck;
                        }

                        return true;
                    }
                }
                else
                {
                    // The mission info (the one that contains the timer + current score while a mission is active) isn't loaded. Going to fix that.
                    if (EzThrottler.Throttle("Attempting to open the mission information window"))
                    {
                        IceLogging.Info("Opening the mission information window, you're in the middle of one!", "[Check State]");
                        CosmicHelper.OpenStellarMission();
                    }
                    return false;
                }
            }
            else if (currentMode == ModeSelect.AgendaMode)
            {
                // A relic run only stops at its stage goal; the credit and gold stops belong to the user's own agenda.
                if (Mission_Settings.RelicRun == null)
                {
                    if (C.StopOnceHitLunarCredits)
                    {
                        var territory = Player.Territory.RowId;
                        if (!CosmicMoonRegistry.TryGetPlanetCreditItemId(territory, out var itemId))
                            return false;

                        PlayerHelper.GetItemCount(itemId, out var credits);
                        if (credits >= C.LunarCreditsCap)
                        {
                            string message = $"You've either hit the Lunar Credit threshold, or gone above it.\n" +
                                             $"Stopping I.C.E.";
                            return SchedulerMain.StopRun(message);
                        }
                    }
                    if (C.StopOnceHitCosmoCredits && !C.BuyItems)
                    {
                        if (GenericHelpers.TryGetAddonMaster<WKSHud>("WKSHud", out var hud) && hud.IsAddonReady && (hud.CosmoCredit >= C.CosmoCreditsCap))
                        {
                            return SchedulerMain.StopRun($"Stopping the plugin as you have {hud.CosmoCredit} Cosmocredits.");
                        }
                    }

                    if (TryStopWhenStandardMissionsGolded(tag) == true)
                        return true;
                }

                IceLogging.Verbose("We're currently in agenda mode. We need to check to see if we have anything even in the agenda before we continue", tag);
                if (Mission_Settings.Agenda.Count > 0)
                {
                    IceLogging.Verbose($"We have a task list that we need to complete! Going to swap over to check and see what goal we need to complete");
                    P.TaskManager.Enqueue(() => AgendaCheck(), "Start Mode: Agenda Check");
                    return true;
                }
                else
                {
                    IceLogging.Error($"We're currently set in agenda mode, and it says we have none... if you believe this is an error, and you can prove that" +
                        $"you have setup your agenda to do as you want, please let me know <3", tag);
                    return SchedulerMain.StopRun($"Agenda is currently empty. Please add items");
                }
            }
            else
            {
                if (SchedulerMain.Cycle is { } cycle)
                {
                    if (cycle.RotateAfterMission) cycle.Rotate();
                    Mission_Settings.SelectedJob = cycle.Current;
                }
                Mission_Settings.Mode = currentMode;
                var jobId = Mission_Settings.SelectedJob;

                IceLogging.Info("We have a pre-selected mode enabled. So we're just going to run that down till we're told to stop\n" +
                    $"Selected Mode: {currentMode}\n" +
                    $"Main job for basic missions: {jobId}", tag);
                IceLogging.Info("We're going to do our standard check of [If we need to stop] and [What we need to do before a mission]", tag);

                var cosmicClassInfo = CosmicHelper.Cosmic_ClassInfo();
                if (SchedulerMain.Cycle != null && currentMode == ModeSelect.LevelMode)
                {
                    int goal = C.StopWhenLevel ? C.TargetLevel : 100;
                    if (Player.GetLevel((Job)jobId) >= goal)
                        return SchedulerMain.FinishClass($"Level {goal} reached.");
                }

                if (C.StopWhenLevel)
                {
                    var level = Player.GetLevel((Job)jobId);
                    if (level >= C.TargetLevel)
                    {
                        string message = "Stop At Player Level is enabled. \n" +
                                        $"Your current level is: {Player.Level} and Goal: {C.TargetLevel}";
                        return SchedulerMain.StopRun(message);
                    }
                }
                if (C.StopOnceHitCosmicScore)
                {
                    var currentScore = cosmicClassInfo[jobId].Score;
                    if (currentScore >= C.CosmicScoreCap)
                    {
                        string message = "Stop At Cosmic Score is enabled. \n" +
                            $"Your current level is: {currentScore} and Goal: {C.CosmicScoreCap}";
                        return SchedulerMain.StopRun(message);
                    }
                }
                if (C.StopOnceHitLunarCredits)
                {
                    var territory = Player.Territory.RowId;
                    if (!CosmicMoonRegistry.TryGetPlanetCreditItemId(territory, out var itemId))
                        return false;

                    PlayerHelper.GetItemCount(itemId, out var credits);
                    if (credits >= C.LunarCreditsCap)
                    {
                        string message = $"You've either hit the Lunar Credit threshold, or gone above it. Stopping";
                        return SchedulerMain.StopRun(message);
                    }
                }
                if (C.StopOnceHitCosmoCredits && !C.BuyItems)
                {
                    if (PlayerHelper.GetItemCount(CosmicHelper.CosmoCreditItemId, out var amount) && amount >= C.CosmoCreditsCap)
                    {
                        return SchedulerMain.StopRun($"Stopping the plugin as you have {amount} Cosmocredits.");
                    }
                }
                if (C.StopOnceRelicFinished && currentMode != ModeSelect.RelicMode)
                {
                    var tool = cosmicClassInfo[jobId];
                    if (tool.CurrentExp.Count == 0 && SchedulerMain.Cycle != null && cosmicClassInfo.Values.Any(x => x.CurrentExp.Count > 0))
                        return SchedulerMain.FinishClass("No usable tool research on this moon.");
                    if (tool.CurrentExp.Count == 0) return WaitForResearch(jobId);
                    SchedulerMain.ResearchWaitStarted = 0;
                    if (tool.Stage_Current < tool.Stage_Next)
                    {
                        if (!C.TurninRelic && tool.CurrentExp.Values.All(x => x.Current >= x.Needed))
                            return SchedulerMain.FinishClass($"{(Job)jobId} tool is ready for an upgrade.");
                    }
                    else if (tool.CurrentExp.Values.All(x => x.Current >= x.Max))
                        return SchedulerMain.FinishClass($"{(Job)jobId} research is full on this moon.");
                }
                if (C.StopAtRelicLv && !(SchedulerMain.Cycle != null && currentMode == ModeSelect.RelicMode))
                {
                    var relicInfo = cosmicClassInfo[(uint)jobId];
                    // if 15 <= 20
                    if (C.RelicLv <= relicInfo.Stage_Current)
                    {
                        return SchedulerMain.FinishClass($"Tool stage {relicInfo.Stage_Current} reached the target of {C.RelicLv}.");
                    }
                }
                if (C.StopWhenMasteryComplete)
                {
                    var mastery = cosmicClassInfo[jobId];
                    if (C.MasteryCap <= mastery.Mastery)
                    {
                        return SchedulerMain.StopRun($"Stopping the plugin as your mastery score is at {mastery.Mastery} and your goal was: {C.MasteryCap}");
                    }
                }

                if (TryStopWhenStandardMissionsGolded(tag) == true)
                    return true;

                IceLogging.Info("We have passed all stop when checks. So going to just do a general check on what we need to do", tag);
                P.TaskManager.Enqueue(() => HubActivityCheck(), "Checking for reasons to go to hub");
            }

            return true;
        }
        private static bool? TryStopWhenStandardMissionsGolded(string tag)
        {
            if (!C.StopOnceStandardMissionsGolded || !PlayerHelper.IsInCosmicZone())
                return null;

            var jobId = Mission_Settings.SelectedJob;
            var territory = Player.Territory.RowId;
            var (golded, total) = CosmicHelper.CountStandardMissionGold(jobId, territory);
            if (total == 0 || golded < total)
                return null;

            var jobName = CosmicHelper.ClassInfoDict.TryGetValue(jobId, out var jobClass) ? jobClass.JobName : jobId.ToString();
            var moonName = CosmicMoonRegistry.GetDisplayName(territory);
            string message = $"Stop When Standard Missions Golded is enabled.\n" +
                             $"All {total} standard missions are gold for {jobName} on {moonName} ({golded}/{total}).";
            return SchedulerMain.FinishClass(message);
        }
        private static bool? AgendaCheck()
        {
            string tag = "[Agenda Check]";

            var agenda = Mission_Settings.Agenda;
            var relicProgress = CosmicHelper.Cosmic_ClassInfo();
            PlayerHelper.GetItemCount(CosmicHelper.CosmoCreditItemId, out var creditAmount);
            int planetCreditAmount = 10000;
            var territory = Player.Territory.RowId;
            if (PlayerHelper.IsInCosmicZone())
            {
                if (CosmicMoonRegistry.TryGetPlanetCreditItemId(territory, out var planetCreditId))
                    PlayerHelper.GetItemCount(planetCreditId, out planetCreditAmount);
            }

            // Dronebits exist on Oizys and Auxesia only — TryGetValue avoids throwing on Sinus/Phaenna
            int dronebitAmount = 5000;
            if (CosmicMoonRegistry.TryGetDronebit(territory, out var dronebit))
                PlayerHelper.GetItemCount(dronebit.creditId, out dronebitAmount);

            IceLogging.Verbose("Checking to see which one we're going to start (if any)", tag);

            if (SchedulerMain.Focused && !agenda.Any(x => x.SelectedJob == C.FocusJob))
                return SchedulerMain.StopRun($"No agenda rows for {(Job)C.FocusJob}. Change focus or add a goal.");

            foreach (var entry in agenda)
            {
                IceLogging.Verbose($"Checking:\n" +
                    $"Job: {entry.SelectedJob}\n" +
                    $"Agenda: {entry.SelectedMode}");

                var job = entry.SelectedJob;
                if (SchedulerMain.Focused && !MissionPolicy.MatchesFocus(C.FocusJob, job))
                    continue;
                var relicInfo = relicProgress[job];

                var relicLevel = relicInfo.Stage_Current;
                var classScore = relicInfo.Score;
                var masteryScore = relicInfo.Mastery;
                var level = Player.GetLevel((Job)job);

                if (entry.SelectedOption == PlaylistOptions.ToolMaxExp && relicInfo.CurrentExp.Count == 0)
                    return WaitForResearch(job);

                bool MaxLevelExp = true;
                foreach (var exp in relicInfo.CurrentExp)
                {
                    if (relicInfo.Stage_Current < relicInfo.Stage_Next)
                    {
                        MaxLevelExp = false;
                        break;
                    }

                    if (exp.Value.Current != exp.Value.Max)
                    {
                        MaxLevelExp = false;
                        break;
                    }
                }

                var sheetInfo = CosmicHelper.SheetMissionDict.Where(x => x.Value.Jobs.Contains(job))
                    .Where(x => x.Value.TerritoryId == Player.Territory.RowId);

                var totalCompleted = sheetInfo.Where(x => x.Value.CompletionStatus is CosmicHelper.Status.Completed).ToList().Count();
                var totalMissions = sheetInfo.Count();

                var goal = entry.SelectedOption;
                bool achieved = false;

                if (CosmicMoonRegistry.IsMaxRelicPlaylistGoal(goal))
                    achieved = relicLevel >= CosmicMoonRegistry.GetMaxRelicGoal(goal);
                else
                achieved = goal switch
                {
                    PlaylistOptions.SelectedRelicLv => relicLevel >= entry.SelectedRelicLevel,
                    PlaylistOptions.CreditAmount => creditAmount >= entry.CreditAmount,
                    PlaylistOptions.PlanetAmount => planetCreditAmount >= entry.PlanetAmount,
                    PlaylistOptions.DronebitAmount => dronebitAmount >= entry.DronebitAmount,
                    PlaylistOptions.ClassLevel => level >= entry.ClassLevel,
                    PlaylistOptions.ClassScore => classScore >= entry.ClassScore,
                    PlaylistOptions.ToolMaxExp => MaxLevelExp,
                    PlaylistOptions.GoldClassMissions => totalCompleted == totalMissions,
                    PlaylistOptions.MasteryScore => masteryScore >= entry.ClassScore,
                    _ => true
                };

                if (!achieved)
                {
                    var progress = goal switch
                    {
                        _ when CosmicMoonRegistry.IsMaxRelicPlaylistGoal(goal) => $"{relicLevel}/{CosmicMoonRegistry.GetMaxRelicGoal(goal)}",
                        PlaylistOptions.SelectedRelicLv => $"{relicLevel}/{entry.SelectedRelicLevel}",
                        PlaylistOptions.CreditAmount => $"{creditAmount}/{entry.CreditAmount}",
                        PlaylistOptions.PlanetAmount => $"{planetCreditAmount}/{entry.PlanetAmount}",
                        PlaylistOptions.DronebitAmount => $"{dronebitAmount}/{entry.DronebitAmount}",
                        PlaylistOptions.ClassLevel => $"{level}/{entry.ClassLevel}",
                        PlaylistOptions.ClassScore => $"{classScore}/{entry.ClassScore}",
                        PlaylistOptions.ToolMaxExp or PlaylistOptions.GoldClassMissions => $"{achieved}",
                        PlaylistOptions.MasteryScore => $"{masteryScore}/{entry.ClassScore}",
                        _ => "?"
                    };
                    IceLogging.Info($"Priority has been found to achieve: {goal}. Going to aim to complete this goal", tag);
                    IceLogging.Debug($"[Goal Check] {goal}: {progress} (achieved={achieved})", tag);
                    AgendaTarget = CosmicMoonRegistry.IsMaxRelicPlaylistGoal(goal)
                        ? CosmicMoonRegistry.GetMaxRelicGoal(goal)
                        : goal == PlaylistOptions.SelectedRelicLv ? entry.SelectedRelicLevel : null;
                    if (Mission_Settings.SelectedJob != job) SchedulerMain.Rerolls = 0;
                    Mission_Settings.Mode = entry.SelectedMode;
                    Mission_Settings.SelectedJob = entry.SelectedJob;
                    P.TaskManager.Enqueue(() => HubActivityCheck(), "Checking for reason to go to hub");
                    return true;
                }
                else
                {
                    IceLogging.Info($"The following goal is complete, ignoring it: Goal: {goal} Job: {job}", tag);
                }
            }

            return SchedulerMain.StopRun(SchedulerMain.Focused
                ? $"Agenda complete for {(Job)C.FocusJob}. Other classes were skipped."
                : "Agenda complete. All goals reached.");
        }

        private static int? AgendaTarget;

        private static bool WaitForResearch(uint job)
        {
            if (SchedulerMain.ResearchWaitStarted == 0)
                SchedulerMain.ResearchWaitStarted = Environment.TickCount64;
            SchedulerMain.RunStatus = $"Waiting for {(Job)job} research data...";
            return Environment.TickCount64 - SchedulerMain.ResearchWaitStarted >= 8000
                && SchedulerMain.StopRun($"No research data for {(Job)job}. Check the tool and open the research log.");
        }

        private static bool? HubActivityCheck()
        {
            string tag = "Task Check State: Hub Activity Check";

            IceLogging.Verbose("Starting Hub Activity Checks", tag);

            var territoryId = Player.Territory.RowId;
            var relicProgress = CosmicHelper.Cosmic_ClassInfo();

            var job = Mission_Settings.SelectedJob;
            var tool = relicProgress[job];
            bool autoUpgrade = C.TurninRelic || Mission_Settings.RelicRun != null;
            bool needsUpgrade = false;
            if (Mission_Settings.Mode == ModeSelect.RelicMode)
            {
                int? target = C.SelectedMode == ModeSelect.AgendaMode || Mission_Settings.RelicRun != null
                    ? AgendaTarget : C.StopAtRelicLv ? C.RelicLv : null;
                var bars = tool.CurrentExp.Values;
                var cap = CosmicMoonRegistry.GetMaxRelicStage(territoryId);
                var action = MissionPolicy.Research(tool.Stage_Current, cap, target,
                    bars.Count > 0 && bars.Any(x => x.Max > 0),
                    bars.All(x => x.Current >= x.Needed), bars.All(x => x.Current >= x.Max),
                    autoUpgrade, C.BankRelicXp && !C.StopOnceRelicFinished);
                if (action == ResearchAction.Wait)
                {
                    if (SchedulerMain.Cycle != null && relicProgress.Values.Any(x => x.CurrentExp.Count > 0))
                        return SchedulerMain.FinishClass("No usable tool research on this moon.");
                    return WaitForResearch(job);
                }
                SchedulerMain.ResearchWaitStarted = 0;
                switch (action)
                {
                    case ResearchAction.Grind:
                        if (SchedulerMain.Research.Stalled(job, tool.Stage_Current, bars.Sum(x => x.Current)))
                            return SchedulerMain.FinishClass($"No research XP gained for {(Job)job} in three missions. Check rank unlocks, tool and moon.");
                        break;
                    case ResearchAction.Unreachable:
                        return SchedulerMain.StopRun($"Stage {target} requires another moon. This moon supports up to stage {cap}.");
                    case ResearchAction.Complete:
                        return SchedulerMain.FinishClass($"{(Job)job} research complete here at stage {tool.Stage_Current}.");
                    case ResearchAction.StopForUpgrade:
                        return SchedulerMain.FinishClass($"{(Job)job} tool ready. Upgrade at Researchingway, then resume.");
                    case ResearchAction.Upgrade:
                        needsUpgrade = true;
                        SchedulerMain.RunStatus = $"Upgrading {(Job)job} tool to stage {tool.Stage_Next}.";
                        break;
                }
            }

            bool BuyDrones = false;
            bool GambaWheel = false;
            bool BuyItems = false;
            bool RepairVendor = false;
            bool TurninRelic = false;

            bool repairSelfGear = PlayerHelper.NeedsRepair(Char_Info.RepairPercent);
            bool repairAllGear = PlayerHelper.AnyNeedsRepair(Char_Info.RepairPercent) && Char_Info.RepairAllGear;

            var eventInfo = CosmicHandler.EventInfo();
            var worldState = eventInfo.Value.wksEvent;

            if (!needsUpgrade && C.DisableHub_Critical && worldState is CosmicHandler.WKSEvents.RedAlert_Progressing)
            {
                IceLogging.Info("We currently have a red alert up, and we were told NOT to go to the hub for hub related activities, so we're not going to do so\n" +
                    "Progressing to grabbing missions", tag);
                SchedulerMain.State = IceState.GrabMission;

                return true;
            }

            IceLogging.Verbose($"Repair Class: {repairSelfGear} | Repair All: {repairAllGear}", tag);

            bool selfRepairCraft = Char_Info.SelfRepairCrafter && CosmicHelper.CrafterJobList.Contains((uint)Player.Job);
            bool selfRepairGathering = Char_Info.SelfRepairGather && CosmicHelper.GatheringJobList.Contains((uint)Player.Job);

            bool spiritbonded = C.SelfSpiritbondGather 
                && CosmicHelper.GatheringJobList.Contains((uint)Player.Job)
                && Task_Spiritbond.IsSpiritbondReadyAny();

            if (repairSelfGear || repairAllGear)
            {
                IceLogging.Verbose($"We were told we needed repairs, one of these should be true...", tag);
                if (Char_Info.RepairAtVendor)
                {
                    IceLogging.Debug("We were told to repair at the vendor, so we'll add that to the list of hub activities", tag);
                    RepairVendor = true;
                }
                else
                {
                    IceLogging.Verbose($"Self Repair Crafter: {selfRepairCraft} | Self Repair Gathering: {selfRepairGathering}");
                    if (selfRepairCraft || selfRepairGathering)
                    {
                        IceLogging.Debug("We were told that we can repair at ONE of these. So going to exit -> self repair", tag);
                        SchedulerMain.State = IceState.Repair;
                        return true;
                    }
                }
            }

            if (spiritbonded)
            {
                IceLogging.Verbose("We were told we have spiritbond, so going to extract those", tag);
                SchedulerMain.State = IceState.Spiritbond;
                return true;
            }

            if (CosmicMoonRegistry.TryGetDronebit(territoryId, out var dronebitAmount))
            {
                BuyDrones = C.Cosmodrone_Buy && Task_ArtifactSearch.CanBuyDroneBoxes();
                IceLogging.Verbose($"Buying drones? {BuyDrones}", tag);
            }
            if (CosmicMoonRegistry.TryGetPlanetCreditItemId(territoryId, out var gambaCredits) && PlayerHelper.GetItemCount(gambaCredits, out var gambaAmount))
            {
                IceLogging.Verbose($"{C.GambaAtAmount} >= {gambaAmount} && Gamba between runs {C.GambaBetweenRuns}");
                GambaWheel = C.GambaAtAmount <= gambaAmount && C.GambaBetweenRuns;
            }
            if (C.BuyItems)
            {
                if (PlayerHelper.GetItemCount(CosmicHelper.CosmoCreditItemId, out var creditAmount))
                {
                    BuyItems = creditAmount >= C.CosmoBuyAtAmount && Task_BuyCosmoItems.CanPurchaseAnyItem();
                }
            }
            if (Task_BuyCosmoItems.CanExchangeTokens() || Task_BuyCosmoItems.CanExchangeMount())
            {
                BuyItems = true;
            }
            if (autoUpgrade && tool.Stage_Current < tool.Stage_Next)
            {
                if (tool.CurrentExp.Count == 0) return WaitForResearch(job);
                SchedulerMain.ResearchWaitStarted = 0;
                TurninRelic = tool.CurrentExp.Values.All(x => x.Current >= x.Needed);
                if (TurninRelic && ((uint)Player.Job != job || Char_Info.Relic_SwapJob) && !GearsetHandler.HasGearset(job))
                    return SchedulerMain.StopRun($"Save a gearset for {(Job)job} before relic turn-in.");
                if (TurninRelic && Char_Info.Relic_SwapJob &&
                    (Char_Info.Relic_BattleJob == 0 || !GearsetHandler.HasGearset(Char_Info.Relic_BattleJob)))
                    return SchedulerMain.StopRun("Choose a battle job with a saved gearset in Character Settings for relic turn-in.");
            }

            if (BuyDrones || GambaWheel || BuyItems || RepairVendor || TurninRelic)
            {
                IceLogging.Info("We have some reason to return back to the base so... we're doing so.\n" +
                                  $"Can Buy Drones: {BuyDrones}\n" +
                                  $"Gamba Wheel: {GambaWheel}\n" +
                                  $"Buying Cosmocredit/Mount Items: {BuyItems}\n" +
                                  $"Repair At Vendor: {RepairVendor}\n" +
                                  $"Turnin Relic: {TurninRelic}", tag);
                Task_HubActivities.CanBuyDrones = BuyDrones;
                Task_HubActivities.CanGamba = GambaWheel;
                Task_HubActivities.CosmoBuy = BuyItems;
                Task_HubActivities.RepairNpc = RepairVendor;
                Task_HubActivities.RelicTurnin = TurninRelic;
                SchedulerMain.State = IceState.HubReturn;
            }
            else
            {
                IceLogging.Info("We have no reason to go to the hub. So going to just proceed to see about grabbing missions");
                SchedulerMain.State = IceState.GrabMission;
            }

            return true;
        }
    }
}
