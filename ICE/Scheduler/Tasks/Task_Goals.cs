using ICE.Utilities.Cosmic_Helper;
using ICE.Utility_Ex;
using System.Collections.Generic;
using static ICE.Scheduler.Tasks.Task_CheckMissions;

namespace ICE.Scheduler.Tasks
{
    /// <summary>
    /// Runs the goals on your agenda. Before every mission it checks which goal it's on (Check), and then finds a mission for that one (Enqueue). <br></br>
    /// What to do is all in GoalOrder, this is only the part that does it
    /// </summary>
    internal static class Task_Goals
    {
        private const string tag = "Task: Goals";
        private const int ToolsTimeout = 10_000;
        private const int MaxEmptyChecks = 3; // in a row, where there was nothing to grab or reroll
        private const int MaxRerolls = 150; // in a row without getting anything
        private const int MissionsAfterMaxRerolls = 5; // Otherwise it'd do all of those rerolls again after every single mission

        private static GoalMemory memory = new(0);
        private static bool gotMission;
        private static int emptyChecks;
        private static int emptyBoards;
        private static long toolsGiveUpAt;
        private static (uint MissionId, TurninState Turnin) turninFor;

        /// <summary>The goals only decide things while your own agenda is going. A relic run has its own goal</summary>
        public static bool Running => SchedulerMain.State != IceState.Idle && C.SelectedMode == ModeSelect.AgendaMode && Mission_Settings.RelicRun == null;

        /// <summary>What it's working on right now, for the hub + the ui</summary>
        public static bool WorkingOnTool { get; private set; }

        public static void Reset(uint startJob)
        {
            memory = new(startJob);
            gotMission = false;
            emptyChecks = 0;
            emptyBoards = 0;
            toolsGiveUpAt = 0;
            turninFor = default;
            WorkingOnTool = false;
        }

        /// <summary>Where all of the goals are at right now</summary>
        public static GoalOrder Now() => For(MissionPlayer.Real(Mission_Settings.SelectedJob));

        /// <summary>Same thing, but for whoever the mission pages are showing it for</summary>
        public static GoalOrder For(MissionPlayer player)
        {
            // While it's stopped none of what happened in the last run counts
            var remembered = Running ? memory : new GoalMemory(player.Job);
            return new(C.Agenda_Goals, player, remembered, Task_OtherPlanets.CanGoTo, ItemCount);
        }

        private static int ItemCount(uint itemId) => PlayerHelper.GetItemCount(itemId, out var count) ? count : 0;

        #region Which goal

        public static bool? Check()
        {
            if (!Player.Available || !PlayerHelper.IsScreenReady())
                return false;

            if (C.Agenda_Goals.Count == 0)
            {
                Stop("You don't have any goals yet. Add some on the Goals tab of My Missions");
                return true;
            }
            if (!PlayerHelper.IsInCosmicZone())
            {
                Stop("You're not on one of the planets, so I can't work on your goals");
                return true;
            }

            if (gotMission)
            {
                gotMission = false;
                memory.AfterMission();
            }
            AgendaGoals.FillInPlanets();

            var order = Now();
            if (!order.ToolsLoaded)
            {
                // Takes a moment to load in right after getting to a planet
                if (toolsGiveUpAt == 0)
                    toolsGiveUpAt = Environment.TickCount64 + ToolsTimeout;
                if (Environment.TickCount64 < toolsGiveUpAt)
                    return false;
            }
            else
            {
                toolsGiveUpAt = 0;
            }

            RememberDone(order);
            foreach (var status in order.Goals)
                IceLogging.Debug($"[Goal {status.Number}] {status.Title}: {status.Text} | {(status.Done ? "Done" : status.Problem ?? $"{CosmicHelper.GetJobName(status.Job)} on {MoonRegistery.GetDisplayName(status.Planet)}")}", tag);

            if (order.Working is not { } working)
            {
                NothingToWorkOn(order);
                return true;
            }

            IceLogging.Info($"Working on goal {working.Number}: {working.Title} ({working.Text}) as {CosmicHelper.GetJobName(working.Job)}", tag);
            Mission_Settings.SelectedJob = working.Job;
            Mission_Settings.Mode = GoalOrder.RerollMode(working);
            WorkingOnTool = working.Goal.Type == GoalType.ToolLevel;

            if (working.Planet != Player.Territory.RowId)
            {
                GoTo(working);
                return true;
            }

            P.TaskManager.Enqueue(() => Task_CheckState.HubActivityCheck(), "Checking for reasons to go to hub");
            return true;
        }

        private static void RememberDone(GoalOrder order)
        {
            foreach (var status in order.Goals)
            {
                if (status.Done && !status.Goal.Type.IsPerClass())
                    memory.MarkDone(status.Goal, 0);
                foreach (var part in status.Parts.Where(x => x.Done))
                    memory.MarkDone(status.Goal, part.Job);
            }
        }

        private static void NothingToWorkOn(GoalOrder order)
        {
            var left = order.Goals.Where(x => !x.Done).ToList();
            if (left.Count == 0)
            {
                Stop("All of your goals are done");
                return;
            }

            var reasons = string.Join("\n", left.Select(x => $"Goal {x.Number} ({x.Title}): {x.Problem}"));
            if (left.Any(x => x.Later))
            {
                var missions = left.Where(x => x.Later).SelectMany(WaitingFor).Distinct().ToList();
                Wait("None of the missions for your goals are up right now", ClosestWindow(missions));
                IceLogging.Debug($"These can't run right now:\n{reasons}", tag);
                return;
            }

            var done = order.Goals.Count - left.Count;
            Stop($"{(done > 0 ? $"{done} of your {order.Goals.Count} goals are done, and I had to skip the rest" : "None of your goals can run right now")}:\n{reasons}");
        }

        // The weather/timed ones on your list for that goal, only used for showing when the next one is
        private static IEnumerable<uint> WaitingFor(GoalStatus status) => CosmicInfo.Missions
            .Where(x => x.Value.MapInfo.TerritoryId == Player.Territory.RowId && x.Value.IsProvisional && (!status.Goal.OnlyMine || C.MissionConfig.TryGetValue(x.Key, out var config) && config.Enabled))
            .Where(x => status.Goal.Jobs.Count == 0 || status.Goal.Jobs.Any(y => x.Value.Jobs.Contains(y) && !status.Parts.Any(z => z.Job == y && z.Done)))
            .Select(x => x.Key);

        private static void Stop(string message)
        {
            Task_CheckState.Notification(message);
            SchedulerMain.State = IceState.Idle;
            P.TaskManager.Tasks.Clear();
        }

        /// <summary>It's going to look at everything again from the start, that's also what notices the weather changing</summary>
        public static void LookAgain()
        {
            memory.ForgetNothingUp();
            SchedulerMain.State = IceState.Start;
        }

        private static void GoTo(GoalStatus working)
        {
            var planet = MoonRegistery.GetDisplayName(working.Planet);
            memory.AddTrip(working.Goal, working.Job, working.Planet);

            IceLogging.ChatInfo($"Going to {planet} for goal {working.Number} ({working.Title})", "[I.C.E.]");
            Task_OtherPlanets.GoTo(working.Planet, () => SchedulerMain.State = IceState.Start);
            RunStatus.Set($"Traveling to {planet}", $"Goal {working.Number} ({working.Title}, {CosmicHelper.GetJobName(working.Job)}) can't move here, so it needs to go there");
        }

        #endregion

        #region What to turn in at

        /// <summary>What you've set for the mission that you're on, unless the goal needs it to be something else</summary>
        public static TurninState TurninGoal(ConfigFiles.Config.MissionSettings config)
            => Running && turninFor.MissionId != 0 && turninFor.MissionId == CosmicHelper.CurrentLunarMission ? turninFor.Turnin : config.TurninGoal;

        #endregion

        #region Turning in the tool

        /// <summary>A tool goal can't finish without this, so it doesn't care about the setting. But if it keeps going wrong then it's not worth the trip</summary>
        public static bool ShouldTurnin(uint job, int stage) => (C.TurninRelic || WorkingOnTool) && !memory.TurninKeepsFailing(job, stage);

        /// <summary>Call this when the turnin starts. If it worked then the next one is for a different stage</summary>
        public static void TurninStarted()
        {
            var job = Mission_Settings.SelectedJob;
            memory.AddTurnin(job, CosmicHelper.Cosmic_ClassInfo()[job].Stage_Current);
        }

        #endregion

        #region Finding a mission

        public static void EnqueueMissions()
        {
            P.TaskManager.EnqueueMulti
                (
                    new(() => StillTheSameGoal(), "Checking which goal we're on"),
                    new(() => OpenMissionUi(true), "Opening Mission Ui"),
                    new(() => CheckBoard(), "Checking the board for our goal")
                );
        }

        // Everything after this only works for the goal that got picked in the check, so if that changed then go back to it
        private static GoalStatus? CurrentGoal(GoalOrder order)
            => CosmicHelper.CurrentLunarMission == 0 && order.Working is { } working
            && working.Job == Mission_Settings.SelectedJob && working.Planet == Player.Territory.RowId ? working : null;

        private static bool StartOver()
        {
            SchedulerMain.State = IceState.Start;
            P.TaskManager.Tasks.Clear();
            return true;
        }

        private static bool? StillTheSameGoal() => CurrentGoal(Now()) == null ? StartOver() : true;

        private static bool? CheckBoard()
        {
            // While it's rerolling this happens after every single one, so it stays on that
            if (RunStatus.IsRerolling)
                RunStatus.BackToReroll();
            else
                RunStatus.Set($"Checking the board for {CosmicHelper.GetJobName(Mission_Settings.SelectedJob)}");

            // Same as the other modes: it goes by where you have it in the priority order
            var drones = MissionOrder.DroneSearchRuns(Player.Territory.RowId);
            var order = MissionOrder.CheckOrder();
            var dronesFirst = order.IndexOf(MissionTypes.DroneSearch) is >= 0 and var spot && spot < order.IndexOf(MissionTypes.Standard);

            if (drones && dronesFirst)
                P.TaskManager.Enqueue(() => Task_ArtifactSearch.RefreshMapInfo(), "Inserting Drone Task");
            P.TaskManager.Enqueue(() => PickMission(), "Picking a mission for our goal");
            if (drones && !dronesFirst)
                P.TaskManager.Enqueue(() => Task_ArtifactSearch.RefreshMapInfo(), "Inserting Drone Task");
            P.TaskManager.Enqueue(() => FindReroll(), "Find mission to reroll for");
            return true;
        }

        private static bool? PickMission()
        {
            if (!BoardIsReady(tag, Mission_Settings.SelectedJob))
                return false;

            var order = Now();
            if (CurrentGoal(order) is not { } working)
                return StartOver();

            var board = MissionBoard.Read();
            if (!MissionOrder.BoardIsFor(working.Job, board.Basic))
            {
                // Hasn't loaded in yet, or this class doesn't have any here. The weather/timed ones + red alerts don't need it
                if (++emptyBoards < MaxEmptyChecks)
                    return null;
                board = board with { Basic = [] };
            }
            else
            {
                emptyBoards = 0;
            }

            if (order.Pick(board, x => IceLogging.Verbose(x, tag)) is not { } pick)
                return true;

            Mission_Settings.Mode = pick.Mode;
            turninFor = pick.Turnin is { } turnin ? (pick.MissionId, turnin) : default;
            EnqueueGrab(pick.MissionId, pick.Reason);
            return true;
        }

        private static bool? FindReroll()
        {
            var order = Now();
            if (CurrentGoal(order) is not { } working)
                return StartOver();

            // The drone search closes it
            if (!MissionUiIsOpen(tag) || !BoardIsReady(tag, working.Job))
                return false;

            var name = CosmicHelper.GetJobName(working.Job);
            var basic = CosmicHandler.Basic_AvailableMissions();
            if (!MissionOrder.BoardIsFor(working.Job, basic))
                basic = [];

            var library = order.WorthRerollingFor(working, basic);
            if (library.Values.All(x => x.Count == 0))
            {
                NothingToGrab(working, order.Specials(working).Count > 0 ? null : "The missions for it aren't on the board. You might need to unlock them first");
                return true;
            }

            if (memory.Rerolls >= MaxRerolls)
            {
                emptyChecks = MaxEmptyChecks;
                NothingToGrab(working, $"Rerolled {memory.Rerolls} times as {name}, and nothing for it showed up", MissionsAfterMaxRerolls);
                memory.Rerolls = 0;
                return true;
            }

            Rerolls.Update(basic);
            var mode = GoalOrder.RerollMode(working);
            if (MissionOrder.PickReroll(library, basic, mode, MissionPlayer.Real(working.Job), Rerolls) is not { } reroll)
            {
                var ignored = MissionOrder.IgnoredDualClass(basic, MissionPlayer.Real(working.Job));
                NothingToGrab(working, $"None of the ranks that it needs are on the board for {name}. You might need to unlock them first by doing lower ranks{(ignored.Length > 0 ? $". {ignored}" : "")}");
                return true;
            }

            IceLogging.Debug($"Rerolling [{reroll.MissionId}] ({reroll.Rank})", tag);
            emptyChecks = 0;
            memory.Rerolls++;
            Rerolls.LastRank = reroll.Rank;
            Mission_Settings.Mode = mode;
            RunStatus.Reroll($"Rerolling for {name} ({memory.Rerolls} in a row)", $"Nothing on the board is worth it for goal {working.Number} ({working.Title})", ClosestWindow(order.Specials(working)));
            P.TaskManager.EnqueueMulti
                (
                    new(() => Mission_ChangeJob(reroll.MissionId), "Changing to correct job for reroll"),
                    new(() => GrabMission(reroll.MissionId, true), "Grabbing mission to reroll")
                );
            return true;
        }

        /// <param name="problem">Why it's getting skipped. Null = it's only waiting on the weather/time/red alerts</param>
        private static void NothingToGrab(GoalStatus working, string? problem, int skipFor = 1)
        {
            // The board (or the next part of a sequence) can take a moment to show up, so it gets more than one chance
            if (++emptyChecks < MaxEmptyChecks)
            {
                P.TaskManager.EnqueueDelay(1000);
                return;
            }

            emptyChecks = 0;
            emptyBoards = 0;
            RunStatus.EndReroll();
            if (problem != null)
                memory.Skip(working.Goal, working.Job, problem, skipFor);
            else
                memory.SetNothingUp(working.Goal, working.Job, working.Planet);
            IceLogging.Info($"Skipping goal {working.Number} ({working.Title}) as {CosmicHelper.GetJobName(working.Job)} for now: {problem ?? "none of the missions for it are up"}", tag);
            StartOver();
        }

        /// <summary>We're in a mission that got picked, so this isn't for the rerolls</summary>
        public static void GotMission()
        {
            gotMission = true;
            memory.AddTry(CosmicHelper.CurrentLunarMission);
            emptyChecks = 0;
            emptyBoards = 0;
        }

        /// <summary>It was gone by the time that we wanted to grab it</summary>
        public static void GrabFailed(uint missionId) => memory.GrabFailed(missionId);

        #endregion
    }
}
