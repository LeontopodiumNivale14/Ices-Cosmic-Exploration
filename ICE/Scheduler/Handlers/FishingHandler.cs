using ICE.IPC;
using ICE.Utilities.Cosmic_Helper;

namespace ICE.Scheduler.Handlers
{
    /// <summary>The parts of fishing that don't care about which plugin is doing it</summary>
    internal static class FishingHandler
    {
        private const uint Fisher = 18;

        // What the current run is using, null when nothing is running
        private static FishingPlugin? runningWith;

        /// <summary>
        /// Which one is actually being used. If you never picked one, then it's the one that you have, and AutoHook if you have both. <br></br>
        /// If you did pick one then it stays on that, even if it's missing
        /// </summary>
        public static FishingPlugin InUse => runningWith ?? Pick();
        public static bool UsingWahTools => InUse == FishingPlugin.WahTools;
        public static string PluginName => UsingWahTools ? WahToolsIPC.Name : AutoHookIPC.Name;

        // This goes by installed and not turned on, because WahTools turns AutoHook off for a bit while it's fishing
        private static FishingPlugin Pick()
            => C.FishingPlugin ?? (P.WahTools.Installed && !PluginList.Installed(AutoHookIPC.Name) ? FishingPlugin.WahTools : FishingPlugin.AutoHook);

        /// <summary>It stays on the same one for the entire run, swapping while it's fishing would have both of them going</summary>
        public static void Tick()
        {
            if (SchedulerMain.State == IceState.Idle)
                runningWith = null;
            else
                runningWith ??= Pick();

            WahToolsHandler.Tick();
        }

        #region Can it fish

        private static bool available;
        private static long nextCheck;
        private static FishingPlugin checkedFor;

        /// <summary>If the plugin that you're using can do the fishing</summary>
        public static bool Available
        {
            get
            {
                // This gets asked for every single mission, and looking through the plugins isn't free
                var plugin = InUse;
                if (Environment.TickCount64 >= nextCheck || checkedFor != plugin)
                {
                    nextCheck = Environment.TickCount64 + 1000;
                    checkedFor = plugin;
                    available = plugin == FishingPlugin.WahTools ? P.WahTools.Ready : P.AutoHook.Installed;
                }
                return available;
            }
        }

        private static bool NeedsUpdate => UsingWahTools && P.WahTools.Enabled;

        /// <summary>Why this mission can't be done, null if it can. The manual ones you're fishing yourself, so those are fine</summary>
        public static string? Problem(uint missionId, CosmicInfo.MissionEntry mission)
            => !mission.Jobs.Contains(Fisher) || Available || C.OnlyGrabMission_Debug || UnsupportedMissions.Ids.Contains(missionId) ? null
                : NeedsUpdate ? $"{PluginName} needs an update" : $"Needs {PluginName}";

        /// <summary>For when there's nothing to run because of it. Empty if that's not why</summary>
        public static string Note(uint job, uint territory)
        {
            var skipping = CosmicInfo.Missions.Any(x => Problem(x.Key, x.Value) != null
                && (job == Fisher || (x.Value.MapInfo.TerritoryId == territory && C.MissionConfig.TryGetValue(x.Key, out var config) && config.Enabled)));
            return skipping ? $"Fisher needs {PluginName}, and {WhatsWrong}. So it skips those missions." : "";
        }

        /// <summary>Only makes sense while it's not <see cref="Available"/></summary>
        public static string WhatsWrong => NeedsUpdate ? "your version of it can't fish missions for ICE yet (you need 20.0.0.132)" : "it's not installed or not turned on";

        #endregion

        /// <summary>Has it ready for this mission. AutoHook needs its preset, WahTools already knows all of them</summary>
        public static void GetReady(uint missionId)
        {
            if (UsingWahTools)
            {
                WahToolsHandler.Reset();
                return;
            }

            var config = C.MissionConfig[missionId];
            if (config.Use_BuildinPreset)
            {
                // Using the build in presets that are included in the plugin.
                IceLogging.Debug("Use Built-In Presets Checked. Resetting/Importing presets.");
                P.AutoHook.DeleteAllAnonymousPresets();
                Task_ExecuteMission.FishingTask(missionId);
            }
            else
            {
                IceLogging.Debug("Use Built-In Presets Unchecked. Setting configured preset.");
                P.AutoHook.SetPreset(config.AutoHookPresetName);
            }
        }
    }
}
