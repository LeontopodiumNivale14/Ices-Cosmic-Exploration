using ICE.Ui.MainUi.MissionPages;
using ICE.Utilities.Cosmic_Helper;
using ICE.Utility_Ex;
using System.Collections.Generic;
using static ICE.Scheduler.Tasks.Task_CheckMissions;

namespace ICE.Scheduler.Tasks
{
    /// <summary>
    /// Goes to the other planets for the weather/timed/sequence missions that you've added, and comes back once they're done. <br></br>
    /// While it's away it keeps doing your weather/timed/sequence missions on that planet for as long as the weather/time is up, or all of your missions there if that's turned on. Which one to go for is picked in MissionOrder, the traveling is Task_Travel
    /// </summary>
    internal static class Task_OtherPlanets
    {
        private const string tag = "Task: Other Planets";

        /// <param name="Spot">Where we were standing, so a crafter ends up back in the same place</param>
        /// <param name="Missions">What it can do over there</param>
        private sealed record Trip(uint Home, Vector3? Spot, uint Planet, HashSet<uint> Missions)
        {
            public uint MovedFor { get; set; }

            /// <summary>What already got done on this trip at least once</summary>
            public HashSet<uint> Done { get; } = new();

            /// <summary>How many times in a row it had to abandon it</summary>
            public Dictionary<uint, int> Failed { get; } = new();
            public uint JustFailed { get; set; }
        }

        private const int MaxFails = 3; // in a row

        private static Trip? trip;

        // Every mission only gets one trip while it's up (and a sequence gets one per run). Otherwise it'd keep going back for ones that aren't there
        private static readonly Dictionary<uint, DateTime> skipUntil = new();

        // All of this is about the current run. It gets reset once you hit start, so while it's stopped none of it counts (the ui asks for it then too)
        private static bool Running => SchedulerMain.State != IceState.Idle;

        public static bool IsAway => trip != null && Running;

        /// <summary>The planet that it's going back to after this trip, null if it's not on one</summary>
        public static uint? Home => IsAway ? trip?.Home : null;

        // Everything but Standard is for the planet you're on, so those stay put
        public static bool Allowed => MissionOrder.DoesEverything;

        public static void Reset()
        {
            trip = null;
            skipUntil.Clear();
        }

        /// <summary>The mission that it'd leave for right now. Null = nothing, or it's not allowed to</summary>
        public static MissionOrder.AwayPick? FindNext(MissionPlayer player)
            => Allowed && !IsAway ? MissionOrder.PickElsewhere(ModeSelect.Standard, player, CanGoTo, IsSkipped, LeaveEarly) : null;

        /// <summary>Same thing, but for the normal missions. Only check this when there's nothing left to do here</summary>
        public static MissionOrder.AwayPick? FindNextPlanet(MissionPlayer player)
            => Allowed && !IsAway && C.OtherPlanet_DoEverything ? MissionOrder.PickPlanet(ModeSelect.Standard, player, CanGoTo, IsSkipped) : null;

        /// <summary>There's something on another planet that isn't up yet, but could be later</summary>
        public static bool CouldLeaveLater(MissionPlayer player)
            => Allowed && !IsAway && MissionOrder.AnyElsewhere(ModeSelect.Standard, player, CanGoTo, x => Running && skipUntil.GetValueOrDefault(x) == DateTime.MaxValue);

        /// <summary>The weather/timed/sequence missions on the other planets that it could still leave for in this run</summary>
        public static List<uint> CouldLeaveFor()
        {
            if (!Allowed || IsAway)
                return [];

            var elsewhere = MissionOrder.LibraryElsewhere(ModeSelect.Standard, MissionPlayer.Real(Mission_Settings.SelectedJob), CanGoTo);
            return MissionOrder.WorthATrip(elsewhere).Where(x => skipUntil.GetValueOrDefault(x) != DateTime.MaxValue).ToList();
        }

        public static bool CouldLeaveLater() => CouldLeaveLater(MissionPlayer.Real(Mission_Settings.SelectedJob));

        /// <summary>Needs MappingTheRealm, and false for the rest of the run if we couldn't get there</summary>
        public static bool CanGoTo(uint planet)
            => Running ? Task_Travel.CanTravelToPlanet(planet) : MoonRegistery.IsKnownCosmicTerritory(planet) && Movement.CanChangeZones;

        /// <summary>It already had its trip, so it's not going for this one again (or not until the next time that it's up)</summary>
        public static bool IsSkipped(uint missionId) => Running && skipUntil.TryGetValue(missionId, out var until) && DateTime.UtcNow < until;

        private static TimeSpan LeaveEarly => TimeSpan.FromMinutes(C.OtherPlanet_LeaveEarly);

        // Only the weather/time can keep it there for longer. Everything else is always up, so it'd never go home
        private static bool KeepsRepeating(Trip on) => on.Missions.Any(x => IsUpSoon(x, true));

        // It could've been taken off the list since we left (that's also what happens once it's gold, if you have that on), or the fishing plugin got turned off
        private static bool StillWanted(uint missionId)
            => MissionData.IsAdded(missionId) && FishingHandler.Problem(missionId, CosmicInfo.Missions[missionId]) == null;

        /// <param name="orAlreadyUp">False = only the ones that still have to start</param>
        private static bool IsUpSoon(uint missionId, bool orAlreadyUp)
        {
            var mission = CosmicInfo.Missions[missionId];
            return mission.IsProvisional && StillWanted(missionId)
                && MissionData.GetWindow(mission) is { HasWindow: true } window
                && (window.IsUp ? orAlreadyUp : window.Remaining <= LeaveEarly);
        }

        /// <summary>What it can still do over there. Once there's nothing left to stay for, it's only the ones that it didn't do yet</summary>
        private static HashSet<uint> Left(Trip on)
        {
            // You swapped to a different mode in the middle of it, and those don't do trips
            if (!Allowed)
                return [];

            var repeating = KeepsRepeating(on);
            return on.Missions.Where(x => StillWanted(x) && (repeating || !on.Done.Contains(x))).ToHashSet();
        }

        /// <summary>It did this one already on the trip that it's on right now</summary>
        public static bool WasDone(uint missionId) => IsAway && trip!.Done.Contains(missionId);

        /// <summary>While we're away, everything that we didn't come here for gets taken out</summary>
        public static void LimitToTrip(Dictionary<MissionKind, List<uint>> library)
        {
            if (trip == null)
                return;

            var left = Left(trip);
            foreach (var missions in library.Values)
                missions.RemoveAll(x => !left.Contains(x));
        }

        /// <summary>
        /// Grabbed, turned in, or abandoned, so it had its turn. It can still get repeated while there's something to stay for. Grabbing counts since the manual ones never get to the turnin
        /// </summary>
        public static void MissionDone(uint missionId, bool grabbed = false)
        {
            if (trip == null || !trip.Missions.Contains(missionId))
                return;

            trip.Done.Add(missionId);
            // Made it to the end this time, so the ones before it don't count anymore
            if (!grabbed && trip.JustFailed != missionId)
                trip.Failed.Remove(missionId);
            if (!grabbed)
                trip.JustFailed = 0;
        }

        /// <summary>It had to abandon it. If that keeps happening, then it's not going for that one again on this trip</summary>
        public static void MissionFailed(uint missionId)
        {
            if (trip == null || !trip.Missions.Contains(missionId))
                return;

            trip.JustFailed = missionId;
            var fails = trip.Failed[missionId] = trip.Failed.GetValueOrDefault(missionId) + 1;
            if (fails < MaxFails)
                return;

            IceLogging.Info($"Had to abandon [{missionId}] {fails} times in a row, so not repeating that one anymore", tag);
            trip.Done.Add(missionId);
            trip.Missions.Remove(missionId);
            SkipWhileUp(missionId);
        }

        // If it's still up once we're back home, then it'd leave for it again
        private static void SkipWhileUp(uint missionId)
        {
            var mission = CosmicInfo.Missions[missionId];
            var window = MissionData.GetWindow(mission);
            if (window is { HasWindow: true, IsUp: true })
                skipUntil[missionId] = MissionOrder.WindowEnd(mission, window);
        }

        /// <summary>Clears the queue and heads out if there's something up on another planet</summary>
        /// <returns>True if we're leaving</returns>
        /// <param name="nothingHere">There's nothing left to do on this planet, so it can leave for the normal missions too</param>
        public static bool TryLeave(bool nothingHere = false)
        {
            var player = MissionPlayer.Real(Mission_Settings.SelectedJob);
            if ((FindNext(player) ?? (nothingHere ? FindNextPlanet(player) : null)) is not { } pick)
                return false;

            var planet = CosmicInfo.Missions[pick.MissionId].MapInfo.TerritoryId;
            var crafting = CosmicHelper.CrafterJobList.Contains((uint)Player.Job);
            trip = new(Player.Territory.RowId, crafting ? Player.Position : null, planet, [.. pick.Missions]);
            foreach (var missionId in pick.Missions)
                skipUntil[missionId] = pick.Until;
            AddTheRest(trip, player);

            IceLogging.ChatInfo($"Going to {MoonRegistery.GetDisplayName(planet)} for \"{CosmicInfo.Missions[pick.MissionId].Name}\"", "[I.C.E.]");
            IceLogging.Info($"Leaving for [{string.Join(", ", pick.Missions)}]: {pick.Reason}", tag);
            GoTo(planet, OnArrival);
            RunStatus.Set($"Traveling to {MoonRegistery.GetDisplayName(planet)}", $"Going for {RunStatus.MissionName(pick.MissionId)}. {pick.Reason}", pick.MissionId);
            return true;
        }

        // Everything else that you have over there. The ones that are always up are only for this trip, otherwise they'd get done again on the next one
        private static void AddTheRest(Trip to, MissionPlayer player)
        {
            var library = MissionOrder.BuildLibrary(ModeSelect.Standard, player with { Territory = to.Planet });
            foreach (var missionId in library.Values.SelectMany(x => x))
            {
                var mission = CosmicInfo.Missions[missionId];

                // Always brings all of the weather/timed/sequence ones, so it doesn't go home and right back for the next one
                if (to.Missions.Contains(missionId) || (!C.OtherPlanet_DoEverything && !mission.IsProvisional))
                    continue;

                if (IsSkipped(missionId))
                {
                    // Had its turn on an earlier trip. It can still fill the time, but it's not a reason to stay
                    if (skipUntil[missionId] == DateTime.MaxValue)
                    {
                        to.Missions.Add(missionId);
                        to.Done.Add(missionId);
                    }
                    continue;
                }

                to.Missions.Add(missionId);
                if (!mission.IsCritical && !MissionData.GetWindow(mission).HasWindow)
                    skipUntil[missionId] = DateTime.MaxValue;
                else
                    SkipWhileUp(missionId);
            }
        }

        /// <summary>
        /// If we left early, then this is the mission that we're still waiting on. Null = we're not waiting on the weather/time
        /// </summary>
        public static uint? WaitingToStart()
        {
            if (trip == null)
                return null;

            // There can be another one right after, so it's whichever is first
            return Left(trip).Where(x => IsUpSoon(x, false))
                .OrderBy(x => MissionData.GetWindow(CosmicInfo.Missions[x]).Remaining)
                .Select(x => (uint?)x)
                .FirstOrDefault();
        }

        /// <summary>True the first time that you call it for a mission, so it only walks over there once</summary>
        public static bool ShouldMoveEarly(uint missionId)
        {
            if (trip == null || trip.MovedFor == missionId)
                return false;

            trip.MovedFor = missionId;
            return true;
        }

        /// <summary>
        /// If any of what's left could still show up in the next bit. Red alerts and the ones that aren't up don't count,
        /// they only get done if they happen to be up while we're here
        /// </summary>
        public static bool WorthStaying() => trip != null && Left(trip)
            .Select(x => CosmicInfo.Missions[x])
            .Any(x => !x.IsCritical && MissionData.GetWindow(x) is not { HasWindow: true, IsUp: false });

        /// <summary>Clears the queue and goes back to the planet that we left from</summary>
        /// <param name="why">For the status line</param>
        public static void ReturnHome(string why)
        {
            if (trip == null)
                return;

            IceLogging.Info($"Done here, heading back to {MoonRegistery.GetDisplayName(trip.Home)}", tag);
            // Whatever is still up had its chance, so don't go right back for it
            foreach (var missionId in trip.Missions)
                SkipWhileUp(missionId);

            GoTo(trip.Home, OnReturn);
            RunStatus.Set($"Heading back to {MoonRegistery.GetDisplayName(trip.Home)}", why);
        }

        internal static void GoTo(uint planet, Action after)
        {
            // Also so it doesn't sit in Waiting and check for missions in the middle of it
            SchedulerMain.State = IceState.GrabMission;
            P.TaskManager.Tasks.Clear();
            RunStatus.EndReroll();
            P.TaskManager.Enqueue(() => CloseMissionUi(), "Closing the mission window before we leave");
            P.TaskManager.Enqueue(() => Task_Travel.ToPlanet(planet), $"Going to {MoonRegistery.GetDisplayName(planet)}");
            P.TaskManager.Enqueue(after, "Checking if we made it");
        }

        private static bool CloseMissionUi()
        {
            if (!GenericHelpers.TryGetAddonMaster<AddonMaster.WKSMission>("WKSMission", out var missionUi) || !missionUi.IsAddonReady)
                return true;

            if (IceThrottler.Throttle("Close mission window"))
                GenericHandlers.FireCallback("WKSMission", true, -1);
            return false;
        }

        private static void OnArrival()
        {
            SchedulerMain.State = IceState.Start;
            if (trip == null || Player.Territory.RowId == trip.Planet)
                return;

            IceLogging.ChatInfo($"I couldn't get to {MoonRegistery.GetDisplayName(trip.Planet)}, so I'm skipping the missions there for the rest of this run.", "[I.C.E.]");

            // Ended up somewhere in between, so with nothing left to do it heads back
            if (Player.Territory.RowId != trip.Home)
                trip.Missions.Clear();
            else
                trip = null;
        }

        private static void OnReturn()
        {
            SchedulerMain.State = IceState.Start;
            if (trip is not { } finished)
                return;

            trip = null;
            if (Player.Territory.RowId != finished.Home)
                IceLogging.ChatInfo($"I couldn't get back to {MoonRegistery.GetDisplayName(finished.Home)}, so I'm carrying on from here.", "[I.C.E.]");
            else if (finished.Spot is { } spot)
            {
                Task_Travel.To(spot);
                RunStatus.Set("Going back to your crafting spot", "That's where you were before the trip");
            }
        }
    }
}
