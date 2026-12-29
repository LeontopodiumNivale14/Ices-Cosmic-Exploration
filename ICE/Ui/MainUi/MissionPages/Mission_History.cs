using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using ICE.Utilities.Cosmic_Helper;
using System.Collections.Generic;

namespace ICE.Ui.MainUi.MissionPages;

/// <summary>The History tab on All Missions: the last missions that you did, how long they took, and what you got. Only for looking, same as Best missions</summary>
internal static class Mission_History
{
    private enum Column { When, Mission, Class, Time, Score, Result }

    private static string Search = string.Empty;
    private static readonly HashSet<uint> Jobs = new(); // Empty = all of them
    private static AttemptResult? Result;
    private static (Column Column, bool Descending) Sort = (Column.When, true);

    private static List<Attempt> Shown = new();
    private static string Summary = string.Empty;
    private static int BuiltFrom = -1;
    private static bool Dirty = true;

    private static uint SelectedId;
    private static bool ScrollDetailsToTop;
    private static float topHeight = 80f; // From the last frame, so it gets taller when stuff wraps

    public static void Draw()
    {
        Refresh();
        My_Missions.AutoHeightPanel("##HistoryTop", ref topHeight, DrawFilters);
        MissionUi.DrawSplit(DrawList, DrawDetails, 0.5f);
    }

    private static void Refresh()
    {
        if (!Dirty && BuiltFrom == MissionHistory.Version)
            return;
        Dirty = false;
        BuiltFrom = MissionHistory.Version;

        var query = Search.Trim();
        var list = MissionHistory.All.Where(x => CosmicInfo.Missions.TryGetValue(x.MissionId, out var info)
            && (Result == null || x.Result == Result)
            && (Jobs.Count == 0 || info.Jobs.Any(Jobs.Contains))
            && (query.Length == 0 || info.Name.Contains(query, StringComparison.OrdinalIgnoreCase) || x.MissionId.ToString() == query));

        // Newest one first if they're the same
        list = list.OrderByDescending(x => x.When);
        Shown = Sort.Column switch
        {
            Column.Mission => By(x => CosmicInfo.Missions[x.MissionId].Name),
            Column.Class => By(x => CosmicInfo.Missions[x.MissionId].Jobs.FirstOrDefault()),
            Column.Time => By(x => x.Seconds ?? -1),
            Column.Score => By(x => (long?)x.Score ?? -1),
            Column.Result => By(x => x.Result),
            _ => By(x => x.When),
        };

        var known = Shown.Where(x => x.Result != AttemptResult.Unknown).ToList();
        var times = Shown.Where(x => x.Seconds != null && x.Result != AttemptResult.NotTurnedIn).Select(x => x.Seconds!.Value).ToList();
        Summary = $"{Shown.Count:N0} {(Shown.Count == 1 ? "attempt" : "attempts")}";
        if (known.Count > 0)
            Summary += $"  ·  {100.0 * known.Count(x => x.Result != AttemptResult.NotTurnedIn) / known.Count:0.#}% turned in";
        if (times.Count > 0)
            Summary += $"  ·  Average {FormatTime(times.Average())}";

        List<Attempt> By<T>(Func<Attempt, T> key) => (Sort.Descending ? list.OrderByDescending(key) : list.OrderBy(key)).ToList();
    }

    #region Filters

    private static void DrawFilters()
    {
        ImGui.SetNextItemWidth(200f * ImGuiHelpers.GlobalScale);
        Dirty |= ImGui.InputTextWithHint("##HistorySearch", "Search name or ID...", ref Search, 64);

        var width = 130f * ImGuiHelpers.GlobalScale;
        MissionUi.NextItem(width);
        ImGui.SetNextItemWidth(width);
        using (var combo = ImRaii.Combo("##HistoryResult", Result is { } picked ? ResultName(picked) : "Any result"))
        {
            if (combo.Success)
            {
                ResultOption("Any result", null);
                foreach (var option in Enum.GetValues<AttemptResult>())
                    ResultOption(ResultName(option), option);
            }
        }

        MissionUi.NextItem(MissionUi.ButtonWidth("Clear history"));
        using (ImRaii.Disabled(!ImGui.GetIO().KeyCtrl))
        {
            if (ImGui.Button("Clear history"))
                MissionHistory.Clear();
        }
        if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            ImGui.SetTooltip("Hold ctrl to clear all of it, not only what's showing. You can't get it back after.\nYour stats and times for score per minute stay");

        var size = new Vector2(ImGui.GetFrameHeight());
        var first = true;
        foreach (var job in CosmicHelper.SupportedJobs)
        {
            if (!CosmicHelper.ClassInfoDict.TryGetValue(job, out var info))
                continue;

            if (!first)
                MissionUi.NextItem(size.X + 4f);
            first = false;
            if (IceGui.ImageButton(info.JobIcon.GetWrapOrEmpty(), $"HistoryJob{job}", size, Jobs.Contains(job)))
            {
                if (!Jobs.Remove(job))
                    Jobs.Add(job);
                Dirty = true;
            }
            if (ImGui.IsItemHovered())
                ImGui.SetTooltip($"Only show {info.JobName}");
        }

        ImGui.TextDisabled(Summary);
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip($"Only counts what's showing. The average is for the ones that got turned in.\nIt keeps the last {MissionHistory.MaxPerMission} of every mission, and rerolls don't count");
    }

    private static void ResultOption(string label, AttemptResult? option)
    {
        if (!ImGui.Selectable(label, Result == option))
            return;
        Result = option;
        Dirty = true;
    }

    #endregion

    #region List + details

    private static void DrawList(Vector2 size)
    {
        using var panel = ImRaii.Child("##HistoryList", size, true);
        if (!panel.Success)
            return;

        if (Shown.Count == 0)
        {
            ImGui.TextWrapped(MissionHistory.All.Any() ? "Nothing matches that." : "Nothing in here yet. Every mission that you do from now on shows up here once it ends.");
            return;
        }

        using var table = ImRaii.Table("##History", 6, ImGuiTableFlags.RowBg | ImGuiTableFlags.Sortable | ImGuiTableFlags.ScrollY | ImGuiTableFlags.Resizable | ImGuiTableFlags.BordersInnerV | ImGuiTableFlags.SizingFixedFit);
        if (!table.Success)
            return;

        // The widths can't go by what's in them, since only the rows that you can see get drawn
        ImGui.TableSetupScrollFreeze(0, 1);
        Setup("When", "59m ago", ImGuiTableColumnFlags.DefaultSort | ImGuiTableColumnFlags.PreferSortDescending);
        ImGui.TableSetupColumn("Mission", ImGuiTableColumnFlags.WidthStretch);
        Setup("Class", "CRP / MIN");
        Setup("Time", "00:00:00", ImGuiTableColumnFlags.PreferSortDescending);
        Setup("Score", "000,000", ImGuiTableColumnFlags.PreferSortDescending);
        Setup("Result", "Not turned in");
        ImGui.TableHeadersRow();
        CheckSort();

        var clipper = ImGui.ImGuiListClipper();
        clipper.Begin(Shown.Count, ImGui.GetTextLineHeight() + ImGui.GetStyle().CellPadding.Y * 2);
        while (clipper.Step())
        {
            for (var i = clipper.DisplayStart; i < clipper.DisplayEnd; i++)
                DrawAttempt(Shown[i], i);
        }
        clipper.End();
        clipper.Destroy();
    }

    private static void Setup(string name, string widest, ImGuiTableColumnFlags flags = ImGuiTableColumnFlags.None)
        => ImGui.TableSetupColumn(name, flags | ImGuiTableColumnFlags.WidthFixed, MathF.Max(ImGui.CalcTextSize(widest).X, ImGui.CalcTextSize(name).X + ImGui.GetFontSize()));

    private static unsafe void CheckSort()
    {
        var specs = ImGui.TableGetSortSpecs();
        if (specs.Handle == null || !specs.SpecsDirty || specs.SpecsCount == 0)
            return;

        Sort = ((Column)specs.Specs.ColumnIndex, specs.Specs.SortDirection == ImGuiSortDirection.Descending);
        specs.SpecsDirty = false;
        Dirty = true;
    }

    private static void DrawAttempt(Attempt attempt, int index)
    {
        var info = CosmicInfo.Missions[attempt.MissionId];

        ImGui.TableNextRow();
        ImGui.TableNextColumn();
        if (ImGui.Selectable($"{Ago(attempt.When)}###{index}", attempt.MissionId == SelectedId, ImGuiSelectableFlags.SpanAllColumns))
            Select(attempt.MissionId);
        if (ImGui.IsItemHovered())
            DrawTooltip(attempt, info.Name);

        ImGui.TableNextColumn();
        ImGui.TextUnformatted(info.Name);
        ImGui.TableNextColumn();
        ImGui.TextUnformatted(string.Join(" / ", info.Jobs.Select(CosmicHelper.GetJobName)));
        DrawOutcome(attempt);
    }

    /// <summary>Time, score and result, for the next three columns</summary>
    private static void DrawOutcome(Attempt attempt)
    {
        ImGui.TableNextColumn();
        ImGui.TextUnformatted(attempt.Seconds is { } seconds ? FormatTime(seconds) : "-");
        ImGui.TableNextColumn();
        ImGui.TextUnformatted(attempt.Score is { } score ? $"{score:N0}" : "-");
        ImGui.TableNextColumn();
        ImGui.TextColored(ResultColor(attempt.Result), ResultName(attempt.Result));
    }

    private static void DrawTooltip(Attempt attempt, string? name = null)
    {
        var lines = new List<string>();
        if (name != null)
            lines.Add(name);
        lines.Add($"Ended {attempt.When.ToLocalTime():g}");
        if (attempt.Reason.Length > 0)
            lines.Add(attempt.Reason);
        if (attempt.ByHand)
            lines.Add("You ended this one yourself, ICE wasn't running it");
        if (attempt.Result == AttemptResult.Unknown)
            lines.Add("Can't tell if this one got turned in or not");
        if (attempt.Seconds == null)
            lines.Add("There's no time since ICE got loaded in the middle of it");
        ImGui.SetTooltip(string.Join("\n", lines));
    }

    private static void Select(uint missionId)
    {
        SelectedId = missionId;
        ScrollDetailsToTop = true;
    }

    private static void DrawDetails()
    {
        using var panel = ImRaii.Child("##HistoryDetails", Vector2.Zero, true);
        if (!panel.Success)
            return;

        if (ScrollDetailsToTop)
        {
            ScrollDetailsToTop = false;
            ImGui.SetScrollY(0);
        }
        MissionDetails.Draw(SelectedId, Select);
    }

    /// <summary>The last couple of attempts on one mission, for the mission details</summary>
    public static void DrawRecent(uint missionId)
    {
        const int count = 10;
        var attempts = MissionHistory.For(missionId);
        if (attempts.Count == 0)
            return;

        using var tree = ImRaii.TreeNode($"Recent attempts ({Math.Min(count, attempts.Count)})###RecentAttempts");
        if (!tree.Success)
            return;

        using var table = ImRaii.Table("##Recent", 4, ImGuiTableFlags.RowBg | ImGuiTableFlags.SizingFixedFit | ImGuiTableFlags.NoSavedSettings);
        if (!table.Success)
            return;

        foreach (var column in new[] { "When", "Time", "Score", "Result" })
            ImGui.TableSetupColumn(column);
        ImGui.TableHeadersRow();

        foreach (var attempt in attempts.Reverse().Take(count))
        {
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            ImGui.TextUnformatted(Ago(attempt.When));
            if (ImGui.IsItemHovered())
                DrawTooltip(attempt);
            DrawOutcome(attempt);
        }
    }

    #endregion

    private static string ResultName(AttemptResult result) => result switch
    {
        AttemptResult.NotTurnedIn => "Not turned in",
        AttemptResult.RedAlert => "Red Alert",
        _ => result.ToString(),
    };

    private static Vector4 ResultColor(AttemptResult result) => result switch
    {
        AttemptResult.NotTurnedIn => MissionUi.Red,
        AttemptResult.Bronze => MissionDetails.BronzeColor,
        AttemptResult.Silver => MissionDetails.SilverColor,
        AttemptResult.Gold or AttemptResult.Master => MissionDetails.GoldColor,
        AttemptResult.RedAlert => MissionUi.Green,
        _ => ImGui.GetStyle().Colors[(int)ImGuiCol.TextDisabled],
    };

    private static string FormatTime(double seconds)
    {
        var time = TimeSpan.FromSeconds(seconds);
        return time.TotalHours >= 1 ? $"{(int)time.TotalHours}:{time:mm\\:ss}" : $"{time:mm\\:ss}";
    }

    private static string Ago(DateTime when)
    {
        var ago = DateTime.UtcNow - when;
        return ago.TotalMinutes < 1 ? "Just now"
            : ago.TotalHours < 1 ? $"{(int)ago.TotalMinutes}m ago"
            : ago.TotalDays < 1 ? $"{(int)ago.TotalHours}h ago"
            : $"{(int)ago.TotalDays}d ago";
    }
}
