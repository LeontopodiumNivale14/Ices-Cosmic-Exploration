using Dalamud.Game.ClientState.Conditions;
using ECommons.GameHelpers;
using ICE.Sounds;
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

            var currentMode = C.SelectedMode;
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
                        Notification(message);
                        SchedulerMain.State = IceState.Idle;
                        return true;
                    }
                }
                if (C.StopOnceHitCosmoCredits && !C.BuyItems)
                {
                    if (GenericHelpers.TryGetAddonMaster<WKSHud>("WKSHud", out var hud) && hud.IsAddonReady && (hud.CosmoCredit >= C.CosmoCreditsCap))
                    {
                        Notification($"Stopping the plugin as you have {hud.CosmoCredit} Cosmocredits.");
                        SchedulerMain.State = IceState.Idle;
                        return true;
                    }
                }

                if (TryStopWhenStandardMissionsGolded(tag) == true)
                    return true;

                IceLogging.Verbose("We're currently in agenda mode. We need to check to see if we have anything even in the agenda before we continue", tag);
                if (C.Cosmic_Agenda.Count > 0)
                {
                    IceLogging.Verbose($"We have a task list that we need to complete! Going to swap over to check and see what goal we need to complete");
                    P.TaskManager.Enqueue(() => AgendaCheck(), "Start Mode: Agenda Check");
                    return true;
                }
                else
                {
                    IceLogging.Error($"We're currently set in agenda mode, and it says we have none... if you believe this is an error, and you can prove that" +
                        $"you have setup your agenda to do as you want, please let me know <3", tag);
                    Notification($"Agenda is currently empty. Please add items");
                    SchedulerMain.State = IceState.Idle;
                    P.TaskManager.Tasks.Clear();
                    return true;
                }
            }
            else
            {
                Mission_Settings.Mode = currentMode;
                var jobId = Mission_Settings.SelectedJob;

                IceLogging.Info("We have a pre-selected mode enabled. So we're just going to run that down till we're told to stop\n" +
                    $"Selected Mode: {currentMode}\n" +
                    $"Main job for basic missions: {jobId}", tag);
                IceLogging.Info("We're going to do our standard check of [If we need to stop] and [What we need to do before a mission]", tag);

                // Dailies picks a class per mission and stops when today's Stellar Successes are done, so the
                // per-class stop goals (level, score, credits, relic level, mastery, all golded) don't apply.
                // The relic turn-in check does: with relic turn-in off, a relic ready to report stops as usual.
                bool dailies = currentMode == ModeSelect.DailiesMode;
                if (dailies)
                    IceLogging.Info("Dailies mode: skipping per-class stop goals (relic turn-in check still applies)", tag);

                var cosmicClassInfo = CosmicHelper.Cosmic_ClassInfo();
                if (C.StopWhenLevel && !dailies)
                {
                    var level = Player.GetLevel((Job)jobId);
                    if (level >= C.TargetLevel)
                    {
                        string message = "Stop At Player Level is enabled. \n" +
                                        $"Your current level is: {Player.Level} and Goal: {C.TargetLevel}";
                        Notification(message);

                        SchedulerMain.State = IceState.Idle;
                        return true;
                    }
                }
                if (C.StopOnceHitCosmicScore && !dailies)
                {
                    var currentScore = cosmicClassInfo[jobId].Score;
                    if (currentScore >= C.CosmicScoreCap)
                    {
                        string message = "Stop At Cosmic Score is enabled. \n" +
                            $"Your current level is: {currentScore} and Goal: {C.CosmicScoreCap}";
                        Notification(message);
                        SchedulerMain.State = IceState.Idle;
                        return true;
                    }
                }
                if (C.StopOnceHitLunarCredits && !dailies)
                {
                    var territory = Player.Territory.RowId;
                    if (!CosmicMoonRegistry.TryGetPlanetCreditItemId(territory, out var itemId))
                        return false;

                    PlayerHelper.GetItemCount(itemId, out var credits);
                    if (credits >= C.LunarCreditsCap)
                    {
                        string message = $"You've either hit the Lunar Credit threshold, or gone above it. Stopping";
                        Notification(message);

                        SchedulerMain.State = IceState.Idle;
                        return true;
                    }
                }
                if (C.StopOnceHitCosmoCredits && !C.BuyItems && !dailies)
                {
                    if (PlayerHelper.GetItemCount(CosmicHelper.CosmoCreditItemId, out var amount) && amount >= C.CosmoCreditsCap)
                    {
                        Notification($"Stopping the plugin as you have {amount} Cosmocredits.");
                        SchedulerMain.State = IceState.Idle;
                        return true;
                    }
                }
                if (C.StopOnceRelicFinished)
                {
                    var relicInfo = cosmicClassInfo[(uint)jobId];
                    bool potentionalTurnin = relicInfo.Stage_Current < relicInfo.Stage_Next;
                    bool canTurnin = true;

                    IceLogging.Verbose("Reporting back relic level", tag);
                    IceLogging.Verbose($"Current Lv: {relicInfo.Stage_Current} | Next Lv: {relicInfo.Stage_Next}", tag);

                    if (potentionalTurnin)
                    {
                        IceLogging.Verbose("We have a relic that we can potentionally turnin. These are the current Exp Stats", tag);

                        var totalExpCount = relicInfo.CurrentExp.Count();
                        if (totalExpCount != 0)
                        {
                            IceLogging.Verbose($"Total Exp Types: {relicInfo.CurrentExp.Count()}");
                            foreach (var exp in relicInfo.CurrentExp)
                            {
                                IceLogging.Verbose($"Kind [{exp.Key}] | Current: [{exp.Value.Current}] / Needed: [{exp.Value.Needed}] | Max: [{exp.Value.Max}]", tag);
                                canTurnin &= exp.Value.Current >= exp.Value.Needed;
                            }

                            if (canTurnin)
                            {
                                IceLogging.Verbose("We can turn in the relic! (Allegedly) So going to check to see if we need to do so", tag);
                                if (C.TurninRelic)
                                {
                                    IceLogging.Verbose("We have turnin set to true, going to queue up later turning the relic into researchingWay", tag);
                                }
                                else
                                {
                                    Notification("We're at the point we can turn in the relic! Please do so, or disable stop when at relic turnin");
                                    SchedulerMain.State = IceState.Idle;
                                    return true;
                                }
                            }
                        }
                        else
                        {
                            if (EzThrottler.Throttle("Force update exp"))
                            {
                                IceLogging.Verbose("We seem... to be missing the exp? Which is odd. So going to force an update?");
                                CosmicHelper.Task_UpdateRelicMissionInfo();
                            }
                            return false;
                        }
                    }
                    else
                    {
                        bool isCapped = true;

                        IceLogging.Verbose("Checking Max Relic Exp", tag);
                        var totalExpCount = relicInfo.CurrentExp.Count();
                        if (totalExpCount != 0)
                        {
                            IceLogging.Verbose($"Total Exp Types: {relicInfo.CurrentExp.Count()}");
                            foreach (var exp in relicInfo.CurrentExp)
                            {
                                IceLogging.Verbose($"Kind [{exp.Key}] | Current: [{exp.Value.Current}] / Max: [{exp.Value.Max}]", tag);
                                isCapped &= exp.Value.Current == exp.Value.Max;
                            }

                            if (isCapped && !dailies)
                            {
                                Notification("We've reached the completed relic level wooo! Stopping for now");
                                SchedulerMain.State = IceState.Idle;
                                P.TaskManager.Tasks.Clear();
                                return true;
                            }
                        }
                        else
                        {
                            if (EzThrottler.Throttle("Force update exp"))
                            {
                                IceLogging.Verbose("We seem... to be missing the exp? Which is odd. So going to force an update?");
                                CosmicHelper.Task_UpdateRelicMissionInfo();
                            }
                            return false;
                        }
                    }
                }
                if (C.StopAtRelicLv && !dailies)
                {
                    var relicInfo = cosmicClassInfo[(uint)jobId];
                    // if 15 <= 20
                    if (C.RelicLv <= relicInfo.Stage_Current)
                    {
                        Notification($"Stopping the plugin as your current tool is at {relicInfo.Stage_Current} and your goal was: {C.RelicLv}");
                        SchedulerMain.State = IceState.Idle;
                        return true;
                    }
                }
                if (C.StopWhenMasteryComplete && !dailies)
                {
                    var mastery = cosmicClassInfo[jobId];
                    if (C.MasteryCap <= mastery.Mastery)
                    {
                        Notification($"Stopping the plugin as your mastery score is at {mastery.Mastery} and your goal was: {C.MasteryCap}");
                        SchedulerMain.State = IceState.Idle;
                        return true;
                    }
                }

                if (!dailies && TryStopWhenStandardMissionsGolded(tag) == true)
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
            Notification(message);
            SchedulerMain.State = IceState.Idle;
            P.TaskManager.Tasks.Clear();
            return true;
        }
        private static bool? AgendaCheck()
        {
            string tag = "[Agenda Check]";

            var agenda = C.Cosmic_Agenda;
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

            foreach (var entry in agenda)
            {
                IceLogging.Verbose($"Checking:\n" +
                    $"Job: {entry.SelectedJob}\n" +
                    $"Agenda: {entry.SelectedMode}");

                var job = entry.SelectedJob;
                var relicInfo = relicProgress[job];

                var relicLevel = relicInfo.Stage_Current;
                var classScore = relicInfo.Score;
                var masteryScore = relicInfo.Mastery;
                var level = Player.GetLevel((Job)job);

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

            IceLogging.Info("We've actually finished our agenda! Congrats. Stopping the process", tag);
            P.TaskManager.Tasks.Clear();
            SchedulerMain.State = IceState.Idle;

            return true;
        }
        private static bool? HubActivityCheck()
        {
            string tag = "Task Check State: Hub Activity Check";

            IceLogging.Verbose("Starting Hub Activity Checks", tag);

            var territoryId = Player.Territory.RowId;
            var relicProgress = CosmicHelper.Cosmic_ClassInfo();

            bool BuyDrones = false;
            bool GambaWheel = false;
            bool BuyItems = false;
            bool RepairVendor = false;
            bool TurninRelic = false;

            bool repairSelfGear = PlayerHelper.NeedsRepair(Char_Info.RepairPercent);
            bool repairAllGear = PlayerHelper.AnyNeedsRepair(Char_Info.RepairPercent) && Char_Info.RepairAllGear;

            var eventInfo = CosmicHandler.EventInfo();
            var worldState = eventInfo.Value.wksEvent;

            if (C.DisableHub_Critical && worldState is CosmicHandler.WKSEvents.RedAlert_Progressing)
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
            if (C.TurninRelic)
            {
                // Dailies switches class every mission, and may defer a report while staying put: report any class
                // whose relic is ready, not just the one played last.
                if (Mission_Settings.Mode == ModeSelect.DailiesMode)
                {
                    var readyJob = Task_Dailies.ReadyRelicJob();
                    if (readyJob != 0)
                        Mission_Settings.SelectedJob = readyJob;
                }
                var jobId = Mission_Settings.SelectedJob;
                // Not a crafter/gatherer (Dailies can be started on a combat job, and picks the class itself): no relic.
                if (relicProgress.TryGetValue(jobId, out var relicInfo))
                {
                    bool isUpgradable = relicInfo.Stage_Current < relicInfo.Stage_Next;
                    IceLogging.Verbose("Reporting Relic Info Progress", tag);
                    IceLogging.Verbose($"Job: [{CosmicHelper.GetJobName(jobId)} | {jobId}]", tag);
                    IceLogging.Verbose($"Current Stage: [{relicInfo.Stage_Current}] | Next Stage [{relicInfo.Stage_Next}]");

                    if (isUpgradable)
                    {
                        var totalExpCount = relicInfo.CurrentExp.Count();
                        IceLogging.Verbose($"Total Exp Types: {relicInfo.CurrentExp.Count()}");
                        if (totalExpCount != 0)
                        {
                            bool canTurnin = true;
                            foreach (var exp in relicInfo.CurrentExp)
                            {
                                IceLogging.Verbose($"Kind [{exp.Key}] | Current: [{exp.Value.Current}] / Needed: [{exp.Value.Needed}] | Max: [{exp.Value.Max}]", tag);
                                canTurnin &= exp.Value.Current >= exp.Value.Needed;
                            }
                            TurninRelic = isUpgradable && canTurnin;
                            if (TurninRelic && Mission_Settings.Mode == ModeSelect.DailiesMode && Task_Dailies.DeferRelicTurnin())
                                TurninRelic = false;
                            IceLogging.Verbose($"Are we expecting to turnin the relic? | [{TurninRelic}]", tag);
                        }
                        else
                        {
                            if (EzThrottler.Throttle("Force update exp"))
                            {
                                IceLogging.Verbose("We seem... to be missing the exp? Which is odd. So going to force an update?", tag);
                            }
                            return false;
                        }
                    }
                }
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
        private static void Notification(string chatMessage)
        {
            string chatTag = "[I.C.E.]";
            IceLogging.ChatInfo(chatMessage, chatTag);
            if (C.PlaySoundAlert)
                _ = SoundPlayer.PlaySoundAsync();
            P.NotificationIPC.NotifyUser();
        }
    }
}
