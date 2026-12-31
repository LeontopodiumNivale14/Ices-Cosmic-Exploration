using Dalamud.Game.ClientState.Conditions;
using FFXIVClientStructs.FFXIV.Client.Game.WKS;
using ICE.Sounds;
using ICE.Utilities.Cosmic_Helper;
using ICE.Utilities.GatheringHelper;
using System.Collections.Generic;
using MissionRank = FFXIVClientStructs.FFXIV.Client.Game.WKS.WKSMissionModule.MissionRank;

namespace ICE.Scheduler.Tasks
{
    internal static class Task_TurninMission
    {
        public static uint PreviousMissionId = 0;
        private static bool PathfoundToRed = false;
        private static int PreviousScore = 0;
        private static bool HasInteracted = false;
        private static int TickRate = 0;
        private static DateTime? eventFiredAt = null;
        private const int EventGraceMs = 1000;

        public static void Enqueue()
        {
            var missionId = CosmicHelper.CurrentLunarMission;
            var critical = CosmicInfo.Missions.TryGetValue(missionId, out var mission) && mission.IsCritical;
            var rank = Task_CheckScore.CurrentRank();
            RunStatus.Set($"Turning in {RunStatus.MissionName(missionId)}", critical ? "It has everything that the red alert needs"
                : rank is MissionRank.None or MissionRank.Failed ? "" : $"It's at {rank}", missionId);

            P.TaskManager.EnqueueMulti
                (
                    new(() => WahToolsHandler.StopAndWait(), "Making sure that WahTools is done fishing"),
                    new(() => CheckRedAlert(), "Checking for Red Alert Info"),
                    new(() => Mission_TurninV2(), "Turning in the mission to the moon gods", Utils.TaskConfig),
                    new(() => GoldCheck(), "Checking if Gold Check Task needs to be completed"),
                    new(() => PostEventCheck(), "Allowing plugins a grace period to work off our event"),
                    new(() => CommandCheck(), "Checking for post mission commands"),
                    new(() => JobSwapCheck(), "Checking for necessary job swap")
                );
        }

        public static bool CheckRedAlert()
        {
            string tag = "Red Alert Check";

            var id = CosmicHelper.CurrentLunarMission;
            if (CosmicInfo.Missions.TryGetValue(id, out var sheetInfo))
            {
                if (sheetInfo.IsCritical)
                {
                    IceLogging.Verbose("Critical mission was found, checking for location info", tag);

                    if (GatheringUtil.CriticalSpots.TryGetValue(sheetInfo.MapInfo.CriticalKey, out var criticalInfo) && criticalInfo.WorldCords != Vector3.Zero)
                    {
                        if (Player.DistanceTo(criticalInfo.WorldCords) < 75)
                        {
                            IceLogging.Verbose("We're close enough to the base location that we don't need to do any fancy traveling, going to check if we need to interact", tag);
                            P.TaskManager.Insert(() => RedAlert_CloseToTurnin(), "Checking to make sure we're close enough");
                        }
                        else
                        {
                            IceLogging.Verbose("We're far enough away that we need to consider taking the npc for getting there, so going to do so");
                            Task_Travel.ToRedAlert(id, criticalInfo.WorldCords, distance: 75);
                        }
                    }
                    else
                    {
                        if (IceThrottler.Throttle("No recorded site: 2000"))
                            IceLogging.Error("There is currently not a preset destination that we have recorded, so this means it's a new red alert. Please give me time to add this", tag);

                        P.TaskManager.Insert(() => RedAlert_CloseToTurnin(), "Checking to make sure we have a turnin that is close");
                    }
                }
                else
                {
                    IceLogging.Info("We don't need to worry about a turnin point, so we're good. Continuing on");
                }
            }
            else
            {
                IceLogging.Info($"Somehow we found a mission that doesn't exist? Please report this: {id}", tag);
            }

            return true;
        }
        public static bool RedAlert_CloseToTurnin()
        {
            string tag = "Red Alert: Traveling to turnin";

            if (Utils.TryGetObjectCollectionPoint() is { } collectionPoint)
            {
                if (!Task_NavmeshMove.Task_NavTo(collectionPoint.Position, false, 4))
                {
                    return false;
                }
                else
                {
                    if (Movement.IsRunning())
                    {
                        if (IceThrottler.Throttle("Telling navmesh to stop"))
                            Movement.Stop();

                        return false;
                    }

                    IceLogging.Info("We've reached a point where we can turnin, doing so", tag);
                    return true;
                }
            }
            else
            {
                if (IceThrottler.Throttle("Null collection point found"))
                    IceLogging.Verbose("You're not close to the collection point, we need to get closer", tag);
            }

            return false;
        }
        public static bool? Mission_TurninV2()
        {
            var id = CosmicHelper.CurrentLunarMission;

            if (id == 0)
            {
                CosmicHelper.Task_UpdateRelicMissionInfo();

                PathfoundToRed = false;
                HasInteracted = false;

                // Complete the timer and get duration
                var duration = P.MissionTimer.CompleteMission();

                if (P.AutoHook.Installed)
                {
                    P.AutoHook.DeleteAllAnonymousPresets();
                }

                UpdateScoreInfo();
                Mission_Settings.TurninState = TurninState.None;

                CosmicHelper.Task_UpdateRelicMissionInfo();
                eventFiredAt = null;

                if (Mission_Settings.StopAfterCurrent)
                {
                    IceLogging.Debug($"Stop after current was enabled. Stopping now", "[Task Turnin]");
                    SchedulerMain.State = IceState.Idle;
                    RunStatus.Stopped("You wanted it to stop after that mission");
                    return true;
                }
                else
                {
                    IceLogging.Debug($"Stop after current wasn't enabled. Grabbing another mission", "[Task Turnin]");
                    SchedulerMain.State = IceState.Start;
                    return true;
                }
            }
            else
            {
                if (CosmicInfo.Missions.TryGetValue(id, out var sheetInfo))
                {
                    PreviousMissionId = id;

                    if (sheetInfo.IsCritical)
                    {
                        Mission_Settings.TurninState = TurninState.Critical;
                        if (!PathfoundToRed)
                        {
                            PathfoundToRed = true;
                            Movement.Stop();
                        }

                        var collectionPoint = Utils.TryGetObjectCollectionPoint();
                        if (!Task_NavmeshMove.Task_NavTo(collectionPoint.Position, false, 4))
                        {
                            return false;
                        }

                        if (IceThrottler.Throttle("Log Throttle", 1000))
                        {
                            IceLogging.Debug("Attempting to turnin/chekcing if we need to navmesh stop");
                        }

                        if (Movement.IsRunning())
                        {
                            if (IceThrottler.Throttle("Telling navmesh to stop"))
                                Movement.Stop();

                            return false;
                        }

                        if (!HasInteracted)
                        {
                            if (Svc.Condition[ConditionFlag.OccupiedInQuestEvent] || Svc.Condition[ConditionFlag.OccupiedInEvent])
                            {
                                HasInteracted = true;
                            }
                            else
                            {
                                if (IceThrottler.Throttle("Interacting with thing", 500))
                                {
                                    Utils.TargetgameObject(collectionPoint);
                                    Utils.InteractWithObject(collectionPoint);
                                }
                            }
                        }
                        else
                        {
                            if (IceThrottler.Throttle("Telling it to wait this much before turning it off", 6000))
                            {
                                TickRate += 1;
                            }
                            if (TickRate > 1)
                            {
                                TickRate = 0;
                                HasInteracted = false;
                            }
                        }
                    }
                    else
                    {
                        if ((uint)Player.Job == 18 && Svc.Condition[ConditionFlag.Gathering])
                        {
                            if (IceThrottler.Throttle("Stop fishing so we can turn in this mission!", 2000))
                                Task_DualClass.StopFishing();

                            return false;
                        }
                        if (GenericHelpers.TryGetAddonMaster<AddonMaster.Gathering>("Gathering", out var gather) && gather.IsAddonReady)
                        {
                            if (IceThrottler.Throttle("Closing the gathering window"))
                                GenericHandlers.FireCallback("Gathering", true, -1);

                            return false;
                        }
                        else if (GenericHelpers.TryGetAddonMaster<AddonMaster.GatheringMasterpiece>("GatheringMasterpiece", out var gathMasterpiece) && gathMasterpiece.IsAddonReady)
                        {
                            if (IceThrottler.Throttle("Closing the collectable menu"))
                                GenericHandlers.FireCallback("GatheringMasterpiece", true, -1);

                            return false;
                        }
                        else if (GenericHelpers.TryGetAddonMaster<AddonMaster.WKSRecipeNotebook>("WKSRecipeNotebook", out var WksRecipe) && WksRecipe.IsAddonReady)
                        {
                            if (IceThrottler.Throttle("Closing the crafting menu"))
                                GenericHandlers.FireCallback("WKSRecipeNotebook", true, -1);

                            return false;
                        }

                        if (IceThrottler.Throttle("Setting Turnin State", 2000))
                        {
                            var rank = Task_CheckScore.CurrentRank();
                            Mission_Settings.TurninState = (int)rank switch
                            {
                                6 => TurninState.Master_Score,
                                3 => TurninState.Gold,
                                2 => TurninState.Silver,
                                _ => TurninState.Bronze,
                            };
                        }

                        if (Player.IsBusy)
                            return false;

                        if (IceThrottler.Throttle("Report Mission"))
                        {
                            ReportMission();
                        }
                    }
                }
            }

            return false;
        }
        private static unsafe void ReportMission()
        {
            if (IceThrottler.Throttle("Previous Score Set"))
                PreviousScore = ScoreCheck();

            var WKSInstance = WKSManager.Instance();
            WKSInstance->MissionModule->ReportMission();
        }
        public static bool? JobSwapCheck()
        {
            if (CosmicInfo.Missions[PreviousMissionId].Jobs.Count == 2)
            {
                if (Player.Job != (Job)Mission_Settings.SelectedJob && Mission_Settings.SelectedJob != 0)
                {
                    if (IceThrottler.Throttle("Swapping to crafter job", 1000))
                        GearsetHandler.TaskClassChange((Job)Mission_Settings.SelectedJob);

                    return false;
                }
                else
                {
                    return true;
                }
            }
            else
            {
                return true;
            }
        }
        public static unsafe bool? GoldCheck()
        {
            var managerPtr = WKSManager.Instance();
            if (managerPtr == null) return false;

            var isGold = managerPtr->IsMissionGolded(PreviousMissionId);
            Task_OtherPlanets.MissionDone(PreviousMissionId);

            var sheetInfo = CosmicInfo.Missions[PreviousMissionId];

            if (C.RemoveAfterGold && isGold)
            {
                List<uint> seqMissions = new();
                foreach (var mission in sheetInfo.SequenceMissions_Next)
                    seqMissions.Add(mission);
                foreach (var mission in sheetInfo.SequenceMissions_Previous)
                    seqMissions.Add(mission);
                seqMissions.Add(PreviousMissionId);

                if (seqMissions.All(x => managerPtr->IsMissionGolded(x)))
                {
                    foreach (var mission in seqMissions)
                    {
                        if (CosmicInfo.Missions.TryGetValue(mission, out var missionInfo))
                        {
                            bool special = missionInfo.IsCritical || missionInfo.IsProvisional;

                            if (!special && C.KeepARanks)
                                continue;

                            C.MissionConfig[mission].Enabled = false;
                        }
                    }
                    C.Save();
                }
            }
            if (C.RemoveAfterGold && !isGold)
            {
                foreach (var prevMission in sheetInfo.SequenceMissions_Previous)
                    C.MissionConfig[prevMission].Enabled = true;

                C.Save();
            }

            IceLogging.Info("Gold Check is complete, and checking to see what state we need to be in post cleanup");
            if (Mission_Settings.StopAfterCurrent)
            {
                IceLogging.Info("We're stopping after this mission", "[Gold Check Task]");
                Mission_Settings.StopAfterCurrent = false;
                SchedulerMain.State = IceState.Idle;
                RunStatus.Stopped("You wanted it to stop after that mission");

                if (C.PlaySoundAlert)
                    _ = SoundPlayer.PlaySoundAsync();
            }
            else
            {
                IceLogging.Info("We're continuing after this mission", "[Gold Check Task]");
                SchedulerMain.State = IceState.Start;
            }

            return true;
        }
        public static bool PostEventCheck()
        {
            // First call: fire the event and start the grace timer
            if (eventFiredAt == null)
            {
                eventFiredAt = DateTime.UtcNow;
                P.IceIpc.NotifyMissionCompleted();
                return false;
            }

            // Still inside the grace period
            if ((DateTime.UtcNow - eventFiredAt.Value).TotalMilliseconds < EventGraceMs)
                return false;

            // Done: reset so the next mission fires again
            eventFiredAt = null;
            return true;
        }
        public static unsafe bool? CommandCheck()
        {
            string tag = "Turnin Mission: Command Check";

            if (Mission_Settings.Mode == ModeSelect.LevelMode && Utils.HasPlugin("Stylist"))
            {
                var jobId = (uint)Player.Job;

                if (CosmicHelper.CrafterJobList.Contains(jobId))
                {
                    IceLogging.Info("Executing command [/stylist crafter]");
                    ExecuteCommand("/stylist crafter");
                }
                else if (CosmicHelper.GatheringJobList.Contains(jobId))
                {
                    IceLogging.Info("Executing command [/stylist gatherer]");
                    ExecuteCommand("/stylist gatherer");
                }
                P.TaskManager.EnqueueDelay(500);
            }

            foreach (var task in C.PostMissionCommands)
            {
                IceLogging.Info($"Queueing up the following command:\n" +
                    $"{task.command}\n" +
                    $"Delay: {task.Delay}", tag);
                P.TaskManager.Enqueue(() => ExecuteCommand(task.command));
                if (task.Delay > 0)
                    P.TaskManager.EnqueueDelay(task.Delay);
            }
            return true;
        }
        public static bool? ExecuteCommand(string command)
        {
            Svc.Commands.ProcessCommand(command);
            IceLogging.Info($"Command has been processed: {command}", "Turnin Mission: Execute Command");
            return true;
        }
        public static unsafe int ScoreCheck()
        {
            var wksManager = WKSManager.Instance();
            if (wksManager == null || wksManager->ResearchModule == null || !wksManager->ResearchModule->IsLoaded)
                return 0;

            var scores = wksManager->State.Scores;
            return scores[(int)(uint)Player.Job - 8];
        }
        public static void UpdateScoreInfo()
        {
            var multiplier = 1;
            var turnin = Mission_Settings.TurninState;
            if (turnin == TurninState.Gold)
                multiplier = 5;
            else if (turnin == TurninState.Silver)
                multiplier = 4;

            var scoreDifference = (ScoreCheck() - PreviousScore);
            if (scoreDifference > 0)
            {
                scoreDifference = scoreDifference / multiplier;
                IceLogging.Debug($"Base Mission score is: {scoreDifference}");
                C.ScoreKeeper[PreviousMissionId] = (uint)scoreDifference;

                if (scoreDifference < 1000)
                {
                    if (CosmicInfo.Missions.TryGetValue(PreviousMissionId, out var missionInfo))
                    {
                        if (missionInfo.RewardInfo.ClassScore != (uint)scoreDifference)
                            MissionTimes.SetDirty();
                        missionInfo.RewardInfo.ClassScore = (uint)scoreDifference;
                    }
                    C.Save();
                }
            }
            PreviousScore = 0;
        }
        public static bool? ClearAllPostTask()
        {
            P.TaskManager.Tasks.Clear();
            IceLogging.Info("All task post turning in mission have been cleared. We should have a clean slate now");
            return true;
        }
    }
}
