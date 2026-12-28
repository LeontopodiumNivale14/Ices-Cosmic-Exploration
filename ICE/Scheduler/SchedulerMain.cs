using ECommons.GameHelpers;
using ICE.Utilities.Cosmic_Helper;
using static ICE.Enums.IceState;

namespace ICE.Scheduler
{
    internal static unsafe class SchedulerMain
    {
        internal static string RunStatus = "";
        internal static ResearchProgress Research = new();
        internal static int Rerolls;
        internal static long ResearchWaitStarted;
        internal static bool Focused => Mission_Settings.RelicRun == null && C.SelectedMode != ModeSelect.RelicMode && C.FocusJob != 0;
        internal static bool SingleClassMissions => Focused || Cycle != null ||
            (C.SelectedMode == ModeSelect.RelicMode && Mission_Settings.RelicRun == null);

        internal static ClassCycle? Cycle;
        internal static bool CycleSelected => Mission_Settings.RelicRun == null && C.SelectedMode != ModeSelect.AgendaMode &&
            (C.SelectedMode == ModeSelect.RelicMode ? (C.CycleRelicClasses ?? C.CycleClasses) : C.CycleClasses && !Focused);

        internal static bool FinishClass(string reason)
        {
            if (Cycle == null) return StopRun(reason);
            var job = Cycle.Current;
            Cycle.Finished();
            if (Cycle.Current == 0)
                return StopRun($"No more applicable classes. {(Job)job}: {reason}");

            IceLogging.ChatInfo($"{(Job)job}: {reason}", "[I.C.E.]");
            return AdvanceCycle(false);
        }

        internal static bool AdvanceCycle(bool waiting)
        {
            P.TaskManager.Tasks.Clear();
            ResearchWaitStarted = 0;
            Rerolls = 0;
            State = waiting ? Waiting : Start;
            RunStatus = waiting ? "No matching boards. Rechecking classes in 15 seconds."
                : $"Checking {CosmicHelper.GetJobName(Cycle!.Current)}...";
            return true;
        }

        internal static string? FocusWarning
        {
            get
            {
                if (!Focused || (uint)Player.Job == C.FocusJob) return null;
                var active = (uint)Player.Job is >= 8 and <= 18 ? CosmicHelper.GetJobName((uint)Player.Job) : Player.Job.ToString();
                return $"Start blocked. You're on {active}. Switch to {CosmicHelper.GetJobName(C.FocusJob)} or change Focus class in Mission Setup.";
            }
        }

        internal static bool StopRun(string reason)
        {
            DisablePlugin();
            RunStatus = reason;
            IceLogging.ChatInfo(reason, "[I.C.E.]");
            if (C.PlaySoundAlert) _ = Sounds.SoundPlayer.PlaySoundAsync();
            P.NotificationIPC.NotifyUser();
            return true;
        }

        internal static bool EnablePlugin(bool relicRun = false)
        {
            // Any other start (UI, command, StartUponEnterMoon, other IPC) is the user's own run.
            if (!relicRun)
            {
                Mission_Settings.RelicRun = null;
            }

            if (FocusWarning is { } warning)
            {
                RunStatus = warning;
                IceLogging.ChatInfo(RunStatus, "[I.C.E.]");
                return false;
            }
            RunStatus = "Checking mission requirements...";
            Cycle = CycleSelected ? new ClassCycle(C.JobPrio.Where(job =>
                job is >= 8 and <= 18 && Player.GetLevel((Job)job) > 0 && GearsetHandler.HasGearset(job)),
                (uint)Player.Job, Player.Territory.RowId, Player.Position) : null;
            if (Cycle is { Current: 0 })
            {
                Cycle = null;
                RunStatus = "Equip a crafting or gathering class or save a gearset first.";
                IceLogging.ChatInfo(RunStatus, "[I.C.E.]");
                return false;
            }
            Research = new();
            Rerolls = 0;
            ResearchWaitStarted = 0;
            State = Start;
            IceLogging.Info($"Setting State to: {State} / Enabling Plugin");
            Mission_Settings.SelectedJob = (uint)Player.Job;
            IceLogging.Info($"Player starting job upon pressing the start: {Mission_Settings.SelectedJob}");
            GenericManager.StorePandoraStates();
            return true;
        }
        internal static bool DisablePlugin()
        {
            IceLogging.Debug("Stopping the plugin state", "[Schedular - Disable Plugin]");
            Cycle = null;
            RunStatus = "Stopped.";
            State = IceState.Idle;
            P.TaskManager.Abort();
            P.Artisan.RestoreConsumables();
            GenericManager.RestorePandoraStates();
            if (P.Navmesh.Installed)
            {
                if (P.Navmesh.IsRunning())
                    P.Navmesh.Stop();
            }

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
                    default: DisablePlugin(); break;
                }
            }
        }
    }
}