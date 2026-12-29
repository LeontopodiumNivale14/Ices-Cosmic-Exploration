using ICE.Utilities.Cosmic_Helper;
using static ICE.Enums.IceState;

namespace ICE.Scheduler
{
    internal static unsafe class SchedulerMain
    {
        internal static bool EnablePlugin(bool relicRun = false)
        {
            if (!relicRun && !CanStartOnClass())
            {
                IceLogging.Info("Not starting, we're not on a crafter or gatherer");
                if (IceThrottler.Throttle("Wrong class message", 5000))
                {
                    Svc.Chat.Print(new()
                    {
                        Message = "You're not on a crafter or gatherer, so I didn't start. Swap to one and try again.",
                        Name = "I.C.E.",
                        Type = Dalamud.Game.Text.XivChatType.Notice
                    });
                }
                return false;
            }

            // Any other start (UI, command, StartUponEnterMoon, other IPC) is the user's own run.
            if (!relicRun)
            {
                Mission_Settings.RelicRun = null;
            }

            RunStatus.Clear();
            P.MissionTimer.Stopped();
            CraftPivotHandler.Reset();
            Task_CheckMissions.Reset();
            Task_OtherPlanets.Reset();
            Task_Travel.ResetFailedPlanets();
            State = Start;
            IceLogging.Info($"Setting State to: {State} / Enabling Plugin");
            Mission_Settings.SelectedJob = (uint)Player.Job;
            Task_Goals.Reset(Mission_Settings.SelectedJob);
            IceLogging.Info($"Player starting job upon pressing the start: {Mission_Settings.SelectedJob}");
            GenericManager.StorePandoraStates();
            return true;
        }

        // Agenda swaps to the class that it needs by itself, and the lottery doesn't care what class you're on
        private static bool CanStartOnClass()
            => PlayerHelper.UsingSupportedJob()
            || C.SelectedMode == ModeSelect.AgendaMode
            || AddonHelper.IsAddonActive("WKSLottery");

        internal static bool DisablePlugin()
        {
            IceLogging.Debug("Stopping the plugin state", "[Schedular - Disable Plugin]");
            State = IceState.Idle;
            P.MissionTimer.Stopped();
            P.TaskManager.Abort();
            GenericManager.RestorePandoraStates();
            Task_Travel.Stop();
            RunStatus.Clear();

            return true;
        }

        // Debug only settings
        internal static bool DebugOOMMain = false;
        internal static bool DebugOOMSub = false;

        internal static IceState State = Idle;
        internal static MissionAttributes MissionState = MissionAttributes.None;

        internal static void Tick()
        {
            if (P.TaskManager.NumQueuedTasks == 0 && State != Idle)
            {
                RunStatus.StepStarted();
                switch (State)
                {
                    case Gambling: Task_Gamba.Enqueue(); break;
                    case Start: Task_CheckState.Enqueue(); break;
                    case Spiritbond: Task_Spiritbond.Enqueue(); break;
                    case Repair: Task_Repair.Enqueue(); break;
                    case HubReturn: Task_HubActivities.Enqueue(); break;
                    case GrabMission: Task_CheckMissions.Enqueue(); break;
                    case Waiting: Task_CheckMissions.EnqueueWaitRecheck(); break;
                    case AbandonMission: Task_AbandonMission.Enqueue(); break;
                    case ExecutingMission: Task_ExecuteMission.Enqueue(); break;
                    case ScoreCheck: Task_CheckScore.Enqueue(); break;
                    case TurninMission: Task_TurninMission.Enqueue(); break;
                    case Craft: Task_Craft.Enqueue(); break;
                    case Gather: Task_Gather.Enqueue(); break;
                    case Fish: Task_Fishing.Enqueue(); break;
                    case DualClass: Task_DualClass.Enqueue(); break;
                    case ManualMode: Task_Manual.Enqueue(); break;
                    case ArtifactSearch: Task_ArtifactSearch.Enqueue_DroneCheck(); break;
                    default:
                        var unknown = State;
                        DisablePlugin();
                        RunStatus.Stopped($"It ended up in a state that I can't do anything with ({unknown})");
                        break;
                }
            }
        }
    }
}