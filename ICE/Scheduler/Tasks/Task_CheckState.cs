using Dalamud.Game.ClientState.Conditions;
using ICE.Sounds;
using ICE.Utilities.Cosmic_Helper;
using ICE.Utility_Ex;
using TerraFX.Interop.Windows;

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
            var missionDictInfo = CosmicInfo.Missions[missionId];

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

            if (GenericHelpers.TryGetAddonMaster<AddonMaster.WKSLottery>("WKSLottery", out var lottery) && lottery.IsAddonReady)
            {
                IceLogging.Info("We are currently gambling at the wheel, so going to continue on with that and wait for it to finish", tag);
                SchedulerMain.State = IceState.Gambling;
                return true;
            }
            else if (currentMissionId != 0)
            {
                IceLogging.Verbose($"Currently in the middle of a mission: {CosmicHelper.CurrentLunarMission}. Checking the state of what we should do");
                if (GenericHelpers.TryGetAddonMaster<AddonMaster.WKSMissionInfomation>("WKSMissionInfomation", out var missionInfo) && missionInfo.IsAddonReady)
                {
                    IceLogging.Debug($"Mission Infomation was active, checking if a mission is timed out.");
                    if (CosmicHandler.IsMissionTimedOut())
                    {
                        // Mission time has reached 0, checking the score/aborting if necessary
                        IceLogging.Info("Mission is currently timed out. Going to abandon the mission state", "[Task: Check State]");
                        SchedulerMain.State = IceState.AbandonMission;
                        RunStatus.Ending("The time ran out");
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
                        else if (Svc.Condition[ConditionFlag.Crafting] || CraftHandler.IsBusy())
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
                    if (IceThrottler.Throttle("Attempting to open the mission information window"))
                    {
                        IceLogging.Info("Opening the mission information window, you're in the middle of one!", "[Check State]");
                        CosmicHelper.OpenStellarMission();
                    }
                    return false;
                }
            }
            else if (Mission_Settings.RelicRun != null)
            {
                P.TaskManager.Enqueue(() => RelicRunCheck(), "Checking the goal of the relic run");
                return true;
            }
            else if (currentMode == ModeSelect.AgendaMode)
            {
                // The goals are what stops this one, so none of the stop when settings count here
                P.TaskManager.Enqueue(() => Task_Goals.Check(), "Checking which goal to work on");
                return true;
            }
            else
            {
                Mission_Settings.Mode = currentMode;
                var jobId = Mission_Settings.SelectedJob;

                IceLogging.Info("We have a pre-selected mode enabled. So we're just going to run that down till we're told to stop\n" +
                    $"Selected Mode: {currentMode}\n" +
                    $"Main job for basic missions: {jobId}", tag);
                IceLogging.Info("We're going to do our standard check of [If we need to stop] and [What we need to do before a mission]", tag);

                var cosmicClassInfo = CosmicHelper.Cosmic_ClassInfo();
                if (C.StopWhenLevel)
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
                if (C.StopOnceHitCosmicScore)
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
                // These go by the planet you're on, so they don't count while we're only visiting a different one
                var visiting = Task_OtherPlanets.IsAway;
                if (C.StopOnceHitLunarCredits && !visiting)
                {
                    var territory = Player.Territory.RowId;
                    if (!MoonRegistery.TryGetPlanetCreditItemId(territory, out var itemId))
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
                if (C.StopOnceHitCosmoCredits && !C.BuyItems)
                {
                    if (PlayerHelper.GetItemCount(CosmicHelper.CosmoCreditItemId, out var amount) && amount >= C.CosmoCreditsCap)
                    {
                        Notification($"Stopping the plugin as you have {amount} Cosmocredits.");
                        SchedulerMain.State = IceState.Idle;
                        return true;
                    }
                }
                if (C.StopOnceRelicFinished && !visiting)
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
                            if (IceThrottler.Throttle("Force update exp"))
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

                            if (isCapped)
                            {
                                Notification("We've reached the completed relic level wooo! Stopping for now");
                                SchedulerMain.State = IceState.Idle;
                                P.TaskManager.Tasks.Clear();
                                return true;
                            }
                        }
                        else
                        {
                            if (IceThrottler.Throttle("Force update exp"))
                            {
                                IceLogging.Verbose("We seem... to be missing the exp? Which is odd. So going to force an update?");
                                CosmicHelper.Task_UpdateRelicMissionInfo();
                            }
                            return false;
                        }
                    }
                }
                if (C.StopAtRelicLv)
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
                if (C.StopWhenMasteryComplete)
                {
                    var mastery = cosmicClassInfo[jobId];
                    if (C.MasteryCap <= mastery.Mastery)
                    {
                        Notification($"Stopping the plugin as your mastery score is at {mastery.Mastery} and your goal was: {C.MasteryCap}");
                        SchedulerMain.State = IceState.Idle;
                        return true;
                    }
                }

                if (!visiting && TryStopWhenStandardMissionsGolded(tag) == true)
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
            var moonName = MoonRegistery.GetDisplayName(territory);
            string message = $"Stop When Standard Missions Golded is enabled.\n" +
                             $"All {total} standard missions are gold for {jobName} on {moonName} ({golded}/{total}).";
            Notification(message);
            SchedulerMain.State = IceState.Idle;
            P.TaskManager.Tasks.Clear();
            return true;
        }
        /// <summary>Started from another plugin, so it only cares about the one stage and none of your own goals or stop settings</summary>
        private static bool? RelicRunCheck()
        {
            // Stopped in the meantime
            if (Mission_Settings.RelicRun is not { } run)
                return true;

            var stage = CosmicHelper.Cosmic_ClassInfo()[run.Job].Stage_Current;
            if (stage >= run.TargetStage)
            {
                IceLogging.Info($"The relic run is done, {CosmicHelper.GetJobName(run.Job)} is at stage {stage}", "[Relic Run]");
                P.TaskManager.Tasks.Clear();
                SchedulerMain.State = IceState.Idle;
                RunStatus.Stopped($"The tool made it to stage {stage}");
                return true;
            }

            Mission_Settings.Mode = ModeSelect.RelicMode;
            Mission_Settings.SelectedJob = run.Job;
            P.TaskManager.Enqueue(() => HubActivityCheck(), "Checking for reason to go to hub");
            return true;
        }
        internal static bool? HubActivityCheck()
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
            var worldState = eventInfo?.wksEvent; // Null if it hasn't loaded in yet, like right after getting to a planet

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

            if (MoonRegistery.TryGetDronebit(territoryId, out var dronebitAmount))
            {
                BuyDrones = C.Cosmodrone_Buy && Task_ArtifactSearch.CanBuyDroneBoxes();
                IceLogging.Verbose($"Buying drones? {BuyDrones}", tag);
            }
            if (MoonRegistery.TryGetPlanetCreditItemId(territoryId, out var gambaCredits) && PlayerHelper.GetItemCount(gambaCredits, out var gambaAmount))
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
            var goalJob = Mission_Settings.SelectedJob;
            if (Task_Goals.Running ? Task_Goals.ShouldTurnin(goalJob, relicProgress[goalJob].Stage_Current) : C.TurninRelic || Mission_Settings.RelicRun != null)
            {
                var jobId = Mission_Settings.SelectedJob;
                var relicInfo = relicProgress[jobId];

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
                        IceLogging.Verbose($"Are we expecting to turnin the relic? | [{TurninRelic}]", tag);
                    }
                    else if (!Task_Goals.Running) // The goals already waited for it
                    {
                        if (IceThrottler.Throttle("Force update exp"))
                        {
                            IceLogging.Verbose("We seem... to be missing the exp? Which is odd. So going to force an update?", tag);
                        }
                        return false;
                    }
                }
            }

            // Only visiting this planet, so everything but the repairs can wait until we're back
            // (the goals don't go back, so that's only if you swapped to those in the middle of a trip)
            if (Task_OtherPlanets.IsAway && !Task_Goals.Running)
                BuyDrones = GambaWheel = BuyItems = TurninRelic = false;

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
        internal static void Notification(string chatMessage)
        {
            string chatTag = "[I.C.E.]";
            IceLogging.ChatInfo(chatMessage, chatTag);
            if (C.PlaySoundAlert)
                _ = SoundPlayer.PlaySoundAsync();
            P.NotificationIPC.NotifyUser();

            // Only gets used for when it's stopping
            RunStatus.Stopped(chatMessage);
        }
    }
}
