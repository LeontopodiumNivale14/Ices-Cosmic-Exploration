using FFXIVClientStructs.FFXIV.Client.Game.WKS;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using ICE.Sounds;
using ICE.Ui.MainUi.MissionPages;
using ICE.Utilities.Cosmic_Helper;
using ICE.Utilities.GatheringHelper;
using ICE.Utilities.GatheringHelper.RouteLoader;
using ICE.Utility_Ex;
using System.Collections.Generic;

namespace ICE.Scheduler.Tasks
{
    /// <summary>
    /// Finds the next mission and grabs it. Every pass goes through the same steps, and stops at the first one that has something: <br></br>
    /// 1. Something that's available here, going down the priority order (drone search is in there too) <br></br>
    /// 2. A weather/timed/sequence mission on another planet, that gets checked right after the ones that are here (Task_OtherPlanets) <br></br>
    /// 3. Rerolling the standard missions <br></br>
    /// 4. Waiting for something to show up, if there's nothing to reroll for <br></br>
    /// What gets picked is all in MissionOrder, this is only the part that does it
    /// </summary>
    internal static class Task_CheckMissions
    {
        public enum MissionKind
        {
            Critical,
            Weather,
            Timed,
            Sequence,
            Ex,
            Master,
            A,
            B,
            C,
            D,
            Unknown,
        }

        private static readonly MissionKind[] SpecialKinds = [MissionKind.Critical, MissionKind.Weather, MissionKind.Timed, MissionKind.Sequence];
        private static readonly MissionKind[] StandardKinds = [MissionKind.Ex, MissionKind.A, MissionKind.B, MissionKind.C, MissionKind.D];

        private const int BoardTimeout = 3000;
        private const int MaxEmptyChecks = 3;
        private const int MaxAwayRerolls = 50; // in a row without getting anything, some missions might not even be unlocked

        private static Dictionary<MissionKind, List<uint>> MissionLibrary = Enum.GetValues<MissionKind>().ToDictionary(x => x, _ => new List<uint>());
        internal static RerollHistory Rerolls { get; private set; } = new();
        private static int emptyChecks; // in a row, where there was nothing to grab or reroll
        private static int awayRerolls;
        private static int rerollsInARow; // only for showing it
        private static uint lastPlanet;
        private static int grabRetries;
        private static long boardGiveUpAt;

        // The boards of the other classes don't change from rerolling this one, so they only get looked at again after a mission
        private static readonly HashSet<(uint Job, uint MissionId)> othersChecked = new();
        private static readonly HashSet<uint> rerollGaveUp = new(); // Classes that aren't worth rerolling for until after the next mission

        public static void Enqueue()
        {
            // The goals have their own way of picking
            if (Task_Goals.Running)
            {
                Task_Goals.EnqueueMissions();
                return;
            }

            P.TaskManager.EnqueueMulti
                (
                    new(() => RefreshMissionLibrary(), "Refreshing the mission library"),
                    new(() => CheckLibrary(), "Checking if there's anything to run here"),
                    new(() => OpenMissionUi(), "Opening Mission Ui"),
                    new(() => CheckTabs(), "Checking tabs for valid missions")
                );
        }

        /// <summary>Forgets everything from the last run</summary>
        public static void Reset()
        {
            Rerolls = new();
            emptyChecks = 0;
            awayRerolls = 0;
            rerollsInARow = 0;
            grabRetries = 0;
            boardGiveUpAt = 0;
            RunStatus.EndReroll();
            othersChecked.Clear();
            rerollGaveUp.Clear();
        }

        /// <summary>It already looked at the board of that class, and this one wasn't there</summary>
        public static bool WasNotOnBoard(uint missionId) => SchedulerMain.State != IceState.Idle && othersChecked.Any(x => x.MissionId == missionId);

        #region Waiting + stopping

        /// <summary>There's no standard missions to reroll for, so all that it can do is wait for one of the other ones to show up</summary>
        public static bool OnlySpecialsLeft(Dictionary<MissionKind, List<uint>> library)
            => StandardKinds.All(x => library[x].Count == 0) && library.Any(x => x.Value.Count > 0);

        // Checks again in a bit
        private static void Wait(string reason) => Wait(reason, ClosestWindow());

        internal static void Wait(string reason, RunStatus.Upcoming? next)
        {
            if (SchedulerMain.State != IceState.Waiting)
                IceLogging.Info($"Waiting: {reason}", "[Check Missions: Wait]");

            SchedulerMain.State = IceState.Waiting;
            P.TaskManager.Tasks.Clear();
            RunStatus.EndReroll();
            RunStatus.Set("Waiting for a mission to show up", reason, next: next);
        }

        /// <summary>The first weather/timed mission that's going to be up next, out of everything that it could go for</summary>
        private static RunStatus.Upcoming? ClosestWindow()
            => ClosestWindow(MissionLibrary.Where(x => SpecialKinds.Contains(x.Key)).SelectMany(x => x.Value).Concat(Task_OtherPlanets.CouldLeaveFor()));

        internal static RunStatus.Upcoming? ClosestWindow(IEnumerable<uint> missions)
        {
            var closest = missions
                .Select(x => (Info: CosmicInfo.Missions[x], Window: MissionData.GetWindow(CosmicInfo.Missions[x])))
                .Where(x => x.Window is { HasWindow: true, IsUp: false, Remaining: not null })
                .OrderBy(x => x.Window.Remaining)
                .FirstOrDefault();

            return closest.Info == null ? null
                : new(closest.Info.Name, MoonRegistery.GetDisplayName(closest.Info.MapInfo.TerritoryId), DateTime.UtcNow + closest.Window.Remaining!.Value);
        }

        public static void EnqueueWaitRecheck()
        {
            P.TaskManager.Enqueue(() => WaitForRecheck(), "Waiting for a mission to show up");
        }

        private static bool? WaitForRecheck()
        {
            if (!IceThrottler.Throttle("Recheck special missions", 15_000))
                return false;

            // Weather/critical only refresh while it's on the basic tab
            CosmicHandler.EnsureStandardMissionTab(Mission_Settings.SelectedJob);
            if (Task_Goals.Running)
                Task_Goals.LookAgain();
            else
                SchedulerMain.State = IceState.GrabMission;
            return true;
        }

        private static void StopRun(string message)
        {
            IceLogging.ChatInfo(message, "[I.C.E.]");
            if (C.PlaySoundAlert)
                _ = SoundPlayer.PlaySoundAsync();

            SchedulerMain.State = IceState.Idle;
            P.TaskManager.Tasks.Clear();
            RunStatus.Stopped(message);
        }

        private static void StopForQuest(string ability, string where, string quest)
        {
            var message = $"We are missing the ability to do {ability}... and we can't continue on without them. \nPlease go to {where} and complete the quest: {quest}";
            IceLogging.Info(message, "[Check Missions]");
            Svc.Chat.Print(new()
            {
                Message = message,
                Name = "I.C.E.",
                Type = Dalamud.Game.Text.XivChatType.Notice
            });
            SchedulerMain.DisablePlugin();
            RunStatus.Stopped(message);
        }

        #endregion

        #region Finding a mission

        /// <summary>Only finds the missions, doesn't do anything with them. The debug page uses this too</summary>
        public static bool? RefreshMissionLibrary()
        {
            string tag = "Task Check Mission: Refresh Mission Library";

            var territory = Player.Territory.RowId;
            var mode = Mission_Settings.Mode;

            // Different board, so whatever got counted on the last planet doesn't mean anything here
            if (territory != lastPlanet)
            {
                lastPlanet = territory;
                Reset();
            }

            IceLogging.Info("This is just general message to let me know WHAT planet you're on, and where you have things enabled\n" +
                "If you're not running things that requires these to be enabled, you can ignore this if you're reading this.\n" +
                string.Join("\n", MoonRegistery.All.Select(x => $"{x.DisplayName} [{x.TerritoryId}] = [{MoonRegistery.CountEnabledMissions(x.TerritoryId)}]")) + "\n" +
                $"Current TerritoryID: {territory}");

            foreach (var (missionId, mission) in CosmicInfo.Missions)
            {
                if (mission.MapInfo.TerritoryId == territory && !C.MissionConfig.ContainsKey(missionId))
                {
                    IceLogging.Error("We're missing a mission from the config, please report back so I can fix this.\n" +
                        $"MissionID: {missionId} | Job (First) {mission.Jobs.First()} | Rank: {mission.Rank}");
                }
            }

            // Already sorted by the job priority
            MissionLibrary = MissionOrder.BuildLibrary(mode, MissionPlayer.Real(Mission_Settings.SelectedJob));
            Task_OtherPlanets.LimitToTrip(MissionLibrary);

            IceLogging.Verbose($"Missions for {mode} on {Mission_Settings.SelectedJob}: {string.Join(", ", MissionLibrary.Select(x => $"[{x.Key}] = {x.Value.Count}"))}", tag);
            return true;
        }

        // Nothing in the library = nothing on this planet can run, so there's no point in looking at the board
        private static bool? CheckLibrary()
        {
            // Could've been grabbed by hand while we were waiting. Can't leave the planet during one, so that goes first
            if (CosmicHelper.CurrentLunarMission != 0)
            {
                SchedulerMain.State = IceState.Start;
                P.TaskManager.Tasks.Clear();
                return true;
            }

            if (MissionLibrary.Any(x => x.Value.Count > 0))
                return true;

            if (Task_OtherPlanets.IsAway)
            {
                Task_OtherPlanets.ReturnHome(Task_OtherPlanets.Allowed ? "Nothing left to do there, and no weather/time to stay for" : "Only Standard goes to other planets");
                return true;
            }

            if (Task_OtherPlanets.TryLeave(true))
                return true;

            if (Task_OtherPlanets.CouldLeaveLater())
            {
                Wait("There's nothing to run on this planet, but there is on the other ones once they're up");
                return true;
            }

            var noFishing = FishingHandler.Note(Mission_Settings.SelectedJob, Player.Territory.RowId);
            if (noFishing.Length > 0)
                noFishing = $" {noFishing}";

            StopRun((Mission_Settings.Mode == ModeSelect.RelicMode && C.XPRelicOnlyEnabled
                ? "\"Only selected missions\" is enabled for Relic Grind, but no selected missions match your current job. Please select missions for this job, switch jobs, or disable the option."
                : $"There's nothing to run on {MoonRegistery.GetDisplayName(Player.Territory.RowId)} as {ClassText()}, so I stopped. " +
                    "The My Missions page says why each of your missions can't run.") + noFishing);
            return true;
        }

        private static string ClassText()
            => CosmicHelper.GetJobName(Mission_Settings.SelectedJob) + (MissionOrder.DoesEverything ? " (or any of your other classes)" : "");

        /// <param name="always">Even if the board can be read without it</param>
        internal static bool? OpenMissionUi(bool always = false)
        {
            string tag = "[Task Check Mission: Open Mission UI]";

            if (GenericHelpers.TryGetAddonMaster<Talk>("Talk", out var talkUi) && talkUi.IsAddonReady)
            {
                if (IceThrottler.Throttle("Closing the talk"))
                {
                    IceLogging.Info("Talk ui was visible, clicking through", tag);
                    talkUi.Click();
                }
                return false;
            }

            // The board can be read without the window, except for Tool Mastery
            if (!always && CosmicHandler.CanQueryMissionsWithoutUi() && OnlySpecialsLeft(MissionLibrary) && MissionLibrary[MissionKind.Master].Count == 0)
                return true;

            return MissionUiIsOpen(tag);
        }

        // Opens it if it isn't
        internal static bool MissionUiIsOpen(string tag)
        {
            if (GenericHelpers.TryGetAddonMaster<AddonMaster.WKSMission>("WKSMission", out var missionUi) && missionUi.IsAddonReady)
                return true;

            if (GenericHelpers.TryGetAddonMaster<AddonMaster.WKSHud>("WKSHud", out var moonHud) && moonHud.IsAddonReady
                && IceThrottler.Throttle("Opening the mission ui"))
            {
                IceLogging.Info("Opening the moon mission selection hud", tag);
                moonHud.Mission();
            }
            return false;
        }

        /// <summary>
        /// The basic missions only show for the class that the window is on, so this gets it onto the right one and waits until they're loaded in. <br></br>
        /// Goes on without it after a few seconds, the provisionals + red alerts don't need it
        /// </summary>
        internal static bool BoardIsReady(string tag, uint job)
        {
            if (!CosmicHandler.CanQueryMissionsWithoutUi())
            {
                MissionUiIsOpen(tag);
                return false;
            }

            var basic = CosmicHandler.Basic_AvailableMissions();
            if (MissionOrder.BoardIsFor(job, basic))
            {
                boardGiveUpAt = 0;
                return true;
            }

            if (boardGiveUpAt == 0)
                boardGiveUpAt = Environment.TickCount64 + BoardTimeout;

            if (Environment.TickCount64 >= boardGiveUpAt)
            {
                IceLogging.Debug($"The basic missions for {CosmicHelper.GetJobName(job)} didn't show up, going on with what's there ({basic.Count})", tag);
                boardGiveUpAt = 0;
                return true;
            }

            if (IceThrottler.Throttle("Selecting proper tab", 500))
                CosmicHandler.EnsureStandardMissionTab(job);
            return false;
        }

        private static bool? CheckTabs()
        {
            foreach (var type in MissionOrder.CheckOrder())
            {
                if (type == MissionTypes.DroneSearch)
                {
                    if (!Task_OtherPlanets.IsAway && MissionOrder.DroneSearchRuns(Player.Territory.RowId))
                        P.TaskManager.Enqueue(() => Task_ArtifactSearch.RefreshMapInfo(), "Inserting Drone Task");
                    continue;
                }

                if (type == MissionTypes.Standard && MissionOrder.DoesEverything)
                {
                    foreach (var (job, wanted) in MissionOrder.StandardByClass(MissionLibrary, Mission_Settings.SelectedJob))
                    {
                        var left = wanted.Where(x => !othersChecked.Contains((job, x))).ToList();
                        if (left.Count > 0)
                            P.TaskManager.Enqueue(() => CheckMissions(left, type, job), $"Checking for missions: {type} ({CosmicHelper.GetJobName(job)})");
                    }
                    continue;
                }

                var missions = MissionOrder.InOrder(MissionLibrary, type);
                if (MissionOrder.GetsChecked(type, missions))
                    P.TaskManager.Enqueue(() => CheckMissions(missions, type, Mission_Settings.SelectedJob), $"Checking for missions: {type}");

                // Clears the queue if it's going, so nothing after this gets checked
                if (type == MissionTypes.Provisional)
                    P.TaskManager.Enqueue(() => { Task_OtherPlanets.TryLeave(); return true; }, "Checking for missions on other planets");
            }

            P.TaskManager.Enqueue(() => FindReroll(), "Find mission to reroll for");
            return true;
        }

        /// <param name="job">Whose board to look at. It doesn't swap to that class until there's something to grab</param>
        private static bool? CheckMissions(List<uint> missionList, MissionTypes type, uint job)
        {
            string tag = "[Check Missions: Queue]";

            // While it's rerolling this happens after every single one, so it stays on that
            if (RunStatus.IsRerolling)
                RunStatus.BackToReroll();
            else
                RunStatus.Set($"Checking the board for {BoardText(type, job)}");

            if (!BoardIsReady(tag, job))
                return false;

            var board = MissionBoard.Read();
            var mode = Mission_Settings.Mode;

            if (mode == ModeSelect.LevelMode && MissionOrder.MissingCollectablesQuest(missionList))
            {
                StopForQuest("collectables", "Foundation", "Inscrutable Tastes");
                return true;
            }

            // These two need the standard missions to know what's unlocked. If there's none then the list hasn't loaded in yet, so start over
            // (null = abort, and since the state doesn't change it goes right back into checking)
            if (mode is ModeSelect.LevelMode or ModeSelect.RelicMode && board.Basic.Count == 0)
                return null;

            // Nothing for this type = it just continues onto the next one
            if (MissionOrder.Pick(type, missionList, board, mode, MissionPlayer.Real(Mission_Settings.SelectedJob), x => IceLogging.Verbose(x, tag)) is { } pick)
                EnqueueGrab(pick.MissionId, job == Mission_Settings.SelectedJob ? pick.Reason : MissionOrder.OtherClassReason(pick.Reason, job));
            else if (job != Mission_Settings.SelectedJob)
                othersChecked.UnionWith(missionList.Select(x => (job, x)));

            return true;
        }

        private static string BoardText(MissionTypes type, uint job) => type switch
        {
            MissionTypes.Critical => "red alerts",
            MissionTypes.Provisional => "weather/timed/sequence missions",
            MissionTypes.ToolMastery => "Tool Mastery missions",
            _ => $"{CosmicHelper.GetJobName(job)} missions",
        };

        private static string LookingFor(List<uint> wanted)
        {
            if (Mission_Settings.Mode == ModeSelect.RelicMode)
                return "Looking for one that gives the tool xp you need";

            var names = string.Join(" or ", wanted.Take(2).Select(RunStatus.MissionName));
            return $"Looking for {names}{(wanted.Count > 2 ? $", or {wanted.Count - 2} more" : "")}";
        }

        private static bool? FindReroll()
        {
            string tag = "[Check Missions: Find Reroll]";

            if (OnlySpecialsLeft(MissionLibrary))
            {
                if (Task_OtherPlanets.WaitingToStart() is { } early)
                {
                    WaitForStart(early);
                    return true;
                }
                if (Task_OtherPlanets.IsAway && !Task_OtherPlanets.WorthStaying())
                {
                    Task_OtherPlanets.ReturnHome("Nothing else that you have there is up right now");
                    return true;
                }
                if (Task_OtherPlanets.TryLeave(true))
                    return true;

                NothingToGrab(true, "None of the missions are up right now, and there's no standard ones to reroll for");
                return true;
            }

            // Always the class that we started on, unless there's nothing on the list for it
            var classes = MissionOrder.StandardByClass(MissionLibrary, Mission_Settings.SelectedJob);
            if (classes.Any(x => !rerollGaveUp.Contains(x.Job)))
                classes.RemoveAll(x => rerollGaveUp.Contains(x.Job));
            else
                rerollGaveUp.Clear();
            var (job, wanted) = classes[0];

            if (!MissionUiIsOpen(tag) || !BoardIsReady(tag, job))
                return false;

            var basic = CosmicHandler.Basic_AvailableMissions();
            Rerolls.Update(basic);

            var picked = MissionOrder.PickReroll(MissionOrder.WithStandard(MissionLibrary, wanted), basic, Mission_Settings.Mode, MissionPlayer.Real(job), Rerolls);
            var gaveUp = Task_OtherPlanets.IsAway && awayRerolls >= MaxAwayRerolls;

            // The ranks for this class aren't unlocked (or it took too long on a trip), but there's still another class to try
            if (classes.Count > 1 && (gaveUp || (picked == null && MissionOrder.BoardIsFor(job, basic))))
            {
                IceLogging.Info($"Not rerolling for {CosmicHelper.GetJobName(job)} until after the next mission, {(gaveUp ? $"already did {awayRerolls} of them" : "none of the ranks that we need are on the board")}", tag);
                rerollGaveUp.Add(job);
                awayRerolls = 0;
                return false;
            }

            // Don't head back if the one that we came here for is about to start
            if ((picked == null || gaveUp) && Task_OtherPlanets.WaitingToStart() is { } goal)
            {
                WaitForStart(goal);
                return true;
            }
            if (gaveUp)
            {
                IceLogging.Info($"Rerolled {awayRerolls} times and none of the missions that are left showed up, so not staying here for them", tag);
                Task_OtherPlanets.ReturnHome($"Rerolled {awayRerolls} times, and the missions that are left didn't show up");
                return true;
            }
            if (picked is not { } reroll)
            {
                NothingToGrab(MissionLibrary.Any(x => !StandardKinds.Contains(x.Key) && x.Value.Count > 0) || Task_OtherPlanets.CouldLeaveLater(),
                    "None of the ranks that we need are on the board", MissionOrder.IgnoredDualClass(basic, MissionPlayer.Real(job)));
                return true;
            }

            IceLogging.Debug($"Rerolling [{reroll.MissionId}] ({reroll.Rank})", tag);
            emptyChecks = 0;
            awayRerolls++;
            Rerolls.LastRank = reroll.Rank;
            rerollsInARow++;
            RunStatus.Reroll($"Rerolling for {CosmicHelper.GetJobName(job)} ({rerollsInARow} in a row)", LookingFor(wanted), ClosestWindow());
            P.TaskManager.EnqueueMulti
                (
                    new(() => Mission_ChangeJob(reroll.MissionId), "Changing to correct job for reroll"),
                    new(() => GrabMission(reroll.MissionId, true), "Grabbing mission to reroll")
                );
            return true;
        }

        // We got here before the weather/time did, so might as well already be standing at the right spot
        private static void WaitForStart(uint missionId)
        {
            Wait($"[{missionId}] is about to start");
            RunStatus.Set($"Waiting for {RunStatus.MissionName(missionId)} to start", "Got here early for it", missionId, ClosestWindow([missionId]));
            if (!Task_OtherPlanets.ShouldMoveEarly(missionId))
                return;

            P.TaskManager.EnqueueMulti
                (
                    new(() => Mission_ChangeJob(missionId), "Changing to correct job before it starts"),
                    new(() => MoveToMission(missionId), "Moving to the mission before it starts")
                );
        }

        /// <param name="canWait">There's something that could still show up by itself</param>
        private static void NothingToGrab(bool canWait, string reason, string ignored = "")
        {
            if (ignored.Length > 0)
                reason += $". {ignored}";

            emptyChecks++;

            // The next part of a sequence can take a moment to show up, so it gets more than one chance
            if (emptyChecks >= MaxEmptyChecks)
            {
                if (Task_OtherPlanets.IsAway)
                {
                    emptyChecks = 0;
                    Task_OtherPlanets.ReturnHome("What's left isn't on the board");
                    return;
                }

                if (Task_OtherPlanets.TryLeave(true))
                {
                    emptyChecks = 0;
                    return;
                }

                if (!canWait)
                {
                    emptyChecks = 0;
                    StopRun($"None of the ranks that you're going for are available as {ClassText()} on " +
                        $"{MoonRegistery.GetDisplayName(Player.Territory.RowId)}, so I stopped. You might need to unlock them first by doing lower ranks.{(ignored.Length > 0 ? $" {ignored}." : "")}");
                    return;
                }
            }

            Wait(reason);
        }

        #endregion

        #region Grabbing it

        internal static void EnqueueGrab(uint missionId, string reason)
        {
            string tag = "Grab Mission";

            P.TaskManager.Tasks.Clear();
            emptyChecks = 0;
            awayRerolls = 0;
            rerollsInARow = 0;
            RunStatus.EndReroll();

            var mission = CosmicInfo.Missions[missionId];
            Mission_Settings.LastPick = new(missionId, reason, DateTime.Now);
            IceLogging.Info($"Why [{missionId}] was picked: {reason}\n" +
                $"[Selected Job] = {Mission_Settings.SelectedJob} | [Mission Job] = {string.Join(", ", mission.Jobs)}\n" +
                $"Red Alert: {mission.IsCritical} | Provisional: {mission.IsProvisional}", tag);

            if (mission.Attributes.HasFlag(MissionAttributes.Collectables) && !QuestCheck.CollectablesUnlocked())
            {
                StopForQuest("collectables", "Foundation", "Inscrutable Tastes");
                return;
            }
            if (mission.Attributes.HasFlag(MissionAttributes.ReducedItems) && !QuestCheck.ReductionUnlocked())
            {
                StopForQuest("Reducables", "Mor Dhona", "No longer a collectable");
                return;
            }

            // Extract materia between missions if spiritbond is ready and next mission is not EX+
            if (C.SelfSpiritbondGather && mission.Rank < 6 && Task_Spiritbond.IsSpiritbondReadyAny())
                P.TaskManager.Enqueue(() => Task_Spiritbond.ExtractMateria(), "Extracting materia before next mission");

            P.TaskManager.EnqueueMulti
                (
                    new(() => MoveToMission(missionId), "Checking to see if we need to move to mission"),
                    new(() => Mission_ChangeJob(missionId), "Changing to correct job for mission"),
                    new(() => GrabMission(missionId), "Grabbing mission to initate")
                );
        }

        // Rerolls + waiting already have their own
        private static void SetMissionStatus(string doing, uint missionId)
        {
            if (!RunStatus.IsRerolling && SchedulerMain.State != IceState.Waiting)
                RunStatus.Set($"{doing} {RunStatus.MissionName(missionId)}", RunStatus.WhyPicked(missionId), missionId);
        }

        internal static bool? Mission_ChangeJob(uint missionId)
        {
            var jobId = CosmicInfo.Missions[missionId].Jobs.First();
            if ((uint)Player.Job == jobId)
                return true;

            SetMissionStatus($"Swapping to {CosmicHelper.GetJobName(jobId)} for", missionId);
            if (IceThrottler.Throttle("Swapping to job for mission"))
            {
                GearsetHandler.TaskClassChange((Job)jobId);
                IceLogging.Debug($"Swapping to job: {jobId}");
            }
            return false;
        }

        // The travel task puts itself in front of the queue, so the rest of it waits until we're there
        private static bool? MoveToMission(uint missionId)
        {
            string tag = "[Check Missions: Movement Check]";
            var mission = CosmicInfo.Missions[missionId];

            IceLogging.Info($"[MoveCheck] id={missionId} attrs=[{mission.Attributes}] gather={mission.IsGatherMission} fish={mission.IsFishMission} unsupported={UnsupportedMissions.Ids.Contains(missionId)} mapPos=({mission.MapInfo.MapPosition.X},{mission.MapInfo.MapPosition.Y})", tag);

            if (UnsupportedMissions.Ids.Contains(missionId))
            {
                IceLogging.Info("Mission is currently in manual mode, or not supported. So not going to pathfind to it.", tag);
                return true;
            }
            if (!Movement.Installed)
            {
                IceLogging.Error("HEY. YOU DIDN'T READ THE HELP ME PAGE. AND NOW YOU'RE MISSING MAPPINGTHEREALM (OR NAVMESH). So... yeah... if things break this is why");
                return true;
            }

            if (mission.IsGatherMission)
                MoveToGather(missionId, mission);
            else if (mission.IsFishMission)
                MoveToFish(missionId, mission);
            else if (C.PersonalReturnSpot && !mission.IsCritical && C.CrafterLocations.TryGetValue(Player.Territory.RowId, out var spot))
                Task_Travel.To(spot);

            if (Task_Travel.Status == TravelStatus.Traveling)
                SetMissionStatus("Moving to the spot for", missionId);
            return true;
        }

        private static void MoveToGather(uint missionId, CosmicInfo.MissionEntry mission)
        {
            var route = GatheringRouteLoader.GetRoute(mission.MapInfo.GatherKey);
            if (route == null || route.Nodes.Count == 0)
            {
                IceLogging.Error($"Hey, so [{missionId}] is actually missing the route for it. So going to just actually add it to the unsupported mission list");
                UnsupportedMissions.Ids.Add(missionId);
                return;
            }

            if (!route.Nodes.Any(x => Player.DistanceTo(x.Position) < 5))
                Task_Travel.To(GatherFan.RandomPosition(route.Nodes[0]));
        }

        private static void MoveToFish(uint missionId, CosmicInfo.MissionEntry mission)
        {
            var location = mission.MapInfo.MapPosition;
            var territory = mission.MapInfo.TerritoryId;
            if (!GatheringUtil.MoonFishingLocations.TryGetValue(territory, out var zoneFishing)
                || !zoneFishing.TryGetValue(location, out var fishingHoles)
                || fishingHoles.Count == 0)
            {
                IceLogging.Error("We've seemed to have ran into a problem with the fishing hole... either it's missing spots, or it doesn't exist. Please report back to me on this with logs leading up to this\n" +
                    $"Mission ID: {missionId} | Map Position: {location} | Moon Territory: {territory}\n" +
                    $"Adding to the unsupported list so it's marked on your side for now");
                UnsupportedMissions.Ids.Add(missionId);
                return;
            }

            // Your own spot goes before the built in ones
            if (C.Personal_FishLocation.FirstOrDefault(x => x.MapCoords == location)?.WorldPosition is { } personalSpot)
            {
                if (Player.DistanceTo(personalSpot) >= 3)
                    Task_Travel.To(personalSpot);
                return;
            }

            if (!fishingHoles.Any(x => Player.DistanceTo(x.FishingSpot) < 3))
                Task_Travel.To(fishingHoles[Random.Shared.Next(fishingHoles.Count)].FishingSpot);
        }

        internal static bool? GrabMission(uint missionId, bool reroll = false)
        {
            string tag = "[Check Missions: Grab Mission]";

            if (CosmicHelper.CurrentLunarMission != 0)
            {
                grabRetries = 0;
                if (!reroll)
                {
                    Task_OtherPlanets.MissionDone(CosmicHelper.CurrentLunarMission, true);
                    Task_Goals.GotMission();
                    othersChecked.Clear();
                    rerollGaveUp.Clear();
                }
                Mission_Settings.ResetNodeCounter();
                Task_AbandonMission.ForceAbandon = reroll;
                SchedulerMain.State = reroll ? IceState.AbandonMission : IceState.ExecutingMission;
                P.TaskManager.Tasks.Clear();
                IceLogging.Debug($"State upon exiting: {SchedulerMain.State}");
                return true;
            }

            SetMissionStatus("Grabbing", missionId);
            if (!MissionUiIsOpen(tag))
                return false;

            var available = CosmicHandler.All_AvailableMissions();
            if (available.Contains(missionId))
            {
                if (IceThrottler.Throttle("Selecting Mission", 1000))
                    InitiateMission(missionId);
                return false;
            }

            if (!IceThrottler.Throttle("Reporting Current Missions"))
                return false;

            IceLogging.Verbose($"We couldn't find [{missionId}]? These are the ones that are there: {string.Join(", ", available)}", tag);

            // Could be on the tab of a different class, and the ones with two classes can be on either
            var jobs = CosmicInfo.Missions[missionId].Jobs;
            if (jobs.Count > 1 || !jobs.Contains(Mission_Settings.SelectedJob))
                SelectJobTab(jobs[grabRetries % jobs.Count]);

            if (++grabRetries >= 4)
            {
                IceLogging.Verbose($"Mission could no longer be found: {missionId}, retrying the process", tag);
                grabRetries = 0;
                // Otherwise it'd find the same one again, and keep going back and forth
                if (!jobs.Contains(Mission_Settings.SelectedJob))
                    othersChecked.UnionWith(jobs.Select(x => (x, missionId)));
                if (!reroll)
                    Task_Goals.GrabFailed(missionId);
                P.TaskManager.Tasks.Clear();
                return true;
            }
            return false;
        }

        private static unsafe void InitiateMission(uint missionId)
        {
            var WKSInstance = WKSManager.Instance();
            if (WKSInstance != null)
                WKSInstance->MissionModule->InitiateMission((ushort)missionId);
        }

        private static unsafe void SelectJobTab(uint job)
        {
            var agent = AgentWKSMission.Instance();
            if (agent != null)
                AgentWKSMissionEx.SetSelectedJobTab(agent, (byte)job);
            else
                IceLogging.Error("AgentWKSMission has returned null. CS code might need an update...", "Task: Check Mission | Open Job Tab");
        }

        #endregion
    }
}
