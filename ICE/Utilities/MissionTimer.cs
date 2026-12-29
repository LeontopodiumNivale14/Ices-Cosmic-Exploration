using FFXIVClientStructs.FFXIV.Client.Game.UI;
using ICE.Utilities.Cosmic_Helper;
using System.Collections.Generic;
using System.Diagnostics;
using static ICE.ConfigFiles.Config.MissionSettings;

public class MissionTimer
{
    private Stopwatch stopwatch;
    private uint currentMission;
    private bool isRunning;

    // From the last turnin until the next one starts
    private const int BetweenLimit = 20;
    private static readonly TimeSpan LongestBetween = TimeSpan.FromMinutes(15);
    private readonly Stopwatch sinceTurnin = new();

    public int TimeHistoryLimit => C.TimeHistoryLimit;

    public MissionTimer()
    {
        stopwatch = new Stopwatch();
    }

    public void StartMission(uint missionId)
    {
        if (sinceTurnin.IsRunning && sinceTurnin.Elapsed < LongestBetween && C.MissionConfig.TryGetValue(missionId, out var config))
        {
            config.TimesBetween.Add(Math.Round(sinceTurnin.Elapsed.TotalSeconds, 1));
            if (config.TimesBetween.Count > BetweenLimit)
                config.TimesBetween.RemoveRange(0, config.TimesBetween.Count - BetweenLimit);
            MissionTimes.SetDirty();
        }
        sinceTurnin.Reset();

        currentMission = missionId;
        stopwatch.Restart();
        isRunning = true;
    }

    public TimeSpan CompleteMission()
    {
        if (!isRunning)
        {
            return TimeSpan.Zero;
        }

        stopwatch.Stop();
        var duration = stopwatch.Elapsed;
        isRunning = false;

        UpdateMissionStats(currentMission, duration);
        currentMission = 0;
        sinceTurnin.Restart();

        return duration;
    }

    /// <summary>It got stopped, so whatever happens until the next mission isn't rerolling</summary>
    public void Stopped() => sinceTurnin.Reset();

    private static unsafe int[]? GearStats()
    {
        var player = PlayerState.Instance();
        if (player == null)
            return null;

        // Same numbers as in the BaseParam sheet
        int[] wanted = CosmicHelper.CrafterJobList.Contains((uint)Player.Job) ? [70, 71, 11]
            : CosmicHelper.GatheringJobList.Contains((uint)Player.Job) ? [72, 73, 10] : [];
        return wanted.Length == 0 ? null : wanted.Select(x => (int)player->Attributes[x]).ToArray();
    }

    private void UpdateMissionStats(uint missionId, TimeSpan duration)
    {
        if (!C.MissionConfig.ContainsKey(missionId))
        {
            C.MissionConfig[missionId] = new();
        }

        var stats = C.MissionConfig[missionId];

        // Adding the new time entry here
        stats.TurninRecords.Add(new TurninData
        {
            Time = duration.TotalSeconds,
            State = Mission_Settings.TurninState,
            Stats = GearStats(),
        });

        if (Mission_Settings.TurninState == TurninState.Bronze)
            stats.BronzeCompletion++;
        else if (Mission_Settings.TurninState == TurninState.Silver)
            stats.SilverCompletions++;
        else if (Mission_Settings.TurninState == TurninState.Gold)
            stats.GoldCompletions++;
        else if (Mission_Settings.TurninState == TurninState.Critical)
            stats.CriticalCompletions++;
        else if (Mission_Settings.TurninState == TurninState.Master_Score)
            stats.Master_Completion++;

        // Increment total completions (always tracks full history)
        stats.TotalCompletions++;

        // Apply time history limit per state if set
        if (TimeHistoryLimit > 0)
        {
            // Group records by state
            var groupedByState = stats.TurninRecords
                .GroupBy(t => t.State)
                .ToList();

            // Keep only the most recent TimeHistoryLimit records for each state
            var trimmedRecords = new List<TurninData>();
            foreach (var group in groupedByState)
            {
                trimmedRecords.AddRange(group.TakeLast(TimeHistoryLimit));
            }

            stats.TurninRecords = trimmedRecords;
        }

        stats.TotalAttempts += 1;

        MissionTimes.SetDirty();
        C.Save();
    }

    public void ResetTimers(uint missionId)
    {
        if (!C.MissionConfig.ContainsKey(missionId))
        {
            C.MissionConfig[missionId] = new();
        }

        var stats = C.MissionConfig[missionId];
        stats.TurninRecords.Clear();

        stats.TotalCompletions = 0;
        stats.TotalAttempts = 0;
        stats.BronzeCompletion = 0;
        stats.SilverCompletions = 0;
        stats.GoldCompletions = 0;
        stats.CriticalCompletions = 0;
        stats.Master_Completion = 0;
        stats.TimesBetween.Clear();

        MissionTimes.SetDirty();
        C.Save();
    }

    public void AbandonMission()
    {
        stopwatch.Stop();
        stopwatch.Reset();
        sinceTurnin.Reset();
        isRunning = false;

        if (!C.MissionConfig.ContainsKey(currentMission))
        {
            C.MissionConfig[currentMission] = new();
        }

        var stats = C.MissionConfig[currentMission];
        stats.TotalAttempts++;
        C.Save();
        currentMission = 0;
    }
}