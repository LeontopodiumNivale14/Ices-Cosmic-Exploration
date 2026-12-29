using ICE.Scheduler.Tasks;
using ICE.Utilities.Cosmic_Helper;
using ICE.Utility_Ex;
using ICE.Utility_Ex.Sheets;
using System.Collections.Generic;
using Framework = FFXIVClientStructs.FFXIV.Client.System.Framework.Framework;

namespace ICE.Ui.MainUi.MissionPages;

/// <summary>One mission in the list</summary>
internal sealed class MissionRow
{
    public required uint Id { get; init; }
    public required CosmicInfo.MissionEntry Info { get; init; }
    public required string SearchText { get; init; }
}

/// <summary>
/// When a weather/timed mission is open. <br></br>
/// Remaining = how long until it closes if it's up, otherwise how long until it opens. Null = that weather isn't anywhere in the forecast
/// </summary>
internal readonly record struct MissionWindow(bool HasWindow, bool IsUp, TimeSpan? Remaining);

/// <summary>
/// Everything the mission pages need that isn't drawing. The stuff that changes by itself (board, weather, time, tool xp)
/// only gets checked once a second, that way we're not asking the game for it for every single row
/// </summary>
internal static class MissionData
{
    public static readonly List<MissionRow> Rows = new();

    /// <summary>Goes up every time something gets added/removed, so the pages know to refresh their list</summary>
    public static int AddedVersion { get; private set; }

    /// <summary>If the game is letting us see what's on the board right now</summary>
    public static bool CanSeeBoard { get; private set; }

    /// <summary>Tool xp that the class you're on still needs. Empty = all done, null = the game isn't telling us (not on a planet)</summary>
    public static List<KeyValuePair<int, int>>? StillNeeded { get; private set; }

    /// <summary>The tool itself (stage + all of the xp) for the class you're on. Null = the game isn't telling us</summary>
    public static CosmicHelper.ClassInfo? Tool { get; private set; }

    /// <summary>Tool Mastery only shows up while the mission window itself is open</summary>
    public static bool CanSeeMastery { get; private set; }

    /// <summary>What's on the board, split up by tab</summary>
    public static MissionBoard Board { get; private set; } = new([], [], [], []);

    /// <summary>Your real character, unless the debug preview is on</summary>
    public static MissionPlayer Who { get; private set; } = MissionPlayer.Real(8);

    private static HashSet<uint> OnBoard = new();
    private static readonly Dictionary<uint, int> Levels = new();
    private static readonly Dictionary<uint, Dictionary<int, float>> Urgency = new();
    private static readonly Dictionary<uint, (DateTime Checked, List<WeatherForecast> Weathers)> Forecasts = new();
    private static readonly HashSet<uint> UnlockerIds = new();
    private static long NextRefresh;

    public static void Refresh()
    {
        if (Rows.Count != CosmicInfo.Missions.Count)
            BuildRows();

        Who = MissionPlayer.Real(C.SelectedJob);
#if DEBUG
        Who = MissionPreview.Active ?? Who;
#endif

        var now = Environment.TickCount64;
        if (now < NextRefresh)
            return;
        NextRefresh = now + 1000;

        CanSeeBoard = CosmicHandler.CanQueryMissionsWithoutUi();
        CanSeeMastery = CanSeeBoard && GenericHelpers.TryGetAddonMaster<AddonMaster.WKSMission>("WKSMission", out var window) && window.IsAddonReady;
        Board = MissionBoard.Read();
        OnBoard = [.. Board.Basic, .. Board.Provisional, .. Board.Critical, .. Board.Mastery];

        foreach (var job in CosmicHelper.SupportedJobs)
        {
            Levels[job] = Who.Level(job);
            Urgency[job] = CosmicHelper.RelicUrgency(Who.Tool(job));
        }
        var tool = CosmicHelper.SupportedJobs.Contains(Who.Job) ? Who.Tool(Who.Job) : null;
        Tool = tool is { CurrentExp.Count: > 0 } ? tool : null;
        StillNeeded = Tool != null ? GetStillNeeded(Tool) : null;
    }

    private static void BuildRows()
    {
        Rows.Clear();
        UnlockerIds.Clear();

        foreach (var (id, info) in CosmicInfo.Missions)
        {
            UnlockerIds.UnionWith(info.MissionUnlock);

            // The items are in here too, so you can look up what mission wants something
            var search = new HashSet<string> { info.Name, id.ToString() };
            foreach (var craft in info.MainCrafts.Values.Concat(info.PreCrafts.Values))
                search.Add(craft.ItemName);
            foreach (var itemId in info.GatherItems.Keys)
                search.Add(ItemName(itemId));

            Rows.Add(new MissionRow { Id = id, Info = info, SearchText = string.Join('\n', search) });
        }
    }

    public static string ItemName(uint itemId)
        => ExcelHelper.ItemSheet.TryGetRow(itemId, out var item) ? item.Name.ToString() : $"Item {itemId}";

    public static bool IsOnBoard(uint missionId) => OnBoard.Contains(missionId);

    /// <summary>If getting gold on this one is needed for a different mission</summary>
    public static bool UnlocksSomething(uint missionId) => UnlockerIds.Contains(missionId);

    /// <summary>Both classes need to be high enough if it's a mission with two of them</summary>
    public static bool HighEnoughLevel(CosmicInfo.MissionEntry info)
        => info.Jobs.All(job => Levels.GetValueOrDefault(job) >= info.Level);

    #region Added

    public static bool IsAdded(uint missionId)
        => C.MissionConfig.TryGetValue(missionId, out var config) && config.Enabled;

    /// <summary>Adding one that's part of a sequence also adds the ones before it, since you can't get to it without those</summary>
    public static void SetAdded(uint missionId, bool added)
    {
        LastAddedAll.Remove(missionId); // You changed this one yourself, so undo leaves it alone
        if (Set(missionId, added))
            AddedChanged();
    }

    /// <summary>If this one can be added at all, and isn't yet</summary>
    public static bool CanAdd(uint missionId) => C.MissionConfig.TryGetValue(missionId, out var config) && !config.Enabled;

    // What the last "Add all" added, so it can be undone. Doesn't get saved
    private static List<uint> LastAddedAll = [];

    /// <summary>How many of the last "Add all" are still added</summary>
    public static int UndoCount => LastAddedAll.Count(IsAdded);

    /// <summary>Same as adding all of these one by one, but it only saves once</summary>
    public static void AddAll(IEnumerable<uint> missions)
    {
        // Sequences bring the ones before them along, so this is what actually changed
        var before = C.MissionConfig.Where(x => x.Value.Enabled).Select(x => x.Key).ToHashSet();
        foreach (var missionId in missions.Where(CanAdd).ToList())
            Set(missionId, true);

        LastAddedAll = C.MissionConfig.Where(x => x.Value.Enabled && !before.Contains(x.Key)).Select(x => x.Key).ToList();
        AddedChanged();
    }

    /// <summary>Only takes out what the last "Add all" added</summary>
    public static void UndoAddAll()
    {
        foreach (var missionId in LastAddedAll)
            Set(missionId, false);
        LastAddedAll = [];
        AddedChanged();
    }

    private static bool Set(uint missionId, bool added)
    {
        if (!C.MissionConfig.TryGetValue(missionId, out var config))
            return false;

        config.Enabled = added;
        if (added && CosmicInfo.Missions.TryGetValue(missionId, out var info))
        {
            foreach (var previous in info.SequenceMissions_Previous)
            {
                if (C.MissionConfig.TryGetValue(previous, out var previousConfig))
                    previousConfig.Enabled = true;
            }
        }
        return true;
    }

    /// <summary>Swaps what you have added for exactly these</summary>
    public static void SetOnlyAdded(List<uint> missions)
    {
        foreach (var (missionId, config) in C.MissionConfig)
            config.Enabled = missions.Contains(missionId);
        LastAddedAll = []; // That was for a different list
        AddedChanged();
    }

    private static void AddedChanged()
    {
        C.SaveDebounced();
        AddedVersion++;
    }

    #endregion

    #region Tool XP

    // Same idea as RelicUrgency: what the next stage needs, and once that's done it's whatever is left until the max
    private static List<KeyValuePair<int, int>> GetStillNeeded(CosmicHelper.ClassInfo tool)
    {
        var forNextStage = Left(x => x.Needed);
        return tool.Stage_Current != tool.Stage_Next && forNextStage.Count > 0 ? forNextStage : Left(x => x.Max);

        List<KeyValuePair<int, int>> Left(Func<CosmicHelper.ExpInfo, int> goal) => tool.CurrentExp
            .Select(x => new KeyValuePair<int, int>(x.Key, goal(x.Value) - x.Value.Current))
            .Where(x => x.Value > 0)
            .OrderBy(x => x.Key)
            .ToList();
    }

    /// <summary>Which tool the xp would be for. The class you're on if the mission has it, otherwise the first class on the mission</summary>
    private static uint ToolJob(CosmicInfo.MissionEntry info)
        => info.Jobs.Contains(Who.Job) ? Who.Job : info.Jobs.FirstOrDefault();

    /// <summary>Same score that Relic Grind picks missions with. 0 = doesn't give anything you need (or you're not on a planet, so there's no way to know)</summary>
    public static float NeededXpScore(CosmicInfo.MissionEntry info)
    {
        if (!Urgency.TryGetValue(ToolJob(info), out var urgency))
            return 0;

        return info.RewardInfo.RelicXpInfo.Sum(x => Math.Max(0, urgency.GetValueOrDefault(x.Key) * x.Value));
    }

    #endregion

    #region Weather + time

    public static MissionWindow GetWindow(CosmicInfo.MissionEntry info)
    {
        if (info.IsWeather)
            return WeatherWindow(info);
        if (info.IsTimed)
            return TimedWindow(info);
        return default;
    }

    private static MissionWindow WeatherWindow(CosmicInfo.MissionEntry info)
    {
        if (!CosmicHelper.WeatherIds.TryGetValue(info.Weather, out var iconId))
            return new(true, false, null);

        var now = DateTime.UtcNow;
        var forecast = GetForecast(info.MapInfo.TerritoryId);

        for (var i = 0; i < forecast.Count; i++)
        {
            if (forecast[i].IconId != iconId)
                continue;

            // The first one is what's going on right now, so it ends when the next one starts
            if (i == 0)
                return new(true, true, forecast.Count > 1 ? forecast[1].Time - now : null);

            return new(true, false, forecast[i].Time - now);
        }

        return new(true, false, null);
    }

    /// <summary>First one is what's going on right now</summary>
    public static List<WeatherForecast> GetForecast(uint territoryId)
    {
        var now = DateTime.UtcNow;
        if (Forecasts.TryGetValue(territoryId, out var cached)
            && now - cached.Checked < TimeSpan.FromMinutes(1)
            && (cached.Weathers.Count < 2 || cached.Weathers[1].Time > now))
            return cached.Weathers;

        var weathers = WeatherForecastHandler.GetTerritoryForecast((ushort)territoryId);
        Forecasts[territoryId] = (now, weathers);
        return weathers;
    }

    private static MissionWindow TimedWindow(CosmicInfo.MissionEntry info)
    {
        double start = info.StartTime, end = info.EndTime, now = GetEorzeaHour();

        // Start being after the end means that it goes past midnight
        var isUp = start <= end
            ? now >= start && now < end
            : now >= start || now < end;

        var hours = (isUp ? end : start) - now;
        if (hours <= 0)
            hours += 24;

        return new(true, isUp, TimeSpan.FromSeconds(hours * 175)); // 1 Eorzea hour = 175 real seconds
    }

    private static unsafe double GetEorzeaHour()
    {
        var framework = Framework.Instance();
        if (framework == null)
            return 0;

        return framework->ClientTime.EorzeaTime % 86400 / 3600.0;
    }

    #endregion

    #region Your stats

    public static double AverageTime(uint missionId)
        => C.MissionConfig.TryGetValue(missionId, out var config) ? config.AverageTime() : 0;

    /// <summary>Best score per minute that you've been getting. If it's a sequence, then it's for doing the entire chain on gold</summary>
    public static double ScorePerMinute(CosmicInfo.MissionEntry info)
    {
        var rewards = CosmicInfo.TurninRewards(info);
        if (rewards.TryGetValue(TurninState.SequenceGold, out var sequence) && sequence.Score != 0)
            return sequence.Score;

        return rewards.Count == 0 ? 0 : rewards.Values.Max(x => x.Score);
    }

    #endregion
}
