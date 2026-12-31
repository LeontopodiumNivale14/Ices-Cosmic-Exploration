using ICE.Utilities.Cosmic_Helper;

namespace ICE.Scheduler.Handlers
{
    /// <summary>
    /// Has WahTools fish the mission. It does the bait, casting and hooking until it's told to stop. <br></br>
    /// ICE still does the rest: getting to the spot, food, checking the score and turning it in
    /// </summary>
    internal static class WahToolsHandler
    {
        private const string Tag = "[WahTools]";

        private const int NoStartTimeout = 30_000;
        private const int StopTimeout = 15_000;
        private const int GoneAfter = 3_000;
        private const int MaxStops = 3;
        // More than any mission gives, so it keeps on going until we stop it
        private const int NoLimit = 1_000_000;

        private static long Now => Environment.TickCount64;

        /// <summary>We told it to fish, and it hasn't told us that it's done</summary>
        public static bool Active { get; private set; }

        private static uint missionId;
        private static long lastBusy;
        private static long stopAskedAt;
        private static long refusedSince;
        private static int stops; // How many times it was done before we were

        /// <summary>For a new mission, or when it's meant to start fishing again on the same one</summary>
        public static void Reset()
        {
            stops = 0;
            refusedSince = 0;
        }

        /// <summary>
        /// Tells it to fish. If it doesn't want to, or it keeps stopping early, then this ends the mission. <br></br>
        /// True = there's nothing left to wait on, so either it's fishing or the mission is ending
        /// </summary>
        public static bool? Start()
        {
            if (Active)
                return true;

            if (stops >= MaxStops)
                return GiveUp($"WahTools keeps stopping: {P.WahTools.MissionStatus() ?? "it doesn't say why"}");

            if (!IceThrottler.Throttle("WahTools: Start", 1000))
                return false;

            var mission = CosmicHelper.CurrentLunarMission;
            var goal = Goal(mission);
            if (P.WahTools.StartMission(goal))
            {
                IceLogging.Info($"WahTools is fishing {mission} now. Score it's going for: {(goal == 0 ? "gold" : goal)}", Tag);
                Active = true;
                missionId = mission;
                lastBusy = Now;
                stopAskedAt = 0;
                refusedSince = 0;
                return true;
            }

            if (refusedSince == 0)
                refusedSince = Now;
            if (Now - refusedSince < NoStartTimeout)
                return false;

            return GiveUp(P.WahTools.Ready
                ? "WahTools won't start fishing. Check that cast and hook is on in its settings, and that it's not busy with something else"
                : "WahTools isn't turned on anymore");
        }

        private static bool? GiveUp(string why)
        {
            IceLogging.Error($"{why}. Ending the mission", Tag);
            Reset();
            SchedulerMain.State = IceState.AbandonMission; // This one still turns it in if it's at least bronze
            RunStatus.Ending(why);
            P.TaskManager.Tasks.Clear();
            return true;
        }

        /// <summary>ICE is the one that checks when to turn in, so this is mostly for which fish are worth going for</summary>
        private static int Goal(uint id)
        {
            if (!CosmicInfo.Missions.TryGetValue(id, out var mission) || !C.MissionConfig.TryGetValue(id, out var config))
                return 0;

            // It's the materials that matter on these, and we know how many we need
            if (mission.Jobs.Any(x => CosmicHelper.CrafterJobList.Contains(x)))
                return NoLimit;
            // No score to go for
            if (mission.IsCritical || mission.Attributes.HasFlag(MissionAttributes.Score_TimeRemaining))
                return 0;
            if (Mission_Settings.Mode == ModeSelect.LevelMode)
                return (int)mission.ScoreInfo.Bronze;

            return Task_Goals.TurninGoal(config) switch
            {
                TurninState.Bronze => (int)mission.ScoreInfo.Bronze,
                TurninState.Silver => (int)mission.ScoreInfo.Silver,
                TurninState.Master_Score => (int)config.Master_Score,
                TurninState.TimeExpired => NoLimit,
                _ => 0,
            };
        }

        /// <summary>Tells it to stop, only if it's fishing for us. It needs a moment to put the rod away, see <see cref="StopAndWait"/></summary>
        public static void Stop()
        {
            if (!Active || !IceThrottler.Throttle("WahTools: Stop"))
                return;

            if (stopAskedAt == 0)
                stopAskedAt = Now;
            if (!P.WahTools.StopMission())
                Active = false; // It wasn't fishing anymore
        }

        /// <summary>True once it's done, or if it wasn't fishing to begin with</summary>
        public static bool StopAndWait()
        {
            Stop();
            if (Active && stopAskedAt != 0 && Now - stopAskedAt > StopTimeout)
            {
                IceLogging.Error("WahTools isn't putting the rod away, so doing it ourselves", Tag);
                Active = false;
            }
            return !Active;
        }

        /// <summary>Right away, for when the plugin is getting unloaded</summary>
        public static void Dispose()
        {
            if (Active)
                P.WahTools.StopMission();
            Active = false;
        }

        /// <summary>WahTools telling us that it stopped</summary>
        public static void Finished(uint mission, bool goalMet)
        {
            if (!Active || mission != missionId)
                return;

            IceLogging.Info($"WahTools is done with {mission}. Got to the goal: {goalMet} | {P.WahTools.MissionStatus()}", Tag);
            Ended();
        }

        private static void Ended()
        {
            Active = false;
            if (stopAskedAt == 0)
                stops++;
        }

        public static void Tick()
        {
            if (!Active)
                return;

            // Anything can put us on idle, so this catches all of them
            if (SchedulerMain.State == IceState.Idle)
                Stop();

            // In case it got turned off, then it can't tell us that it's done
            if (!IceThrottler.Throttle("WahTools: Still there"))
                return;
            if (P.WahTools.IsBusy())
                lastBusy = Now;
            else if (Now - lastBusy > GoneAfter)
            {
                IceLogging.Info("WahTools isn't doing anything anymore, and it didn't say that it was done", Tag);
                Ended();
            }
        }
    }
}
