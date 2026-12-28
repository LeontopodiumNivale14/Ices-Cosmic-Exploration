using ECommons.GameHelpers;
using ICE.Utilities.Cosmic_Helper;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using static ECommons.UIHelpers.AddonMasterImplementations.AddonMaster;

namespace ICE.Scheduler.Tasks
{
    internal class Task_RelicTurnin
    {
        public static uint TurninJob = 0;
        private static int previousStage;
        private static long verifySince;

        public static void Enqueue()
        {
            P.TaskManager.EnqueueMulti
            (
                new(RegisterJob, "Register Job Swap Class"),
                new(CheckJobSwap, "Checking to see if we need to swap jobs", Utils.TaskConfig),
                new(Relic_PathTo, "Heading to the relic NPC for turnin"),
                new(TalkToResearchWay, "Talk to researchway"),
                new(SelectReport, "Selecting Report", Utils.TaskConfig),
                new(SelectRelicClass, "Selecting the class to turnin on", Utils.TaskConfig),
                new(VerifyUpgrade, "Checking tool upgrade")
            );

            // Queue the job restore before the hub queues its trip back to the crafting spot.
            if (Char_Info.Relic_SwapJob)
            {
                if (C.Relic_Stylist && Mission_Settings.RelicRun == null)
                {
                    P.TaskManager.Enqueue(() => StylistCheck(), "Applying Stylist", Utils.TaskConfig);
                    P.TaskManager.EnqueueDelay(1000);
                }
                P.TaskManager.Enqueue(ReturnBackToJob, "Restoring the tool job", Utils.TaskConfig);
            }
        }
        public static bool? RegisterJob()
        {
            IceLogging.Verbose("Registering what job to turn in on");
            TurninJob = Mission_Settings.SelectedJob;
            previousStage = CosmicHelper.Cosmic_ClassInfo()[TurninJob].Stage_Current;
            verifySince = 0;
            postRelicCounter = 0;

            return true;
        }

        private static bool? VerifyUpgrade()
        {
            if (verifySince == 0) verifySince = Environment.TickCount64;
            if (EzThrottler.Throttle("Verify tool upgrade", 500) &&
                CosmicHelper.Cosmic_ClassInfo()[TurninJob].Stage_Current > previousStage)
                return true;
            return Environment.TickCount64 - verifySince >= 8000 &&
                SchedulerMain.StopRun($"No upgrade detected for {(Job)TurninJob}. Check the tool is unequipped and visit Researchingway.");
        }

        public static bool? CheckJobSwap()
        {
            if (Char_Info.Relic_SwapJob && Char_Info.Relic_BattleJob != 0)
            {
                if (Player.Job != (Job)Char_Info.Relic_BattleJob)
                {
                    if (EzThrottler.Throttle("Swapping jobs", 1000))
                    {
                        IceLogging.Verbose($"Telling the game to swap you to jobID: {Char_Info.Relic_BattleJob}");
                        GearsetHandler.TaskClassChange((Job)Char_Info.Relic_BattleJob);
                    }

                    return false;
                }
                else
                {
                    IceLogging.Verbose("Job swap is complete! Turning in the relic now");

                    return true;
                }
            }
            else if ((uint)Player.Job != Mission_Settings.SelectedJob)
            {
                if (EzThrottler.Throttle("Swapping jobs", 1000))
                {
                    IceLogging.Verbose($"Telling the game to swap you to jobID: {Mission_Settings.SelectedJob}");
                    GearsetHandler.TaskClassChange((Job)Mission_Settings.SelectedJob);
                }
                return false;
            }
            else
            {
                IceLogging.Debug("No swap is necessary/not configured properly. Continuing on");
                return true;
            }
        }

        public static bool? Relic_PathTo()
        {
            string handle = "[Task_Relic: PathTo]";
            var zoneId = Player.Territory;

            if (NpcData.TryGetNpc(Player.Territory.RowId, NpcData.NpcType.Relic, out var npcEntry))
            {
                Vector3 randomPos = NpcData.GetRandomPointInCircle(npcEntry.Location_Circle, 0.5f);
                if (!Task_NavmeshMove.Task_NavTo(randomPos, distance: 5, npcLoc: npcEntry.Location_Npc).Value)
                {
                    if (EzThrottler.Throttle("Repair move message", 1000))
                        IceLogging.Verbose($"Pathing to repair NPC. Current distance: {Player.DistanceTo(npcEntry.Location_Npc)}", handle);
                }
                else
                {
                    IceLogging.Debug("We're close enough to the repair npc! Continuing on", handle);
                    return true;
                }
            }
            else
            {
                if (EzThrottler.Throttle("Error message: NPC", 5000))
                    IceLogging.Error("Hey! We don't have this npc coded yet, which means I forgot bout it, could you let me know\n" +
                                     $"Planet Territory ID: {Player.Territory.RowId}", handle);
            }

            return false;
        }

        public static bool? TalkToResearchWay()
        {
            if (GenericHelpers.TryGetAddonMaster<SelectString>("SelectString", out var selectString) && selectString.IsAddonReady)
            {
                IceLogging.Info("Talk to researchway complete");
                return true;
            }
            else if (GenericHelpers.TryGetAddonMaster<Talk>("Talk", out var talk) && talk.IsAddonReady)
            {
                if (EzThrottler.Throttle("Clicking the talk dialog", 100))
                {
                    talk.Click();
                }
            }

            if (NpcData.TryGetNpc(Player.Territory.RowId, NpcData.NpcType.Relic, out var npcEntry))
            {
                Utils.TryGetObjectByDataId(npcEntry.NpcId, out var researchNpc);
                if (EzThrottler.Throttle("Interacting with researchingway"))
                {
                    Utils.TargetgameObject(researchNpc);
                    Utils.InteractWithObject(researchNpc);
                }
            }

            return false;
        }

        public static bool? SelectReport()
        {
            if (GenericHelpers.TryGetAddonMaster<SelectIconString>("SelectIconString", out var selectIconString) && selectIconString.IsAddonReady)
            {
                IceLogging.Info("We're onto selecting the class to turnin, woo!");
                return true;
            }
            else if (GenericHelpers.TryGetAddonMaster<SelectString>("SelectString", out var selectString) && selectString.IsAddonReady)
            {
                if (EzThrottler.Throttle("Selecting the research one"))
                    selectString.Entries[0].Select();
            }

            return false;
        }

        public static bool? SelectRelicClass()
        {
            Dictionary<uint, bool> jobUnlocked = new()
            {
                [8] = true,
                [9] = true,
                [10] = true,
                [11] = true,
                [12] = true,
                [13] = true,
                [14] = true,
                [15] = true,
                [16] = true,
                [17] = true,
                [18] = true,
            };
            foreach (var jobId in jobUnlocked)
            {
                if (Player.GetLevel((Job)jobId.Key) == 0)
                    jobUnlocked[jobId.Key] = false;
            }

            if (EzThrottler.Throttle("Throttle job unlock message", 1000))
                IceLogging.Debug($"Amount of jobs unlocked: {jobUnlocked.Where(x => x.Value).Count()}");
            uint selectedEntry = 0;
            foreach (var jobId in jobUnlocked)
            {
                if (TurninJob == jobId.Key)
                    break;
                else
                {
                    if (jobId.Value)
                        selectedEntry += 1;
                }
            }


            if (GenericHelpers.TryGetAddonMaster<SelectIconString>("SelectIconString", out var selectIconString) && selectIconString.IsAddonReady)
            {
                if (EzThrottler.Throttle($"Selecting jobId: {TurninJob}"))
                {
                    IceLogging.Debug($"Selecting Entry: {selectedEntry} for job: {TurninJob} to turnin relic");
                    selectIconString.Entries[selectedEntry].Select();
                }
            }
            else if (GenericHelpers.TryGetAddonMaster<SelectYesno>("SelectYesno", out var selectYesno) && selectYesno.IsAddonReady)
            {
                if (EzThrottler.Throttle("Selecting yes for turnin"))
                {
                    IceLogging.Verbose("Selecting yes for the turnin");
                    selectYesno.Yes();
                }
            }
            else if (GenericHelpers.TryGetAddonMaster<Talk>("Talk", out var talk) && talk.IsAddonReady)
            {
                if (EzThrottler.Throttle("Clicking the talk dialog", 50))
                {
                    IceLogging.Verbose("Clicking the talk dialog");
                    talk.Click();
                }
            }
            else if (!Player.IsBusy)
            {
                IceLogging.Info("No longer busy talking to researchingway, to we're done");
                return true;
            }

            return false;

        }
        public static bool StylistCheck()
        {
            var jobId = TurninJob;

            if (CosmicHelper.CrafterJobList.Contains(jobId))
            {
                Task_TurninMission.ExecuteCommand("/stylist crafter");
            }
            else if (CosmicHelper.GatheringJobList.Contains(jobId))
            {
                Task_TurninMission.ExecuteCommand("/stylist gatherer");
            }
            return true;
        }

        private static int postRelicCounter = 0;

        public static bool? ReturnBackToJob()
        {
            if ((uint)Player.Job == TurninJob)
            {
                IceLogging.Debug("We're back on the proper job, continuing on");

                var delayAmount = C.DelayPostRelic == 0 ? 25 : C.DelayPostRelic;

                if (EzThrottler.Throttle("Add to counter", delayAmount))
                {
                    postRelicCounter += 1;
                }

                if (postRelicCounter >= 2)
                {
                    postRelicCounter = 0;
                    return true;
                }
                else
                    return false;
            }
            else
            {
                if (EzThrottler.Throttle("Swapping jobs", 1000))
                {
                    IceLogging.Verbose($"Telling the game to swap you to jobID: {TurninJob}");
                    GearsetHandler.TaskClassChange((Job)TurninJob);
                }
                return false;
            }
        }
    }
}
