using ICE.Utilities.Cosmic_Helper;

namespace ICE.Scheduler.Handlers
{
    /// <summary>The fishing itself is done by another plugin, so without one the fisher missions get skipped</summary>
    internal static class FishingHandler
    {
        private const uint Fisher = 18;

        private static bool available;
        private static long nextCheck;

        /// <summary>If there's a plugin that can do the fishing. Any other fishing plugins go in here too</summary>
        public static bool Available
        {
            get
            {
                // This gets asked for every single mission, and looking through the plugins isn't free
                if (Environment.TickCount64 >= nextCheck)
                {
                    nextCheck = Environment.TickCount64 + 1000;
                    available = P.AutoHook.Installed;
                }
                return available;
            }
        }

        /// <summary>Why this mission can't be done, null if it can. The manual ones you're fishing yourself, so those are fine</summary>
        public static string? Problem(uint missionId, CosmicInfo.MissionEntry mission)
            => !mission.Jobs.Contains(Fisher) || Available || C.OnlyGrabMission_Debug || UnsupportedMissions.Ids.Contains(missionId) ? null : "Needs AutoHook";

        /// <summary>For when there's nothing to run because of it. Empty if that's not why</summary>
        public static string Note(uint job, uint territory)
        {
            var skipping = CosmicInfo.Missions.Any(x => Problem(x.Key, x.Value) != null
                && (job == Fisher || (x.Value.MapInfo.TerritoryId == territory && C.MissionConfig.TryGetValue(x.Key, out var config) && config.Enabled)));
            return skipping ? "Fisher needs AutoHook, and it's not installed or not turned on. So it skips those missions." : "";
        }
    }
}
