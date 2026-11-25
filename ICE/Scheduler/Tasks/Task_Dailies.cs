using ECommons.GameHelpers;
using FFXIVClientStructs.FFXIV.Component.GUI;
using ICE.Sounds;
using ICE.Utilities.Cosmic_Helper;
using ICE.Utilities.Dailies;
using System.Collections.Generic;
using static ECommons.UIHelpers.AddonMasterImplementations.AddonMaster;
using MissionRank = FFXIVClientStructs.FFXIV.Client.Game.WKS.WKSMissionModule.MissionRank;

namespace ICE.Scheduler.Tasks
{
    /// <summary>
    /// Dailies mode: do missions until today's Stellar Successes target is met, letting the Dailies planner
    /// pick each one (class + mission) from the character's perk priorities. Everything after the grab
    /// (moving, executing, scoring, turning in) is ICE's normal mission flow.
    /// </summary>
    internal static unsafe class Task_Dailies
    {
        private const string Tag = "[Dailies]";
        private const int MaxGrabAttempts = 2;    // a pick that never starts is skipped after this many tries
        private const int RunSafetyCap = 6;       // stop after this many picks if Stellar Successes can't be read
        // Leveling classes go for gold for this long, then take what they have (see TargetRank).
        private const double BudgetMarginSeconds = 30, BudgetMinSeconds = 90, BudgetMaxSeconds = 180, BudgetNoRecordSeconds = 120;

        private static readonly Dictionary<uint, int> _grabAttempts = new();
        private static readonly HashSet<uint> _skipped = new();
        private static DailiesReader.SuccessInfo? _successes;
        private static int _successesReadAtEnded = -1;
        private const double SuccessesSettleSeconds = 3;   // the game adds a mission's points a moment after it ends
        private static DateTime _successesDeadline;
        private static int _picks;
        private static readonly HashSet<uint> _finalRelicTried = new();

        /// <summary>Called when the plugin is started.</summary>
        internal static void ResetRun()
        {
            _grabAttempts.Clear();
            _skipped.Clear();
            _successes = null;
            _successesReadAtEnded = -1;
            _picks = 0;
            _finalRelicTried.Clear();
        }

        public static void Enqueue()
        {
            P.TaskManager.EnqueueMulti
                (
                    new(() => BeginSuccessCheck(), "Dailies: checking today's progress"),
                    new(() => ReadSuccesses(), "Dailies: reading Stellar Successes"),
                    new(() => CloseSuccesses(), "Dailies: closing Stellar Successes"),
                    new(() => Task_CheckMissions.OpenMissionUi(), "Opening Mission Ui"),
                    new(() => PickAndGrab(), "Dailies: picking the next mission")
                );
        }

        private static bool? BeginSuccessCheck()
        {
            _successesDeadline = DateTime.Now.AddSeconds(10);
            return true;
        }

        private static bool? ReadSuccesses()
        {
            // Points only change when a mission ends (a repeat too): reuse the last reading until then.
            if (_successes != null && _successesReadAtEnded == DailiesDoneTracker.EndedCount)
                return CheckDone();

            // Right after a mission ends, give the game a moment to add its points.
            if ((DateTime.Now - DailiesDoneTracker.LastEnded).TotalSeconds < SuccessesSettleSeconds)
                return false;

            if (DailiesReader.TryReadSuccesses(out var s) && s.Target > 0)
            {
                _successes = s;
                _successesReadAtEnded = DailiesDoneTracker.EndedCount;
                IceLogging.Info($"Stellar Successes: {s.Points}/{s.Target}", Tag);
                return CheckDone();
            }

            if (DateTime.Now > _successesDeadline)
            {
                IceLogging.Error("Couldn't read Stellar Successes; continuing without it (safety cap applies)", Tag);
                _successes = null;
                return true;
            }

            if (GenericHelpers.TryGetAddonMaster<WKSHud>("WKSHud", out var hud) && hud.IsAddonReady
                && EzThrottler.Throttle("Dailies: open Stellar Successes", 2000))
                hud.Steller();

            return false;
        }

        private static bool? CheckDone()
        {
            if (_successes is { IsDone: true } s)
            {
                // Relic reports deferred while staying put get done before stopping (with relic turn-in on).
                if (C.TurninRelic && DailiesMissionState.ResearchReady())
                {
                    var ready = ReadyRelicJob(_finalRelicTried);
                    if (ready != 0)
                    {
                        _finalRelicTried.Add(ready);
                        IceLogging.Info($"Dailies done; reporting the {(Job)ready} relic before stopping", Tag);
                        Mission_Settings.SelectedJob = ready;
                        Task_HubActivities.RelicTurnin = true;
                        SchedulerMain.State = IceState.HubReturn;
                        P.TaskManager.Tasks.Clear();
                        return true;
                    }
                }
                Stop($"Dailies done for today ({s.Points}/{s.Target} Stellar Success points).");
                return true;
            }
            return true;
        }

        private static bool? CloseSuccesses()
        {
            if (GenericHelpers.TryGetAddonByName<AtkUnitBase>(DailiesReader.AchievementAddon, out var addon) && GenericHelpers.IsAddonReady(addon))
            {
                if (EzThrottler.Throttle("Dailies: close Stellar Successes", 500))
                    addon->Close(true);
                return false;
            }
            return true;
        }

        private static bool? PickAndGrab()
        {
            if (_successes == null && _picks >= RunSafetyCap)
            {
                Stop($"Stopped after {_picks} missions: Stellar Successes couldn't be read, so today's progress is unknown.");
                return true;
            }

            var plan = BuildPlan(out var notReady);
            if (plan == null)
            {
                if (EzThrottler.Throttle("Dailies: not ready", 5000))
                    IceLogging.Verbose(notReady, Tag);
                return false;
            }

            var next = plan.Next;
            if (next == null)
            {
                Stop("Dailies: no mission on this moon fits your perks right now. Try another moon, or wait for criticals/provisionals.");
                return true;
            }

            var missionId = next.PickedMission;
            var sheet = CosmicHelper.SheetMissionDict[missionId];
            var missionJob = sheet.Jobs[0];

            _grabAttempts[missionId] = _grabAttempts.TryGetValue(missionId, out var n) ? n + 1 : 1;
            if (_grabAttempts[missionId] > MaxGrabAttempts)
            {
                IceLogging.Info($"Couldn't start {missionId} after {MaxGrabAttempts} tries; skipping it for this run", Tag);
                _skipped.Add(missionId);
                return false; // re-plan without it on the next frame
            }

            _picks++;
            Mission_Settings.SelectedJob = missionJob;
            IceLogging.Info($"Pick #{_picks}: {(Job)next.Job} → [{missionId}] {sheet.Name} — {next.PickedMissionNote}\n" +
                $"Perks: {string.Join(" > ", plan.Perks)} | Chain: {plan.ChainCount?.ToString() ?? "?"}", Tag);
            Task_CheckMissions.Dailies_Grab(missionId, missionJob);
            return true;
        }

        /// <summary>Reads boards / chain / caps and runs the planner; null when the game data isn't ready.</summary>
        internal static DailiesPlanner.Plan? BuildPlan(out string notReady)
        {
            notReady = "";
            if (!DailiesMissionState.ResearchReady())
            {
                notReady = "Waiting for the research module to load";
                return null;
            }
            if (!DailiesMissionState.TryRead(out var mem))
            {
                notReady = "Mission boards not readable yet";
                return null;
            }

            var boards = new Dictionary<uint, HashSet<uint>>();
            var provisionals = new HashSet<uint>();
            var criticals = new HashSet<uint>();
            foreach (var (job, jm) in mem)
            {
                boards[job] = jm.Basic;
                provisionals.UnionWith(jm.Provisional);
                provisionals.UnionWith(jm.Sequential);
                criticals.UnionWith(jm.Critical);
            }

            var excluded = new HashSet<uint>(DailiesDoneTracker.DoneToday((ulong)Player.CID));
            excluded.UnionWith(_skipped);
            excluded.UnionWith(UnsupportedMissions.Ids);

            var capped = DailiesReader.TryReadDronebits(out var bits, out var cap) && cap > 0 && bits >= cap;
            return DailiesPlanner.Evaluate(DailiesMissionState.GoldChain(), boards, excluded, criticals, capped, provisionals);
        }

        private static void Stop(string message)
        {
            IceLogging.ChatInfo(message, "[I.C.E.]");
            if (C.PlaySoundAlert)
                _ = SoundPlayer.PlaySoundAsync();
            P.NotificationIPC.NotifyUser();
            SchedulerMain.State = IceState.Idle;
            P.TaskManager.Tasks.Clear();
        }

        // ---------- used by other tasks: turn-in target (Task_CheckScore), relic report (Task_CheckState) ----------

        /// <summary>
        /// Turn-in target. Always aims for gold. A class still leveling settles for what it has (bronze or
        /// better) once the mission has run past its gold budget (<see cref="GoldBudget"/>), but only after
        /// this character has a gold today (the daily gold goal) and when Leveling ranks above Gold (or Gold
        /// is off). Gold doesn't change leveling XP; the budget stops long-timer missions (e.g. a 30-minute
        /// FSH B with a 40k gold score) from eating the run. Timeouts are handled by ICE as usual.
        /// </summary>
        internal static MissionRank TargetRank(uint missionId)
        {
            if (!CosmicHelper.SheetMissionDict.TryGetValue(missionId, out var m) || m.Jobs.Count == 0)
                return MissionRank.Gold;
            if (!DailiesDoneTracker.GoldToday((ulong)Player.CID))
                return MissionRank.Gold;

            var levelingFirst = DailiesPerks.Above(DailiesPerks.Current(), DailiesPerk.Leveling, DailiesPerk.Gold);
            var classLevel = Player.GetLevel((Job)m.Jobs[0]);
            if (!levelingFirst || classLevel >= DailiesPlanner.MaxClassLevel)
                return MissionRank.Gold;

            var since = DailiesDoneTracker.ActiveSince;
            var overBudget = since != DateTime.MinValue && (DateTime.Now - since).TotalSeconds >= GoldBudget(missionId);
            return overBudget ? MissionRank.Bronze : MissionRank.Gold;
        }

        /// <summary>
        /// Seconds a leveling class keeps going for gold: ICE's recorded average gold time for this mission
        /// + 30 s, kept between 90 s and 180 s; 120 s without a record. (ICE records times for missions it runs,
        /// shared across characters.)
        /// </summary>
        internal static double GoldBudget(uint missionId)
        {
            var avg = DailiesPlanner.GoldRecord(missionId).AvgTime;
            return avg > 0 ? Math.Clamp(avg + BudgetMarginSeconds, BudgetMinSeconds, BudgetMaxSeconds) : BudgetNoRecordSeconds;
        }

        /// <summary>A class whose relic is ready to report (all research at Needed, next stage open); the selected class first.</summary>
        internal static uint ReadyRelicJob(IReadOnlySet<uint>? skip = null)
        {
            var info = CosmicHelper.Cosmic_ClassInfo();
            bool Ready(uint job) => info.TryGetValue(job, out var r) && r.Stage_Current < r.Stage_Next
                && r.CurrentExp.Count > 0 && r.CurrentExp.All(e => e.Value.Current >= e.Value.Needed);
            var selected = Mission_Settings.SelectedJob;
            if ((skip == null || !skip.Contains(selected)) && Ready(selected))
                return selected;
            return info.Keys.FirstOrDefault(j => (skip == null || !skip.Contains(j)) && Ready(j));
        }

        /// <summary>
        /// Relic report deferral: when the next pick is a DoL mission right where the player
        /// stands, do it first and report later, instead of a hub trip that loses the spot. Only while the daily
        /// isn't done; the report happens once the next pick means travelling anyway, or before stopping.
        /// </summary>
        internal static bool DeferRelicTurnin()
        {
            if (_successes is { IsDone: true })
                return false;
            var plan = BuildPlan(out _);
            var next = plan?.Next;
            var defer = next != null && next.PickNearDoL;
            if (defer)
                IceLogging.Info($"Relic report deferred: next pick {(Job)next!.Job} [{next.PickedMission}] is right here", Tag);
            return defer;
        }
    }
}
