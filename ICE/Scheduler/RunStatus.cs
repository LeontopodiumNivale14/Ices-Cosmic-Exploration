using ICE.Utilities.Cosmic_Helper;

namespace ICE.Scheduler
{
    /// <summary>
    /// What the run is doing right now + why, for the line on top of the main window. The tasks set this themselves whenever they decide on something. <br></br>
    /// It only counts for the state that it got set in, and goes away once the queue starts over. So if a task gets aborted or times out, the old text goes with it
    /// </summary>
    internal static class RunStatus
    {
        /// <summary>The closest weather/timed mission, for the countdown</summary>
        internal sealed record Upcoming(string Name, string Planet, DateTime At);

        /// <param name="MissionId">The mission that this is about, 0 if it's not about a specific one</param>
        internal sealed record Info(string Text, string Why = "", uint MissionId = 0, Upcoming? Next = null);

        private static readonly Info NotRunning = new("Not running");

        private static Info? current;
        private static IceState currentState;
        private static bool forNextStep;
        private static Info? reroll;
        private static Info? stopped;
        private static (uint MissionId, string Text) lastActivity;

        public static bool IsRerolling => reroll != null;

        public static Info Current
        {
            get
            {
                var state = SchedulerMain.State;
                if (state == IceState.Idle)
                    return stopped ?? NotRunning;
                if (current != null && currentState == state)
                    return current;
                if (reroll != null && state is IceState.Start or IceState.GrabMission or IceState.AbandonMission)
                    return reroll;
                return Generic(state);
            }
        }

        #region Setting it

        /// <summary>For what it's doing in the state that it's in right now, so set the state first</summary>
        public static void Set(string text, string why = "", uint missionId = 0, Upcoming? next = null)
        {
            current = new(text, why, missionId, next);
            currentState = SchedulerMain.State;
            forNextStep = false;
        }

        /// <summary>It's about to end the mission early. Set the state first, this one is for once that starts</summary>
        public static void Ending(string why)
        {
            var missionId = CosmicHelper.CurrentLunarMission;
            Set($"Ending {MissionName(missionId)} early", why, missionId);
            forNextStep = true;
            MissionHistory.Ending(why);
        }

        /// <summary>A reroll goes through grabbing, abandoning, and checking everything again. So this one stays for all of that</summary>
        public static void Reroll(string text, string why, Upcoming? next)
        {
            reroll = new(text, why, Next: next);
            current = null;
        }

        public static void EndReroll() => reroll = null;

        /// <summary>Something else came in between, like the drone search</summary>
        public static void BackToReroll() => current = null;

        /// <summary>It stopped by itself. Do this after DisablePlugin if you're using that, since that one clears it</summary>
        public static void Stopped(string why) => stopped = new("Stopped", why.Replace("\r", "").Replace(" \n", " ").Replace('\n', ' '));

        /// <summary>Whenever it gets started, or stopped by hand</summary>
        public static void Clear()
        {
            current = null;
            reroll = null;
            stopped = null;
            forNextStep = false;
        }

        /// <summary>The queue ran out (or got dropped), so whatever it was doing before is over</summary>
        public static void StepStarted()
        {
            var state = SchedulerMain.State;

            // Waiting doesn't change until it checks again, and that's a different state
            if (currentState != state || (!forNextStep && state != IceState.Waiting))
                current = null;
            forNextStep = false;

            if (state is not (IceState.Start or IceState.GrabMission or IceState.AbandonMission)
                || (state == IceState.AbandonMission && !Task_AbandonMission.ForceAbandon))
                reroll = null;
        }

        #endregion

        public static string MissionName(uint missionId)
            => CosmicInfo.Missions.TryGetValue(missionId, out var mission) ? $"\"{mission.Name}\"" : "the mission";

        /// <summary>Why this mission got picked, as long as we're the ones that picked it</summary>
        public static string WhyPicked(uint missionId)
            => Mission_Settings.LastPick is { } pick && pick.MissionId == missionId ? pick.Reason : string.Empty;

        // Nothing got set for this part, so only say what we know for sure
        private static Info Generic(IceState state)
        {
            var missionId = CosmicHelper.CurrentLunarMission;
            switch (state)
            {
                case IceState.Craft: return Doing("crafting");
                case IceState.Gather: return Doing("gathering");
                case IceState.Fish: return Doing("fishing");
                case IceState.DualClass: return Doing("gathering + crafting");
                case IceState.ManualMode: return Doing("manual, so this one is up to you");
                case IceState.ExecutingMission: return Doing("starting it");
                // This one swaps back and forth with the ones above
                case IceState.ScoreCheck: return Doing(lastActivity.MissionId == missionId ? lastActivity.Text : "checking the score");

                case IceState.Start: return new("Checking what to do next");
                case IceState.GrabMission: return new("Looking for the next mission");
                case IceState.Waiting: return new("Waiting for a mission to show up");
                case IceState.AbandonMission: return new($"Ending {MissionName(missionId)}");
                case IceState.TurninMission: return new($"Turning in {MissionName(missionId)}");
                case IceState.HubReturn: return new("Hub trip");
                case IceState.Repair: return new("Repairing your gear", RepairReason);
                case IceState.Spiritbond: return new("Extracting materia", "Some of your gear is fully spiritbonded");
                case IceState.Gambling: return new("Gambling at the wheel");
                case IceState.ArtifactSearch: return new("Looking for a drone");
                default: return new($"Running ({state})", "I don't have any details for this part");
            }

            Info Doing(string activity)
            {
                lastActivity = (missionId, activity);
                var why = WhyPicked(missionId);
                return new($"Doing {MissionName(missionId)}, {activity}", why != "" ? why : "I didn't pick this one, so it was grabbed by hand or before the plugin got loaded", missionId);
            }
        }

        public static string RepairReason => $"Some of it is at or under your {Char_Info.RepairPercent}% limit";
    }
}
