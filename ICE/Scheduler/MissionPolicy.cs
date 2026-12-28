namespace ICE.Scheduler;

internal enum ResearchAction { Wait, Grind, Upgrade, StopForUpgrade, Complete, Unreachable }

internal static class MissionPolicy
{
    internal static ResearchAction Research(int stage, int cap, int? target, bool loaded,
        bool ready, bool full, bool upgrade, bool bank)
    {
        if (!loaded || stage < 1) return ResearchAction.Wait;
        if (target <= stage) return ResearchAction.Complete;
        if (target > cap) return ResearchAction.Unreachable;
        if (stage >= cap) return full ? ResearchAction.Complete : ResearchAction.Grind;
        if (!ready) return ResearchAction.Grind;
        if (upgrade) return ResearchAction.Upgrade;
        return bank && !full ? ResearchAction.Grind : ResearchAction.StopForUpgrade;
    }

    internal static float Deficit(int current, int goal) =>
        goal > current && goal > 0 ? (goal - current) / (float)goal : 0;

    internal static bool MatchesFocus(uint focus, uint job, int jobCount = 1) =>
        focus == 0 || (job == focus && jobCount == 1);

    internal static bool SkipCraftConsumables(bool restricted, bool master, bool expert) =>
        restricted && !master && !expert;

    internal static bool CanReroll(int attempts, int limit) => attempts < System.Math.Clamp(limit, 0, 50);
}

internal sealed class ResearchProgress
{
    private (uint Job, int Stage, int Xp)? previous;
    private int unchanged;
    internal bool MissionStarted;

    internal bool Stalled(uint job, int stage, int xp)
    {
        var current = (job, stage, xp);
        if (previous != current) unchanged = 0;
        else if (MissionStarted) unchanged++;
        MissionStarted = false;
        previous = current;
        return unchanged >= 3;
    }
}
