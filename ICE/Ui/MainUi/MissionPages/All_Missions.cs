using Dalamud.Interface;
using Dalamud.Interface.Textures.TextureWraps;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using ICE.Utilities.Cosmic_Helper;
using ICE.Utility_Ex;
using System.Collections.Generic;
using System.Reflection;

namespace ICE.Ui.MainUi.MissionPages;

/// <summary>
/// Every mission there is. Filters on top, list on the left, everything about the selected mission on the right. <br></br>
/// (Details go below the list when the window is narrow.) The filters here only last until the plugin reloads,
/// except for planet + class since those are shared with the overlay. <br></br>
/// Best missions + the history have their own tabs in here
/// </summary>
internal static class All_Missions
{
    private enum SortMode
    {
        UpSoonest, Rank, Name, Id,
        NeededXp, Xp1, Xp2, Xp3, Xp4, Xp5, Xp6, Xp7,
        ClassScore, Cosmocredits, PlanetaryCredits, Dronebits, Tokens,
        ScorePerMinute, AverageTime,
        Goal, Completion,
    }

    private enum MissionType { RedAlert, Weather, Sequence, Timed, Master, A, B, C, D }

    // ---- Filters ----
    private static string Search = string.Empty;
    private static readonly HashSet<MissionType> Types = new(); // Empty = all of them
    private static bool OnlyUpNow;
    private static bool OnlyMyLevel;
    private static bool OnlyNeededXp;
    private static bool OnlySequence;
    private static bool OnlyNotGolded;
    private static bool OnlyNotCompleted;
    private static bool OnlyTokens;
    private static bool OnlyUnlocks;
    private static bool OnlyLocked;
    private static bool OnlyGoodScore;
    private static bool HideAdded;
    private static SortMode Sort = SortMode.UpSoonest;

    // From the expedition log. Only for this page, that way the planets + class you picked yourself (and the overlay) stay how they were
    private static ItemFilter? OnlyPlanet;
    private static JobFilter? OnlyClass;
    private static ItemFilter Planets => OnlyPlanet ?? C.ItemFilter;
    private static JobFilter Classes => OnlyClass ?? C.JobFilter;

    // ---- What's being shown ----
    private static List<(MissionRow Row, RowValue Value)> Filtered = new();
    private static (ItemFilter Planets, JobFilter Jobs, uint Job, int Added) BuiltFrom;
    private static bool Dirty = true;
    private static int CanAddCount;
    private static int UndoCount;
    private static long NextRefresh;

    private static uint SelectedId;
    private static bool ScrollToSelected;
    private static bool ScrollDetailsToTop;

    private enum Tab { All, Best, History }
    private static Tab Current;
    private static bool OpenList;

    /// <summary>Goes back to the list, in case you were on one of the other tabs</summary>
    public static void ShowList() => OpenList = true;

    /// <summary>The list with only what you still need to do for this class on this planet</summary>
    /// <param name="completed">Leaves out everything that you've done at least once, instead of only the golds</param>
    public static void ShowLeft(uint job, uint planet, bool completed)
    {
        ClearFilters();
        if (MoonRegistery.TryGetMoon(planet, out var moon))
            OnlyPlanet = (C.ItemFilter & ~MoonRegistery.All.Aggregate(ItemFilter.NoItems, (flags, x) => flags | x.PlanetFilter)) | moon.PlanetFilter;
        if (CosmicHelper.ClassInfoDict.TryGetValue(job, out var jobInfo))
            OnlyClass = jobInfo.JobFlag;
        OnlyNotCompleted = completed;
        OnlyNotGolded = !completed;
        SelectedId = 0; // So it picks the first one of the new list
        ShowList();
    }

    /// <summary>Opens the details of this one, even if the filters are hiding it from the list</summary>
    public static void ShowMission(uint missionId)
    {
        Select(missionId, true);
        ShowList();
    }

    public static void Draw()
    {
        using var colors = Theme_Colors.PushChildBg();

        MissionData.Refresh();
        if (MissionData.Rows.Count == 0)
        {
            ImGui.TextDisabled("Loading missions...");
            return;
        }

#if DEBUG
        MissionPreview.DrawBar();
#endif
        DrawTabs();
        switch (Current)
        {
            case Tab.Best:
                Best_Missions.Draw();
                break;
            case Tab.History:
                Mission_History.Draw();
                break;
            default:
                DrawFilterPanel();
                RefreshFiltered();
                DrawBody();
                break;
        }
    }

    // Only the tabs themselves. What's in them gets drawn after, otherwise the ids change and everyone loses their saved column widths
    private static void DrawTabs()
    {
        using var tabs = ImRaii.TabBar("##AllMissionsTabs");
        if (!tabs.Success)
            return;

        DrawTab(Tab.All, "All", OpenList);
        DrawTab(Tab.Best, "Best missions");
        DrawTab(Tab.History, "History");
        OpenList = false;

        static void DrawTab(Tab tab, string name, bool open = false)
        {
            using var item = ImRaii.TabItem($"{name}###{tab}", open ? ImGuiTabItemFlags.SetSelected : ImGuiTabItemFlags.None);
            if (item.Success)
                Current = tab;
        }
    }

    #region Filtering + sorting

    private static void RefreshFiltered()
    {
        var source = (Planets, Classes, MissionData.Who.Job, MissionData.AddedVersion);
        var now = Environment.TickCount64;
        if (!Dirty && source == BuiltFrom && now < NextRefresh)
            return;

        // Countdowns, board, and completion all change on their own. The averages have to go through all of your runs though, so not doing that every second
        NextRefresh = now + (Sort is SortMode.ScorePerMinute or SortMode.AverageTime ? 5000 : 1000);
        BuiltFrom = source;
        Dirty = false;

        var query = Search.Trim();
        var rows = MissionData.Rows.Where(x => PassesFilters(x, query)).ToList();

        IEnumerable<MissionRow> sorted = Sort switch
        {
            SortMode.UpSoonest => rows
                .Select(x => (Row: x, Window: MissionData.GetWindow(x.Info)))
                .OrderBy(x => WindowRank(x.Row, x.Window))
                .ThenBy(x => x.Window.Remaining ?? TimeSpan.MaxValue)
                .ThenByDescending(x => TypeOrder(x.Row.Info))
                .Select(x => x.Row),
            SortMode.Rank => rows.OrderByDescending(x => TypeOrder(x.Info)).ThenBy(x => x.Info.Name),
            SortMode.Name => rows.OrderBy(x => x.Info.Name),
            SortMode.Id => rows.OrderBy(x => x.Id),
            SortMode.Goal => rows
                .OrderByDescending(x => MissionUi.HasGoal(x.Info)) // The ones on auto don't have one
                .ThenByDescending(x => C.MissionConfig.TryGetValue(x.Id, out var config) ? config.TurninGoal : default)
                .ThenBy(x => x.Info.Name),
            SortMode.Completion => rows.OrderBy(x => x.Info.CompletionStatus).ThenBy(x => x.Info.Name),
            SortMode.AverageTime => rows
                .Select(x => (Row: x, Time: MissionData.AverageTime(x.Id)))
                .OrderBy(x => x.Time <= 0) // Never done it = at the bottom
                .ThenBy(x => x.Time)
                .Select(x => x.Row),
            _ => rows
                .Select(x => (Row: x, Amount: SortAmount(x.Info)))
                .OrderByDescending(x => x.Amount)
                .ThenBy(x => x.Row.Info.Name)
                .Select(x => x.Row),
        };
        Filtered = sorted.Select(x => (x, GetValue(x) with { Tags = BestMissions.Tags(x.Id) })).ToList();
        CanAddCount = Filtered.Count(x => MissionData.CanAdd(x.Row.Id));
        UndoCount = MissionData.UndoCount;

        if (SelectedId == 0 && Filtered.Count > 0)
            Select(Filtered[0].Row.Id, false);
    }

    private static bool PassesFilters(MissionRow row, string query)
    {
        var info = row.Info;
        return MoonRegistery.ItemFilterIncludesTerritory(Planets, info.MapInfo.TerritoryId)
            && info.Jobs.Any(job => CosmicHelper.ClassInfoDict.TryGetValue(job, out var jobInfo) && Classes.HasFlag(jobInfo.JobFlag))
            && (query.Length == 0 || row.SearchText.Contains(query, StringComparison.OrdinalIgnoreCase))
            && (Types.Count == 0 || Types.Any(x => IsType(info, x)))
            && (!OnlyMyLevel || MissionData.HighEnoughLevel(info))
            && (!OnlySequence || IsPartOfSequence(info))
            && (!OnlyNotGolded || info.CompletionStatus != CosmicHelper.Status.Gold)
            && (!OnlyNotCompleted || info.CompletionStatus == CosmicHelper.Status.None)
            && (!OnlyTokens || info.RewardInfo.TokenItemAmount > 0)
            && (!OnlyUnlocks || MissionData.UnlocksSomething(row.Id))
            && (!OnlyLocked || info.MissionUnlock.Count > 0)
            && (!OnlyGoodScore || BestMissions.IsGood(row.Id))
            && (!HideAdded || !MissionData.IsAdded(row.Id))
            && (!OnlyNeededXp || MissionData.NeededXpScore(info) > 0)
            && (!OnlyUpNow || IsUpNow(row));
    }

    // Red alerts don't have a schedule, so those only count as up if they're on the board
    private static bool IsUpNow(MissionRow row)
        => MissionData.GetWindow(row.Info).IsUp || (row.Info.IsCritical && MissionData.IsOnBoard(row.Id));

    private static bool IsPartOfSequence(CosmicInfo.MissionEntry info)
        => info.IsSequence || info.SequenceMissions_Previous.Count > 0 || info.SequenceMissions_Next.Count > 0;

    private static bool IsType(CosmicInfo.MissionEntry info, MissionType type)
    {
        // A weather mission still has a rank, but if you're looking for A ranks you want the normal ones
        var normal = !info.IsProvisional && !info.IsCritical && !info.IsMaster;
        return type switch
        {
            MissionType.RedAlert => info.IsCritical,
            MissionType.Weather => info.IsWeather,
            MissionType.Sequence => info.IsSequence,
            MissionType.Timed => info.IsTimed,
            MissionType.Master => info.IsMaster,
            MissionType.A => normal && info.ARank,
            MissionType.B => normal && info.BRank,
            MissionType.C => normal && info.CRank,
            MissionType.D => normal && info.Drank,
            _ => false,
        };
    }

    // Up now -> opening soonest -> weather that isn't coming any time soon -> everything that doesn't have a window
    internal static int WindowRank(MissionRow row, MissionWindow window)
    {
        if (window.IsUp || IsUpNow(row)) return 0;
        if (!window.HasWindow) return 3;
        return window.Remaining == null ? 2 : 1;
    }

    internal static int TypeOrder(CosmicInfo.MissionEntry info)
    {
        if (info.IsCritical) return 10;
        if (info.IsWeather) return 9;
        if (info.IsTimed) return 8;
        if (info.IsSequence) return 7;
        return (int)info.Rank;
    }

    private static double SortAmount(CosmicInfo.MissionEntry info) => Sort switch
    {
        SortMode.NeededXp => MissionData.NeededXpScore(info),
        SortMode.ClassScore => info.RewardInfo.ClassScore,
        SortMode.Cosmocredits => info.RewardInfo.CosmoCredit,
        SortMode.PlanetaryCredits => info.RewardInfo.LunarCredit,
        SortMode.Dronebits => info.RewardInfo.DronebitReward,
        SortMode.Tokens => info.RewardInfo.TokenItemAmount,
        SortMode.ScorePerMinute => MissionData.ScorePerMinute(info),
        _ => XpTier(Sort) is { } tier ? info.RewardInfo.RelicXpInfo.GetValueOrDefault(tier) : 0,
    };

    /// <summary>1-7 if it's sorting by a specific kind of tool xp</summary>
    private static int? XpTier(SortMode mode)
        => mode is >= SortMode.Xp1 and <= SortMode.Xp7 ? mode - SortMode.Xp1 + 1 : null;

    /// <summary>What goes on the right side of the row. Always whatever you're sorting by, so the order makes sense</summary>
    private static RowValue GetValue(MissionRow row)
    {
        var info = row.Info;
        switch (Sort)
        {
            case SortMode.UpSoonest:
            case SortMode.Name:
                return info.IsCritical && MissionData.IsOnBoard(row.Id) ? new("Up", MissionUi.Green) : MissionUi.WindowValue(info);
            case SortMode.Rank:
                return new(MissionUi.TypeName(info));
            case SortMode.Id:
                return new($"{row.Id}");
            case SortMode.Goal:
                return new(C.MissionConfig.TryGetValue(row.Id, out var config) ? MissionUi.GoalName(info, config) : "-");
            case SortMode.Completion:
                return info.CompletionStatus switch
                {
                    CosmicHelper.Status.Gold => new("Gold", MissionUi.Orange),
                    CosmicHelper.Status.Completed => new("Completed", MissionUi.Green),
                    _ => new("Not completed"),
                };
            case SortMode.NeededXp:
                return new(string.Empty, Pills: MissionUi.GetXp(info));
            case SortMode.AverageTime:
                var time = MissionData.AverageTime(row.Id);
                return new(time > 0 ? $"{TimeSpan.FromSeconds(time):mm\\:ss}" : "-");
            case SortMode.ScorePerMinute:
                var score = MissionData.ScorePerMinute(info);
                return new(score > 0 ? $"{score:N2}" : "-");
        }

        if (XpTier(Sort) is { } tier)
            return new(string.Empty, Pills: MissionUi.GetXp(info).Where(x => x.Key == tier).ToList());

        var amount = SortAmount(info);
        return new(amount > 0 ? $"{amount:N0}" : "-");
    }

    private static void Select(uint missionId, bool scroll)
    {
        SelectedId = missionId;
        ScrollToSelected = scroll;
        ScrollDetailsToTop = true;
        Window_ExternalDetails.SelectedMission = missionId;
    }

    #endregion

    #region Filters

    private static float filterHeight = 100f;

    private static void DrawFilterPanel()
    {
        // Height is from the last frame, so the panel gets taller when the chips wrap
        using var panel = ImRaii.Child("##MissionFilters", new Vector2(0, filterHeight), true, ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse);
        if (!panel.Success)
            return;

        DrawFilters();
        filterHeight = ImGui.GetCursorPosY() - ImGui.GetStyle().ItemSpacing.Y + ImGui.GetStyle().WindowPadding.Y;
    }

    private static void DrawFilters()
    {
        var scale = ImGuiHelpers.GlobalScale;

        ImGui.SetNextItemWidth(MathF.Min(220f * scale, ImGui.GetContentRegionAvail().X));
        Dirty |= ImGui.InputTextWithHint("##MissionSearch", "Search name, ID, item...", ref Search, 64);

        DrawPlanetPicker();
        DrawClassPicker();

        var all = Types.Count == 0;
        if (MissionUi.Chip("All", ref all))
        {
            Types.Clear();
            Dirty = true;
        }
        TypeChip("Red Alert", MissionType.RedAlert);
        TypeChip("Weather", MissionType.Weather);
        TypeChip("Sequence", MissionType.Sequence);
        TypeChip("Timed", MissionType.Timed);
        TypeChip("Master", MissionType.Master);
        TypeChip("A", MissionType.A);
        TypeChip("B", MissionType.B);
        TypeChip("C", MissionType.C);
        TypeChip("D", MissionType.D);

        // Second line narrows it down. If there's multiple on, it has to match all of them
        ImGui.AlignTextToFramePadding();
        Theme_Colors.HeaderText("Only");
        OnlyChip("Up now", ref OnlyUpNow, "Weather + timed missions that are open right now (on any planet), and red alerts that are on your board");
        OnlyChip("My level", ref OnlyMyLevel, "Missions that you're high enough level for");
        OnlyChip("XP I need", ref OnlyNeededXp, "Gives tool xp that you still need.\nCan only tell while you're on one of the planets");
        OnlyChip("Has a sequence", ref OnlySequence, "Part of a chain of missions");
        OnlyChip("Not golded", ref OnlyNotGolded);
        OnlyChip("Not completed", ref OnlyNotCompleted);
        OnlyChip("Gives tokens", ref OnlyTokens, "Gives tokens for the mount");
        OnlyChip("Unlocks something", ref OnlyUnlocks, "Getting gold on it is needed for a different mission");
        OnlyChip("Needs unlocked", ref OnlyLocked, "Needs gold on a different mission before you can do it");
        OnlyChip("Good for farming", ref OnlyGoodScore, "The ones that give a lot of score per minute, or that are the best at something.\nThere's more about these on the Best missions tab");
        OnlyChip("Not added", ref HideAdded, "Hides the ones that are already in your missions");

        if (AnyFilterOn())
        {
            MissionUi.NextItem(MissionUi.ButtonWidth("Clear filters"));
            if (ImGui.Button("Clear filters"))
                ClearFilters();
        }
    }

    private static void DrawPlanetPicker()
    {
        var picked = MoonRegistery.All.Where(x => Planets.HasFlag(x.PlanetFilter)).ToList();
        var preview = PickerPreview(picked.Select(x => x.DisplayName).ToList(), MoonRegistery.All.Length, "planets");
        var previewIcon = picked.Count == 1 ? PlanetIcon(picked[0]) : null;

        var frame = NextPicker(150f);
        using var combo = ImRaii.Combo("##PlanetPicker", previewIcon == null ? preview : MissionUi.IconSpace() + preview, ImGuiComboFlags.HeightLargest);
        frame.PaintIcon(previewIcon);
        if (!combo.Success)
            return;

        var follow = C.AutoSelectMoon && OnlyPlanet == null;
        if (ImGui.Checkbox("Current planet", ref follow))
        {
            C.AutoSelectMoon = follow;
            OnlyPlanet = null;
            C.SaveDebounced();
        }
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("Always switches to the planet that you're on.\nPicking one yourself turns this off");
        ImGui.Separator();

        var everything = MoonRegistery.All.Aggregate(ItemFilter.NoItems, (flags, x) => flags | x.PlanetFilter);
        foreach (var moon in MoonRegistery.All)
        {
            switch (PickerRow(moon.DisplayName, PlanetIcon(moon).Handle, Planets.HasFlag(moon.PlanetFilter)))
            {
                case Pick.Toggle: SetPlanets(Planets ^ moon.PlanetFilter); break;
                case Pick.Only: SetPlanets((Planets & ~everything) | moon.PlanetFilter); break;
            }
        }

        if (ImGui.Button("Show all"))
            SetPlanets(Planets | everything);
    }

    private static void DrawClassPicker()
    {
        var picked = CosmicHelper.ClassInfoDict.Where(x => Classes.HasFlag(x.Value.JobFlag)).Select(x => x.Key).ToList();
        var preview = PickerPreview(picked.Select(CosmicHelper.GetJobName).ToList(), CosmicHelper.ClassInfoDict.Count, "classes");
        var previewIcon = picked.Count == 1 ? CosmicHelper.ClassInfoDict[picked[0]].JobIcon.GetWrapOrEmpty() : null;

        var frame = NextPicker(150f);
        using var combo = ImRaii.Combo("##ClassPicker", previewIcon == null ? preview : MissionUi.IconSpace() + preview, ImGuiComboFlags.HeightLargest);
        frame.PaintIcon(previewIcon);
        if (!combo.Success)
            return;

        var follow = C.AutoPickCurrentJob && OnlyClass == null;
        if (ImGui.Checkbox("Current class", ref follow))
        {
            C.AutoPickCurrentJob = follow;
            OnlyClass = null;
            C.SaveDebounced();
        }
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("Always switches to the class that you're on.\nPicking one yourself turns this off");
        ImGui.Separator();

        foreach (var (jobId, job) in CosmicHelper.ClassInfoDict)
        {
            switch (PickerRow(CosmicHelper.GetJobName(jobId), job.JobIcon.GetWrapOrEmpty().Handle, Classes.HasFlag(job.JobFlag)))
            {
                case Pick.Toggle: SetClasses(Classes ^ job.JobFlag); break;
                case Pick.Only: SetClasses(job.JobFlag); break;
            }
        }

        if (ImGui.Button("Show all"))
            SetClasses(CosmicHelper.ClassInfoDict.Values.Aggregate(JobFilter.None, (flags, x) => flags | x.JobFlag));
    }

    private enum Pick { None, Toggle, Only }

    private static IDalamudTextureWrap PlanetIcon(CosmicMoonDefinition moon)
        => Svc.Texture.GetFromManifestResource(Assembly.GetExecutingAssembly(), moon.IconResource).GetWrapOrEmpty();

    /// <summary>Where the dropdown is at. The preview can only be text, so the icon gets painted on top of it after</summary>
    private readonly record struct PickerFrame(ImDrawListPtr Draw, Vector2 Pos)
    {
        public void PaintIcon(IDalamudTextureWrap? icon)
        {
            if (icon == null)
                return;

            var inset = 2f * ImGuiHelpers.GlobalScale;
            var size = ImGui.GetFrameHeight() - inset * 2;
            var min = Pos + new Vector2(ImGui.GetStyle().FramePadding.X, inset);
            Draw.AddImage(icon.Handle, min, min + new Vector2(size));
        }
    }

    private static PickerFrame NextPicker(float width)
    {
        width *= ImGuiHelpers.GlobalScale;
        MissionUi.NextItem(width);
        ImGui.SetNextItemWidth(width);
        return new(ImGui.GetWindowDrawList(), ImGui.GetCursorScreenPos());
    }

    private static string PickerPreview(List<string> picked, int total, string plural)
        => picked.Count == total ? $"All {plural}"
         : picked.Count == 1 ? picked[0]
         : picked.Count == 0 ? $"No {plural}"
         : $"{picked.Count} {plural}";

    // Checkbox to have multiple on, and a button for when you only want the one
    private static Pick PickerRow(string name, ImTextureID icon, bool on)
    {
        using var id = ImRaii.PushId(name);

        ImGui.Image(icon, new Vector2(ImGui.GetFrameHeight()));
        ImGui.SameLine();
        var toggled = ImGui.Checkbox(name, ref on);
        ImGui.SameLine();
        var only = ImGui.SmallButton("Only");

        return only ? Pick.Only : toggled ? Pick.Toggle : Pick.None;
    }

    // Picking something yourself turns off the follow, otherwise it'd just get switched right back
    private static void SetPlanets(ItemFilter filter)
    {
        C.ItemFilter = filter;
        OnlyPlanet = null;
        C.AutoSelectMoon = false;
        C.SaveDebounced();
    }

    private static void SetClasses(JobFilter filter)
    {
        C.JobFilter = filter;
        OnlyClass = null;
        C.AutoPickCurrentJob = false;
        C.SaveDebounced();
    }

    private static void TypeChip(string label, MissionType type)
    {
        var on = Types.Contains(type);
        if (!MissionUi.Chip(label, ref on))
            return;

        if (on) Types.Add(type);
        else Types.Remove(type);
        Dirty = true;
    }

    private static void OnlyChip(string label, ref bool value, string? tooltip = null)
        => Dirty |= MissionUi.Chip(label, ref value, tooltip);

    private static bool AnyFilterOn()
        => Search.Length > 0 || Types.Count > 0 || OnlyUpNow || OnlyMyLevel || OnlyNeededXp || OnlySequence
        || OnlyNotGolded || OnlyNotCompleted || OnlyTokens || OnlyUnlocks || OnlyLocked || OnlyGoodScore || HideAdded
        || OnlyPlanet != null || OnlyClass != null;

    private static void ClearFilters()
    {
        Search = string.Empty;
        Types.Clear();
        OnlyUpNow = OnlyMyLevel = OnlyNeededXp = OnlySequence = OnlyNotGolded = OnlyNotCompleted = OnlyTokens = OnlyUnlocks = OnlyLocked = OnlyGoodScore = HideAdded = false;
        OnlyPlanet = null;
        OnlyClass = null;
        Dirty = true;
    }

    #endregion

    #region List + details

    private static void DrawBody() => MissionUi.DrawSplit(DrawList, DrawDetails, 0.42f);

    private static void DrawDetails()
    {
        using var panel = ImRaii.Child("##MissionDetails", Vector2.Zero, true);
        if (!panel.Success)
            return;

        if (ScrollDetailsToTop)
        {
            ScrollDetailsToTop = false;
            ImGui.SetScrollY(0);
        }
        MissionDetails.Draw(SelectedId, id => Select(id, true));
    }

    private static void DrawList(Vector2 size)
    {
        using var panel = ImRaii.Child("##MissionListPanel", size, true);
        if (!panel.Success)
            return;

        // Only there when you're sorting by tool xp, so you know what you're even looking for
        if (Sort == SortMode.NeededXp || XpTier(Sort) != null)
            MissionUi.DrawStillNeeded();

        var spacing = ImGui.GetStyle().ItemSpacing.Y;
        var footer = ImGui.GetFrameHeightWithSpacing() + ImGui.GetTextLineHeightWithSpacing() + spacing;
        using (var list = ImRaii.Child("##MissionList", new Vector2(0, -footer)))
        {
            if (list.Success)
                DrawRows();
        }

        ImGui.Separator();
        ImGui.AlignTextToFramePadding();
        DrawCountAndAddAll();
        DrawSort();

        IceGui.Icon(FontAwesomeIcon.Eye, MissionUi.BoardColor);
        ImGui.SameLine();
        var legend = MissionData.CanSeeBoard ? "= on your mission board right now" : "= on your mission board (can't see the board right now)";
        var fits = ImGui.CalcTextSize(legend).X <= ImGui.GetContentRegionAvail().X;
        ImGui.TextDisabled(fits ? legend : MissionData.CanSeeBoard ? "= on your board" : "= on your board (can't see it)");
        if (!fits && ImGui.IsItemHovered())
            ImGui.SetTooltip(legend);
    }

    // Has to stay on one line together with the sorting, so it uses shorter text if the list is too narrow
    private static void DrawCountAndAddAll()
    {
        var style = ImGui.GetStyle();
        var room = ImGui.GetContentRegionAvail().X - 80f * ImGuiHelpers.GlobalScale - 10f; // The least that sorting needs
        var count = $"{Filtered.Count:N0} of {MissionData.Rows.Count:N0}";
        var add = $"Add all ({CanAddCount:N0})";
        var undoWidth = UndoCount > 0 ? MissionUi.IconSize.X + style.ItemSpacing.X : 0f;

        float Width() => ImGui.CalcTextSize(count).X + style.ItemSpacing.X + MissionUi.ButtonWidth(add) + undoWidth;
        if (Width() > room)
            add = $"+{CanAddCount:N0}";
        if (Width() > room)
            count = $"{Filtered.Count:N0}";

        ImGui.TextDisabled(count);
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip($"Showing {Filtered.Count:N0} of {MissionData.Rows.Count:N0} missions");

        ImGui.SameLine();
        using (ImRaii.Disabled(CanAddCount == 0))
        {
            if (ImGui.Button($"{add}###AddAll"))
                MissionData.AddAll(Filtered.Select(x => x.Row.Id));
        }
        if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
        {
            ImGui.SetTooltip(CanAddCount == 0 ? "Everything in this list is already added"
                : $"Adds all {CanAddCount:N0} missions in this list that aren't added yet, also the ones that you'd have to scroll to.\n" +
                    "If one is part of a sequence, the ones before it get added too (even if they're filtered out)");
        }

        if (UndoCount == 0)
            return;
        ImGui.SameLine();
        if (MissionUi.IconButton(FontAwesomeIcon.Undo, "Undo add all", $"Takes the {UndoCount:N0} missions from the last time back out. Leaves everything else alone"))
            MissionData.UndoAddAll();
    }

    private static void DrawSort()
    {
        var right = ImGui.GetContentRegionMax().X;
        var left = ImGui.GetItemRectMax().X - ImGui.GetWindowPos().X + 10f;
        var width = MathF.Max(80f * ImGuiHelpers.GlobalScale, MathF.Min(170f * ImGuiHelpers.GlobalScale, right - left));
        ImGui.SameLine(MathF.Max(left, right - width));
        ImGui.SetNextItemWidth(width);
        using var combo = ImRaii.Combo("##MissionSort", SortName(Sort), ImGuiComboFlags.HeightLargest);
        if (!combo.Success)
            return;

        foreach (var mode in Enum.GetValues<SortMode>())
        {
            if (!ImGui.Selectable(SortName(mode), mode == Sort))
                continue;

            Sort = mode;
            Dirty = true;
        }
    }

    private static string SortName(SortMode mode) => mode switch
    {
        SortMode.UpSoonest => "Up soonest",
        SortMode.Id => "Mission ID",
        SortMode.NeededXp => "Tool XP I need",
        SortMode.ClassScore => "Class score",
        SortMode.PlanetaryCredits => "Planetary credits",
        SortMode.Tokens => "Mount tokens",
        SortMode.ScorePerMinute => "Score per minute",
        SortMode.AverageTime => "Average time",
        SortMode.Goal => "Turn in goal",
        _ => XpTier(mode) is { } tier ? $"Tool XP: {CosmicHelper.ExpDictionary[tier]}" : mode.ToString(),
    };

    private static void DrawRows()
    {
        if (Filtered.Count == 0)
        {
            ImGui.TextWrapped("Nothing matches these filters. The planet and class dropdowns count too.");
            return;
        }

        var rowHeight = ImGui.GetFrameHeight();
        var lineHeight = rowHeight + ImGui.GetStyle().ItemSpacing.Y;

        if (ScrollToSelected)
        {
            ScrollToSelected = false;
            var index = Filtered.FindIndex(x => x.Row.Id == SelectedId);
            if (index >= 0)
                ImGui.SetScrollY(MathF.Max(0, index * lineHeight - ImGui.GetWindowHeight() * 0.5f));
        }

        var clipper = ImGui.ImGuiListClipper();
        clipper.Begin(Filtered.Count, lineHeight);
        while (clipper.Step())
        {
            for (var i = clipper.DisplayStart; i < clipper.DisplayEnd; i++)
            {
                var (row, value) = Filtered[i];
                if (MissionUi.DrawRow(row, value, row.Id == SelectedId, rowHeight))
                    Select(row.Id, false);
            }
        }
        clipper.End();
        clipper.Destroy();
    }

    #endregion
}
