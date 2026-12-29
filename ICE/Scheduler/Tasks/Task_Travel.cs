using ChillCore.Automation;
using ICE.Utilities.Cosmic_Helper;
using ICE.Utilities.GatheringHelper;
using ICE.Utility_Ex;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace ICE.Scheduler.Tasks
{
    public enum TravelStatus
    {
        None,
        Traveling,
        Arrived,
        Failed,
    }

    /// <summary>
    /// Gets you places, on this planet or to another one. <br></br>
    /// A trip runs on its own queue (P.NavTask), and the main one (P.TaskManager) waits at the front until it's over. Only one trip at a time, starting a new one replaces the old one
    /// </summary>
    internal static class Task_Travel
    {
        private const string tag = "Task: Travel";
        private const int MaxPlanetTries = 3;

        private static TravelStatus status = TravelStatus.None;
        private static uint planetTarget; // 0 when the trip stays on this planet
        private static long interactAt;

        // Planets we couldn't get to this run, so nothing keeps trying them
        private static readonly HashSet<uint> gaveUpOn = [];

        /// <summary>How the last trip went, or that it's still going</summary>
        public static TravelStatus Status
        {
            get
            {
                // The queue drops everything when a step times out or errors
                if (status == TravelStatus.Traveling && !P.NavTask.IsBusy)
                    status = TravelStatus.Failed;

                return status;
            }
        }

        /// <summary>True while WE are the ones going to another planet, so loading screens and other zones are expected</summary>
        public static bool ChangingPlanet => planetTarget != 0 && Status == TravelStatus.Traveling;

        /// <summary>True when it's worth trying to go to this planet. Needs MappingTheRealm, and false for the rest of the run once a trip there failed</summary>
        public static bool CanTravelToPlanet(uint territoryId)
            => MoonRegistery.IsKnownCosmicTerritory(territoryId) && Movement.CanChangeZones && !gaveUpOn.Contains(territoryId);

        #region Starting a trip

        /// <summary>
        /// Goes to a spot on this planet. MappingTheRealm picks the best way there, vnavmesh just walks. <br></br>
        /// If it doesn't work out the main queue gets cleared, so the current state starts over
        /// </summary>
        public static void To(Vector3 destination, bool waitForBusy = true, float distance = 2.0f)
            => StartLocalTrip(new(destination, waitForBusy, distance, 0));

        /// <summary>Same as <see cref="To"/>, but the red alert npc is an option too</summary>
        public static void ToRedAlert(uint missionId, Vector3 destination, bool waitForBusy = true, float distance = 2.0f)
            => StartLocalTrip(new(destination, waitForBusy, distance, missionId));

        /// <summary>
        /// Goes to another planet, and is done once you're standing on it. Check <see cref="CanTravelToPlanet"/> first. <br></br>
        /// The main queue continues either way, so check <see cref="Status"/> (or the zone you're in) after
        /// </summary>
        public static void ToPlanet(uint territoryId)
        {
            if (Player.Territory.RowId == territoryId)
            {
                Stop();
                status = TravelStatus.Arrived;
                return;
            }

            string? problem = !CanTravelToPlanet(territoryId) ? "it needs MappingTheRealm, or we already failed to get there this run"
                : CosmicHelper.CurrentLunarMission != 0 ? "we're in the middle of a mission"
                : null;
            if (problem != null)
            {
                IceLogging.Warning($"Not going to {MoonRegistery.GetDisplayName(territoryId)}, {problem}", tag);
                Stop();
                status = TravelStatus.Failed;
                return;
            }

            var trip = new PlanetTrip(territoryId);
            StartTrip(territoryId, new TaskManagerTask(() => GoToPlanet(trip), $"Going to {MoonRegistery.GetDisplayName(territoryId)}", new(timeLimitMS: 10 * 60 * 1000)));
        }

        /// <summary>Drops the trip and stops moving</summary>
        public static void Stop()
        {
            P.NavTask.Abort();
            Movement.Stop();
            planetTarget = 0;
            status = TravelStatus.None;
        }

        /// <summary>Gives the planets that we gave up on another chance</summary>
        public static void ResetFailedPlanets() => gaveUpOn.Clear();

        private static void StartLocalTrip(LocalTrip trip)
        {
            if (!Movement.Installed)
            {
                IceLogging.Verbose("Neither MappingTheRealm or navmesh was installed, so we're not even going to attempt to move", tag);
                Stop();
                status = TravelStatus.Failed;
                return;
            }

            if (C.UseRedAlertNpc && TryGetRedAlert(trip.RedAlertMission, out var npc, out var site))
            {
                var check = new RedAlertCheck(trip, npc, site);
                StartTrip(0, new TaskManagerTask(check.Step, "Checking if the red alert npc is shorter"));
                return;
            }

            StartTrip(0, TravelStep(trip));
        }

        private static void StartTrip(uint planet, TaskManagerTask firstStep)
        {
            Stop();
            planetTarget = planet;
            interactAt = 0;
            status = TravelStatus.Traveling;

            P.NavTask.EnqueueTask(firstStep);
            P.NavTask.Enqueue(() => { status = TravelStatus.Arrived; }, "We're there");

            // The steps have their own time limits, this one only has to outlast them
            P.TaskManager.Insert(WaitForTrip, "Waiting for the travel task", new(timeLimitMS: 3 * 60 * 60 * 1000));
        }

        private static bool? WaitForTrip()
        {
            switch (Status)
            {
                case TravelStatus.Traveling:
                    return false;

                case TravelStatus.Failed:
                    IceLogging.Warning("The trip didn't work out", tag);
                    Movement.Stop();

                    // Whatever is queued up after this counts on us being there, so drop it
                    if (planetTarget == 0)
                        return null;

                    // Another planet is up to whoever asked for it. Not trying that one again, or we could keep at it forever
                    gaveUpOn.Add(planetTarget);
                    return true;

                default:
                    return true;
            }
        }

        #endregion

        #region Another planet

        private sealed class PlanetTrip(uint territoryId)
        {
            public uint TerritoryId { get; } = territoryId;
            public bool Started { get; set; }
            public int Tries { get; set; }
            public long RetryAt { get; set; }
        }

        private static bool? GoToPlanet(PlanetTrip trip)
        {
            if (!Player.Available || !PlayerHelper.IsScreenReady())
                return false;

            var name = MoonRegistery.GetDisplayName(trip.TerritoryId);

            if (Player.Territory.RowId == trip.TerritoryId)
            {
                if (!Player.Interactable)
                    return false;

                IceLogging.Info($"We've arrived on {name}", tag);
                Movement.Stop();
                return true;
            }

            if (Movement.HasRoute)
                return false;

            // The route is over and we're not there, so that's a failed try even if it says it's done
            if (trip.Started)
            {
                trip.Started = false;
                trip.Tries++;
                trip.RetryAt = Environment.TickCount64 + 3000;
                IceLogging.Warning($"Didn't make it to {name} (try {trip.Tries} of {MaxPlanetTries})", tag);
            }

            if (trip.Tries >= MaxPlanetTries || !Movement.CanChangeZones)
            {
                IceLogging.Error($"MappingTheRealm couldn't get us to {name}, not trying that one again this run", tag);
                return null;
            }

            if (Environment.TickCount64 < trip.RetryAt || Player.IsBusy)
                return false;

            trip.Started = Movement.StartToZone(trip.TerritoryId);
            return false;
        }

        #endregion

        #region This planet

        private sealed record LocalTrip(Vector3 Destination, bool WaitForBusy, float Distance, uint RedAlertMission);

        private static TaskManagerTask TravelStep(LocalTrip trip)
            => new(() => Task_NavmeshMove.Task_NavTo(trip.Destination, trip.WaitForBusy, trip.Distance, travel: true), "Traveling to our destination");

        /// <summary>The red alert npc is the only one MappingTheRealm doesn't get to pick, so see if that one is shorter</summary>
        private sealed class RedAlertCheck(LocalTrip trip, NpcData.NPCInfo npc, GatheringUtil.MapInfo site)
        {
            private Task<bool>? comparing;

            public bool Step()
            {
                if (comparing == null)
                {
                    if (!Movement.IsReady())
                    {
                        Utils.VnavBuildInfo();
                        return false;
                    }

                    var start = Player.Position;
                    comparing = Task.Run(() => NpcIsShorter(start));
                    return false;
                }

                if (!comparing.IsCompleted)
                    return false;

                if (comparing.IsFaulted)
                    IceLogging.Error($"Comparing the routes failed, so not using the npc: {comparing.Exception?.GetBaseException()}", tag);

                bool useNpc = comparing.IsCompletedSuccessfully && comparing.Result;
                IceLogging.Debug(useNpc ? "Going through the red alert npc" : "Going there without the red alert npc", tag);

                if (useNpc)
                    P.NavTask.InsertMulti
                    (
                        new(() => Task_NavmeshMove.Task_NavTo(npc.Location_Circle, travel: true), "Traveling to the red alert npc"),
                        new(() => TakeRedAlertNpc(npc, site), "Taking the red alert npc"),
                        TravelStep(trip)
                    );
                else
                    P.NavTask.InsertTask(TravelStep(trip));

                return true;
            }

            private async Task<bool> NpcIsShorter(Vector3 start)
            {
                var toNpc = await WalkingDistance(start, npc.Location_Circle);
                var fromSite = await WalkingDistance(site.WorldCords, trip.Destination);
                var direct = await WalkingDistance(start, trip.Destination);

                // No path to the destination leaves the npc as our best shot, but only if we can get to that one
                return toNpc + fromSite < (direct ?? float.MaxValue);
            }
        }

        private static bool TryGetRedAlert(uint missionId, out NpcData.NPCInfo npc, out GatheringUtil.MapInfo site)
        {
            npc = null!;
            site = null!;
            return CosmicInfo.Missions.TryGetValue(missionId, out var mission) && mission.IsCritical
                && GatheringUtil.CriticalSpots.TryGetValue(mission.MapInfo.CriticalKey, out site!)
                && NpcData.TryGetNpc(Player.Territory.RowId, NpcData.NpcType.RedAlert, out npc);
        }

        private static async Task<float?> WalkingDistance(Vector3 from, Vector3 to)
        {
            if (Vector3.Distance(from, to) < 3)
                return 0;

            var path = await Movement.FindPath(from, to);
            if (path == null || path.Count < 2)
                return null;

            float distance = 0;
            for (int i = 1; i < path.Count; i++)
                distance += Vector3.Distance(path[i - 1], path[i]);

            return distance;
        }

        private static bool TakeRedAlertNpc(NpcData.NPCInfo npc, GatheringUtil.MapInfo site)
        {
            if (!Player.Available || !PlayerHelper.IsScreenReady())
                return false;

            if (Player.DistanceTo(site.WorldCords) < Player.DistanceTo(npc.Location_Circle))
            {
                IceLogging.Info("We've reached the red alert destination, need to just do the final pathing", tag);
                return true;
            }

            if (Player.DistanceTo(npc.Location_Circle) >= 5)
            {
                Task_NavmeshMove.Task_NavTo(npc.Location_Circle, travel: true);
                return false;
            }

            if (!InteractDelayIsOver())
                return false;

            if (GenericHelpers.TryGetAddonMaster<SelectString>(out var selectString) && selectString.IsAddonReady)
            {
                if (IceThrottler.Throttle("Selecting teleport option"))
                {
                    IceLogging.Verbose($"Selecting option: {site.NpcSelector}", tag);
                    selectString.Entries[site.NpcSelector].Select();
                }
            }
            else if (GenericHelpers.TryGetAddonMaster<SelectYesno>(out var yesNo) && yesNo.IsAddonReady)
            {
                if (IceThrottler.Throttle("Selecting yes"))
                    yesNo.Yes();
            }
            else if (GenericHelpers.TryGetAddonMaster<Talk>(out var talk) && talk.IsAddonReady)
            {
                if (IceThrottler.Throttle("Clicking on talk", 100))
                    talk.Click();
            }
            else
            {
                InteractWith(npc.NpcId);
            }

            return false;
        }

        private static void InteractWith(uint baseId)
        {
            var target = Svc.Objects.FirstOrDefault(x => x.BaseId == baseId);
            if (target == null || !IceThrottler.Throttle("Travel: Target + Interact"))
                return;

            if (Player.Mounted || Player.IsJumping)
            {
                Utils.Dismount();
                return;
            }

            if (Player.IsBusy)
                return;

            Utils.TargetgameObject(target);
            Utils.InteractWithObject(target);
        }

        // The random wait before we touch the npc, if that's turned on
        private static bool InteractDelayIsOver()
        {
            if (!C.Delay_Aethernet)
                return true;

            if (interactAt == 0)
                interactAt = Environment.TickCount64 + Random.Shared.Next(2000, 6001);

            return Environment.TickCount64 >= interactAt;
        }

        #endregion
    }
}
