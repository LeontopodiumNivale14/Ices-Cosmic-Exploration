namespace ICE.Scheduler.Handlers
{
    /// <summary>
    /// Keeps Gather &amp; Chill's passive assist paused for as long as ICE is running.
    /// </summary>
    internal static class GatherChillManager
    {
        private static bool WasPaused = false;

        // Watches the state instead of hooking Enable/DisablePlugin, because several tasks set the state to Idle directly.
        internal static void Tick()
        {
            if (SchedulerMain.State == IceState.Idle)
            {
                Resume();
                return;
            }

            // Repeated while running, since Gather & Chill forgets the pause if it gets loaded/reloaded mid-run.
            if (IceThrottler.Throttle("Pausing Gather & Chill passive assist", 1000) || !WasPaused)
                Pause();
        }

        private static void Pause()
        {
            WasPaused = true;
            if (P.GatherChill.Installed)
                P.GatherChill.PausePassiveAssist(Name);
        }

        internal static void Resume()
        {
            if (!WasPaused)
                return;

            WasPaused = false;
            if (P.GatherChill.Installed)
                P.GatherChill.ResumePassiveAssist(Name);
        }
    }
}
