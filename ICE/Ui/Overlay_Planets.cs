using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using FFXIVClientStructs.FFXIV.Client.System.Framework;
using ICE.Ui.MainUi.MissionPages;
using ICE.Utilities.Cosmic_Helper;
using ICE.Utility_Ex;
using System.Collections.Generic;
using System.Reflection;

namespace ICE.Ui;

/// <summary>
/// The timeline on the overlay. All of the planets share the same row of times on top, so you can just read down a column to see what's up when <br></br>
/// Going through all of the missions only happens once a second, the drawing just uses what that found
/// </summary>
internal static class Overlay_Planets
{
    private sealed record PlanetInfo(
        CosmicMoonDefinition Moon,
        WeatherForecast?[] Weather, // Now, and then the next 5
        Dictionary<uint, List<(uint Id, CosmicInfo.MissionEntry Info)>> TokenWeather,
        List<(uint Id, CosmicInfo.MissionEntry Info)> TimedNow,
        List<(uint Id, CosmicInfo.MissionEntry Info)> TimedNext,
        int NextHour);

    // Weather can only change every 23m 20s, and that's at the same time everywhere
    private const int WeatherWindow = 1400;
    private const int Upcoming = 5;

    private static readonly Vector4 TokenRing = new(1.0f, 0.85f, 0.0f, 1.0f);
    private static readonly Vector4 NowText = new(0.56f, 0.94f, 0.74f, 1f);
    private static readonly Vector4 NowStrip = new(0.12f, 0.23f, 0.19f, 1f);
    private static readonly Vector4 Line = new(0.17f, 0.20f, 0.26f, 1f);

    private static List<PlanetInfo> Planets = new();
    private static ItemFilter BuiltFor;
    private static long BuiltWindow;
    private static long NextRefresh;

    private static float Scale => ImGuiHelpers.GlobalScale;
    private static float PlanetWidth => 28f * Scale;
    private static float StripWidth => 78f * Scale;
    private static float TimesStart => PlanetWidth + StripWidth + 8f * Scale;

    /// <summary>The least amount of room that the timeline needs</summary>
    public static float MinWidth => TimesStart + Upcoming * MathF.Max(39f * Scale, ImGui.CalcTextSize("0h 00").X + 4f * Scale);

    /// <returns>False if there's no planets on</returns>
    public static bool Draw(float width)
    {
        Refresh();
        if (Planets.Count == 0)
            return false;

        width = MathF.Max(width, MinWidth);
        var column = (width - TimesStart) / Upcoming;
        var pos = ImGui.GetCursorScreenPos();
        var draw = ImGui.GetWindowDrawList();
        var strip = pos.X + PlanetWidth;
        var times = pos.X + TimesStart;

        var headerHeight = ImGui.GetTextLineHeight() + 2f * Scale;
        var weatherHeight = 24f * Scale;
        var padding = 3f * Scale;

        // Some of the planets can need an extra line if they have a lot of timed missions up at once
        var timedHeights = Planets.Select(x => MathF.Max(ImGui.GetTextLineHeight(), IconRowsHeight(x.TimedNow.Count, StripWidth - 4f * Scale))).ToList();
        var height = headerHeight + timedHeights.Sum(x => x + weatherHeight + 2f * Scale + padding * 2);

        ImGui.Dummy(new Vector2(width, height));
        draw.AddRectFilled(new Vector2(strip, pos.Y), new Vector2(strip + StripWidth, pos.Y + height), ImGui.GetColorU32(NowStrip), 5f * Scale);

        var eorzea = EorzeaTime();
        var countdowns = Planets.Select(x => x.NextHour >= 0 ? $"in {ShortTime(HoursUntil(eorzea, x.NextHour) * 175)}" : "-").ToList();
        var countdownWidth = countdowns.Max(x => ImGui.CalcTextSize(x).X);

        CenteredText(draw, new Vector2(strip, pos.Y), StripWidth, "Now", NowText);
        for (var i = 1; i <= Upcoming; i++)
        {
            var until = (WindowStart(i) - DateTime.UtcNow).TotalSeconds;
            CenteredText(draw, new Vector2(times + (i - 1) * column, pos.Y), column, ShortTime(until), ImGui.GetStyle().Colors[(int)ImGuiCol.TextDisabled]);
        }

        var y = pos.Y + headerHeight;
        for (var p = 0; p < Planets.Count; p++)
        {
            var planet = Planets[p];
            draw.AddLine(new Vector2(pos.X, y), new Vector2(pos.X + width, y), ImGui.GetColorU32(Line));
            y += padding;

            DrawPlanetIcon(draw, planet.Moon, new Vector2(pos.X, y));
            DrawWeatherIcon(draw, planet, 0, new Vector2(strip + StripWidth * 0.5f, y + weatherHeight * 0.5f));
            for (var i = 1; i <= Upcoming; i++)
                DrawWeatherIcon(draw, planet, i, new Vector2(times + (i - 0.5f) * column, y + weatherHeight * 0.5f));
            y += weatherHeight + 2f * Scale;

            DrawTimedNow(draw, planet, eorzea, new Vector2(strip + 2f * Scale, y));

            draw.AddText(new Vector2(times, y), ImGui.GetColorU32(ImGuiCol.TextDisabled), countdowns[p]);
            if (Hovering(new Vector2(times, y), new Vector2(times + countdownWidth, y + ImGui.GetTextLineHeight())))
                ImGui.SetTooltip(planet.NextHour >= 0 ? "Until the next timed missions" : "There's no other timed missions coming up");

            var nextStart = times + countdownWidth + 6f * Scale;
            DrawTimedIcons(draw, planet.TimedNext, new Vector2(nextStart, y), pos.X + width - nextStart, timedHeights[p], x => planet.TimedNow.Any(now => now.Info == x)
                ? $"Already up, expires in {FormatRealTime(HoursUntil(eorzea, (int)x.EndTime))}"
                : $"Starts in {FormatRealTime(HoursUntil(eorzea, (int)x.StartTime))}");

            y += timedHeights[p] + padding;
        }

        return true;
    }

    #region Checking what's up

    private static void Refresh()
    {
        var now = Environment.TickCount64;
        var window = WindowStart(0).Ticks;
        if (now < NextRefresh && BuiltFor == C.ItemFilter && BuiltWindow == window)
            return;
        NextRefresh = now + 1000;
        BuiltWindow = window;
        BuiltFor = C.ItemFilter;

        var jobs = JobFilter();
        var hour = EorzeaTime().Hour;
        Planets = MoonRegistery.All
            .Where(x => C.ItemFilter.HasFlag(x.PlanetFilter))
            .Select(x => Check(x, jobs, hour))
            .ToList();
    }

    private static HashSet<uint>? JobFilter()
    {
        if (C.Overlay_FilterByCurrentJob)
            return [(uint)Player.Job];
        return C.Overlay_FilterJobs.Count > 0 ? C.Overlay_FilterJobs : null;
    }

    private static PlanetInfo Check(CosmicMoonDefinition moon, HashSet<uint>? jobs, int hour)
    {
        var missions = CosmicInfo.Missions
            .Where(x => x.Value.MapInfo.TerritoryId == moon.TerritoryId && (jobs == null || x.Value.Jobs.Any(jobs.Contains)))
            .Select(x => (Id: x.Key, Info: x.Value))
            .ToList();

        var tokenWeather = new Dictionary<uint, List<(uint Id, CosmicInfo.MissionEntry Info)>>();
        if (C.Overlay_HighlightTokenWeather)
        {
            foreach (var mission in missions.Where(x => x.Info.Rank >= 6 && x.Info.Weather != CosmicWeather.None && x.Info.RewardInfo.TokenItemId != 0))
            {
                if (!CosmicHelper.WeatherIds.TryGetValue(mission.Info.Weather, out var iconId))
                    continue;
                if (!tokenWeather.TryGetValue((uint)iconId, out var list))
                    tokenWeather[(uint)iconId] = list = [];
                list.Add(mission);
            }
        }

        var timedNow = At(hour);
        var nowIds = timedNow.Select(x => x.Id).ToHashSet();
        List<(uint Id, CosmicInfo.MissionEntry Info)> timedNext = [];
        var nextHour = -1;

        // The first hour that has something in it that isn't up right now
        for (var offset = 1; offset <= 24; offset++)
        {
            var candidate = (hour + offset) % 24;
            var found = At(candidate);
            if (found.All(x => nowIds.Contains(x.Id)))
                continue;

            timedNext = found;
            nextHour = candidate;
            break;
        }

        return new(moon, WeatherWindows(moon.TerritoryId), tokenWeather, timedNow, timedNext, nextHour);

        List<(uint Id, CosmicInfo.MissionEntry Info)> At(int checkHour)
            => missions.Where(x => IsAvailableAtHour(x.Info, checkHour)).OrderBy(x => x.Info.Jobs.FirstOrDefault()).ToList();
    }

    /// <summary>
    /// The forecast skips over it when a planet gets the same weather twice in a row, so the times in there don't line up between planets. <br></br>
    /// This fills those back in, that way every planet has something for each of the times
    /// </summary>
    private static WeatherForecast?[] WeatherWindows(uint territoryId)
    {
        var forecast = MissionData.GetForecast(territoryId);
        var windows = new WeatherForecast?[Upcoming + 1];
        for (var i = 0; i <= Upcoming; i++)
        {
            // The times in the forecast can be off by a second, so just check the middle of it
            var middle = WindowStart(i).AddSeconds(WeatherWindow / 2);
            var weather = forecast.LastOrDefault(x => x.Time <= middle) ?? forecast.FirstOrDefault();
            if (weather != null)
                windows[i] = new(WindowStart(i), weather.Name, weather.IconId);
        }
        return windows;
    }

    /// <summary>0 is the one that's going on right now</summary>
    private static DateTime WindowStart(int index)
    {
        var seconds = (long)(DateTime.UtcNow - DateTime.UnixEpoch).TotalSeconds;
        return DateTime.UnixEpoch.AddSeconds(seconds - seconds % WeatherWindow + index * WeatherWindow);
    }

    // Start being after the end means that it goes past midnight (20-4)
    private static bool IsAvailableAtHour(CosmicInfo.MissionEntry mission, int hour) => mission.StartTime <= mission.EndTime
        ? hour >= mission.StartTime && hour < mission.EndTime
        : hour >= mission.StartTime || hour < mission.EndTime;

    private static unsafe DateTimeOffset EorzeaTime() => DateTimeOffset.FromUnixTimeSeconds(Framework.Instance()->ClientTime.EorzeaTime);

    #endregion

    #region Drawing

    // Everything in here is painted on, so there's no actual items to check
    private static bool Hovering(Vector2 min, Vector2 max) => ImGui.IsWindowHovered() && ImGui.IsMouseHoveringRect(min, max);

    private static void CenteredText(ImDrawListPtr draw, Vector2 pos, float width, string text, Vector4 color)
        => draw.AddText(new Vector2(pos.X + (width - ImGui.CalcTextSize(text).X) * 0.5f, pos.Y), ImGui.GetColorU32(color), text);

    private static void DrawPlanetIcon(ImDrawListPtr draw, CosmicMoonDefinition moon, Vector2 pos)
    {
        var size = new Vector2(24f * Scale);
        var texture = Svc.Texture.GetFromManifestResource(Assembly.GetExecutingAssembly(), moon.IconResource).GetWrapOrEmpty();
        draw.AddImage(texture.Handle, pos, pos + size);
        if (Hovering(pos, pos + size))
            ImGui.SetTooltip(moon.DisplayName);
    }

    private static void DrawTimedNow(ImDrawListPtr draw, PlanetInfo planet, DateTimeOffset eorzea, Vector2 pos)
    {
        var width = StripWidth - 4f * Scale;
        if (planet.TimedNow.Count == 0)
        {
            CenteredText(draw, pos, width, "-", ImGui.GetStyle().Colors[(int)ImGuiCol.TextDisabled]);
            if (Hovering(pos, pos + new Vector2(width, ImGui.GetTextLineHeight())))
                ImGui.SetTooltip("No timed missions are up right now");
            return;
        }

        // 4 of them fit at the normal size, past that they get smaller and then go onto another line
        var (size, perRow) = StripIcons(planet.TimedNow.Count, width);
        for (var i = 0; i < planet.TimedNow.Count; i++)
        {
            var row = i / perRow;
            var inRow = Math.Min(perRow, planet.TimedNow.Count - row * perRow);
            var rowWidth = inRow * size + (inRow - 1) * IconGap;
            var iconPos = pos + new Vector2((width - rowWidth) * 0.5f + i % perRow * (size + IconGap), row * (size + IconGap));
            DrawTimedIcon(draw, planet.TimedNow[i], iconPos, size, x => $"Expires in {FormatRealTime(HoursUntil(eorzea, (int)x.EndTime))}");
        }
    }

    private static float IconGap => 2f * Scale;

    private static (float Size, int PerRow) StripIcons(int count, float width)
    {
        var perRow = count <= 4 ? 4 : 5;
        return (MathF.Min(17f * Scale, (width - (perRow - 1) * IconGap) / perRow), perRow);
    }

    private static float IconRowsHeight(int count, float width)
    {
        var (size, perRow) = StripIcons(count, width);
        var rows = Math.Max(1, (count + perRow - 1) / perRow);
        return rows * size + (rows - 1) * IconGap;
    }

    // One line, and they get smaller if there's too many of them to fit
    private static void DrawTimedIcons(ImDrawListPtr draw, List<(uint Id, CosmicInfo.MissionEntry Info)> missions, Vector2 pos, float width, float height, Func<CosmicInfo.MissionEntry, string> time)
    {
        if (missions.Count == 0)
            return;

        var size = Math.Clamp((width - (missions.Count - 1) * IconGap) / missions.Count, 8f * Scale, 17f * Scale);
        var top = MathF.Max(0f, (MathF.Min(height, 17f * Scale) - size) * 0.5f);
        for (var i = 0; i < missions.Count; i++)
            DrawTimedIcon(draw, missions[i], pos + new Vector2(i * (size + IconGap), top), size, time);
    }

    private static void DrawTimedIcon(ImDrawListPtr draw, (uint Id, CosmicInfo.MissionEntry Info) mission, Vector2 pos, float size, Func<CosmicInfo.MissionEntry, string> time)
    {
        var max = pos + new Vector2(size);
        if (CosmicHelper.ClassInfoDict.TryGetValue(mission.Info.Jobs.FirstOrDefault(), out var job))
            draw.AddImage(job.JobIcon.GetWrapOrEmpty().Handle, pos, max);
        if (Hovering(pos, max))
            ImGui.SetTooltip($"[{mission.Id}] {mission.Info.Name}\n{time(mission.Info)}");
    }

    private static void DrawWeatherIcon(ImDrawListPtr draw, PlanetInfo planet, int index, Vector2 center)
    {
        if (planet.Weather[index] is not { } forecast || !Svc.Texture.TryGetFromGameIcon(forecast.IconId, out var icon))
            return;

        var half = new Vector2(11f * Scale);
        draw.AddImage(icon.GetWrapOrEmpty().Handle, center - half, center + half);

        var givesTokens = planet.TokenWeather.TryGetValue(forecast.IconId, out var tokenMissions);
        if (givesTokens)
            draw.AddCircle(center, half.X + 1f * Scale, ImGui.GetColorU32(TokenRing), 0, 2f * Scale);

        if (!Hovering(center - half, center + half))
            return;

        using var tooltip = ImRaii.Tooltip();
        ImGui.TextUnformatted(forecast.Name);
        if (index > 0)
            ImGui.TextUnformatted($"In: {WeatherForecastHandler.FormatForecastTime(forecast.Time)}");

        if (givesTokens)
        {
            ImGui.Separator();
            foreach (var (id, info) in tokenMissions!)
                MissionLine(info, $"[{id}] {info.Name} ({info.RewardInfo.TokenItemAmount}x tokens)");
        }

        if (C.Overlay_WeatherSelected)
            DrawAddedMissions(forecast.IconId);
    }

    // Only runs while you're hovering over the weather
    private static void DrawAddedMissions(uint weatherIcon)
    {
        var added = C.MissionConfig
            .Where(x => x.Value.Enabled && CosmicInfo.Missions.TryGetValue(x.Key, out var info) && info.Weather != CosmicWeather.None
                && CosmicHelper.WeatherIds.TryGetValue(info.Weather, out var iconId) && iconId == weatherIcon)
            .Select(x => x.Key)
            .ToList();
        if (added.Count == 0)
            return;

        ImGui.Separator();
        ImGui.TextDisabled("Your missions with this weather");
        foreach (var id in added)
            MissionLine(CosmicInfo.Missions[id], $"[{id}] {CosmicInfo.Missions[id].Name}");
    }

    private static void MissionLine(CosmicInfo.MissionEntry info, string text)
    {
        OverlayWindow.JobIcons(info);
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted(text);
    }

    #endregion

    #region Time

    // Has to fit in a column, so with seconds on it's 9:05 instead of 9m 05s
    private static string ShortTime(double seconds)
    {
        var time = TimeSpan.FromSeconds(Math.Max(0, seconds));
        if (time.TotalHours >= 1)
            return $"{(int)time.TotalHours}h {time.Minutes:D2}";
        return C.ShowSeconds ? $"{time.Minutes}:{time.Seconds:D2}" : $"{time.Minutes}m";
    }

    private static double HoursUntil(DateTimeOffset eorzea, int hour)
    {
        var until = hour - (eorzea.Hour + eorzea.Minute / 60.0 + eorzea.Second / 3600.0);
        return until <= 0 ? until + 24 : until;
    }

    private static string FormatRealTime(double eorzeaHours)
    {
        // 1 Eorzea hour = 175 real seconds
        var seconds = (int)(eorzeaHours * 175);
        return seconds >= 60 ? $"{seconds / 60}m {seconds % 60:D2}s" : $"{seconds}s";
    }

    #endregion
}
