using Dalamud.Interface;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using ICE.Utilities.Cosmic_Helper;
using ICE.Utility_Ex;
using System.Collections.Generic;

namespace ICE.Ui.MainUi.MissionPages;

/// <summary>
/// The Best missions tab on All Missions: what's worth farming on a planet, best one on top, and a button to add it. <br></br>
/// Only for looking + adding, being on this tab doesn't change what start does
/// </summary>
internal static class Best_Missions
{
    private static uint Planet;
    private static ClassKind? Kind;
    private static RateKind Rate = RateKind.Score;

    /// <summary>Who the add buttons are for. Crafters start with all of them, since it's the same mission for every class</summary>
    private static readonly HashSet<uint> AddFor = [.. CosmicHelper.SupportedJobs];

    private static List<BestEntry> AlwaysUp = new(), Sometimes = new(), Mastery = new(), NoNumber = new();
    private static (uint, ClassKind, RateKind, uint?, int, int) BuiltFrom;

    private static Dictionary<uint, MissionRow> Rows = new();

    private static uint SelectedId;
    private static bool SelectedShared;
    private static bool ScrollDetailsToTop;
    private static float topHeight = 100f; // From the last frame, so it gets taller when stuff wraps

    public static void Draw()
    {
        if (Planet == 0)
            Planet = MoonRegistery.TryGetMoon(Player.Territory.RowId, out _) ? Player.Territory.RowId : MoonRegistery.TerritoryIds.Last();
        var kind = Kind ??= BestMissions.KindOf(MissionData.Who.Job);
        Refresh(kind);

        My_Missions.AutoHeightPanel("##BestTop", ref topHeight, () => DrawPickers(kind));
        MissionUi.DrawSplit(size => DrawList(size, kind), DrawDetails, 0.5f);
    }

    private static void Refresh(ClassKind kind)
    {
        var job = ShownJob(kind);
        var source = (Planet, kind, Rate, job, MissionTimes.Version, CosmicInfo.Missions.Count);
        if (source == BuiltFrom)
            return;
        BuiltFrom = source;
        Rows = MissionData.Rows.ToDictionary(x => x.Id);

        var all = BestMissions.List(Planet, kind, Rate, job);
        var known = all.Where(x => x.Rate != null).ToList();
        AlwaysUp = known.Where(x => First(x) is var info && BestMissions.AlwaysUp(info) && !info.IsMaster).ToList();
        Mastery = known.Where(x => First(x).IsMaster).ToList();
        Sometimes = known.Where(x => !BestMissions.AlwaysUp(First(x))).ToList();
        NoNumber = all.Where(x => x.Rate == null && Gives(First(x)) > 0).OrderByDescending(x => Gives(First(x))).ToList();

        // Stays on the same mission if you only switched to a different class
        if (all.FirstOrDefault(x => x.Missions.Contains(SelectedId)) is { } selected)
            (SelectedId, SelectedShared) = (selected.Shown, selected.Shared);
        else if (all.Count > 0)
            Select(all[0].Shown, all[0].Shared);
    }

    private static CosmicInfo.MissionEntry First(BestEntry entry) => CosmicInfo.Missions[entry.Missions[0]];

    private static uint Gives(CosmicInfo.MissionEntry info) => Rate switch
    {
        RateKind.Score => info.RewardInfo.ClassScore,
        RateKind.Cosmocredits => info.RewardInfo.CosmoCredit,
        RateKind.PlanetCredits => info.RewardInfo.LunarCredit,
        _ => info.RewardInfo.DronebitReward,
    };

    private static void Select(uint missionId, bool shared)
    {
        SelectedId = missionId;
        SelectedShared = shared;
        ScrollDetailsToTop = true;
    }

    #region What to show

    private static void DrawPickers(ClassKind kind)
    {
        ImGui.AlignTextToFramePadding();
        ImGui.TextDisabled("Planet");
        foreach (var moon in MoonRegistery.All)
        {
            if (Choice(moon.DisplayName, Planet == moon.TerritoryId))
                Planet = moon.TerritoryId;
        }

        ImGui.AlignTextToFramePadding();
        ImGui.TextDisabled("Classes");
        foreach (var option in Enum.GetValues<ClassKind>())
        {
            if (Choice(option == ClassKind.Gatherers ? "Miner + Botanist" : option.ToString(), kind == option))
                Kind = option;
        }

        ImGui.AlignTextToFramePadding();
        ImGui.TextDisabled("Best for");
        foreach (var option in Enum.GetValues<RateKind>())
        {
            if (Choice(KindName(option), Rate == option))
                Rate = option;
        }

        DrawAddFor(kind);
        DrawShare();
    }

    private static bool Choice(string label, bool on)
    {
        var value = on;
        return MissionUi.Chip(label, ref value) && !on;
    }

    private static string KindName(RateKind kind) => kind switch
    {
        RateKind.PlanetCredits => "Planet credits",
        _ => kind.ToString(),
    };

    private static List<uint> JobsOf(ClassKind kind) => CosmicHelper.SupportedJobs.Where(x => BestMissions.KindOf(x) == kind).ToList();

    private static void DrawAddFor(ClassKind kind)
    {
        var jobs = JobsOf(kind);
        if (jobs.Count < 2)
            return;

        ImGui.AlignTextToFramePadding();
        ImGui.TextDisabled("Add for");
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("The + in front of a mission adds it for all of the classes that are on here.\n" +
                "For crafters the numbers go by the class you're on, or the only one that's on here. If that's not one of these, then it's all of them together");

        var all = jobs.All(AddFor.Contains);
        MissionUi.NextItem(MissionUi.ButtonWidth("None"));
        if (ImGui.Button(all ? "None###AddForAll" : "All###AddForAll"))
        {
            if (all) AddFor.ExceptWith(jobs);
            else AddFor.UnionWith(jobs);
        }

        var size = new Vector2(ImGui.GetFrameHeight());
        foreach (var job in jobs)
        {
            if (!CosmicHelper.ClassInfoDict.TryGetValue(job, out var info))
                continue;

            MissionUi.NextItem(size.X + 4f);
            if (IceGui.ImageButton(info.JobIcon.GetWrapOrEmpty(), $"AddFor{job}", size, AddFor.Contains(job)) && !AddFor.Remove(job))
                AddFor.Add(job);
            if (ImGui.IsItemHovered())
                ImGui.SetTooltip(info.JobName);
        }
    }

    private static void DrawShare()
    {
        MissionUi.NextItem(MissionUi.ButtonWidth("Share times"));
        if (ImGui.Button("Share times"))
            ImGui.OpenPopup("##ShareTimes");

        using var popup = ImRaii.Popup("##ShareTimes");
        if (!popup.Success)
            return;

        if (ImGui.Button("Copy my times"))
        {
            if (MissionTimes.Export() is { } export)
            {
                ImGui.SetClipboardText(export.Text);
                Notify.Success($"Copied {export.Count:N0} times");
            }
            else
            {
                Notify.Error("You don't have any times yet, do a couple of missions first");
            }
        }
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("Copies how long every mission takes you, so someone else can import it.\nIt has the mission, the turnin, the amount of runs, the time, and your gear stats. Nothing about your character");

#if DEBUG
        if (ImGui.Button("Save my times to the plugin"))
        {
            var (saved, result) = MissionTimes.SaveToPlugin();
            if (saved) Notify.Success(result);
            else Notify.Error(result);
        }
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("Debug build only. Swaps out Resources/MissionTimes.txt for your times right now, so everyone gets them with the next build.\nPress it again whenever you want to update them");
#endif

        if (ImGui.Button("Import from clipboard"))
        {
            var (worked, message) = MissionTimes.Import(ImGui.GetClipboardText() ?? "");
            if (worked) Notify.Success(message);
            else Notify.Error(message);
        }
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("Only used for the missions that you don't have enough runs on yourself. It never changes your own times.\nIf you're updating the times of someone, clear the old ones first. Otherwise their runs count twice");

        using (ImRaii.Disabled(C.Imported_Times.Count == 0 || !ImGui.GetIO().KeyCtrl))
        {
            if (ImGui.Button($"Clear imported ({C.Imported_Times.Count})###ClearImported"))
                MissionTimes.ClearImported();
        }
        if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            ImGui.SetTooltip("Hold ctrl to clear everything that you've imported. Your own times stay");
    }

    #endregion

    #region List + details

    private static void DrawList(Vector2 size, ClassKind kind)
    {
        using var panel = ImRaii.Child("##BestList", size, true);
        if (!panel.Success)
            return;

        // Whichever one has the best mission in it goes first
        var sections = new (string Title, List<BestEntry> Entries)[] { ("Any time (might take some rerolls)", AlwaysUp), ("Tool Mastery", Mastery), ("Weather, timed, sequence + red alerts", Sometimes) }
            .Where(x => x.Entries.Count > 0).OrderByDescending(x => x.Entries[0].Rate!.Of(Rate)).ToList();

        if (sections.Count == 0)
            ImGui.TextWrapped("There's no times for any of these yet. Do a couple of them, import some, or add a \"Mission times\" goal and it'll do that for you.");
        foreach (var (title, entries) in sections)
        {
            Theme_Colors.HeaderText(title);
            foreach (var entry in entries)
                DrawEntry(entry, kind);
            ImGui.Spacing();
        }

        if (NoNumber.Count == 0 || !ImGui.CollapsingHeader($"No times yet ({NoNumber.Count})###NoTimes"))
            return;
        ImGui.TextDisabled("Sorted by what they give in total");
        foreach (var entry in NoNumber)
            DrawEntry(entry, kind);
    }

    private static void DrawEntry(BestEntry entry, ClassKind kind)
    {
        using var id = ImRaii.PushId((int)entry.Missions[0]);
        var height = ImGui.GetFrameHeight();
        if (!Rows.TryGetValue(entry.Shown, out var row))
            return;

        DrawAdd(entry, kind, height);
        ImGui.SameLine(0, 4f * ImGuiHelpers.GlobalScale);

        var value = entry.Rate is { } rate
            ? new RowValue($"{rate.Of(Rate):N0}/min", rate.Solid ? MissionUi.Green : null, Goal: MissionUi.RateText(rate), Tags: BestMissions.Tags(entry.Shown, entry.Shared))
            : new RowValue($"{Gives(row.Info):N0}");
        if (MissionUi.DrawRow(row, value, entry.Missions.Contains(SelectedId), height, RowButton.None))
            Select(entry.Shown, entry.Shared);
    }

    /// <summary>The class that the numbers are for: the only one that's picked, or otherwise the one that you're on. Null = all of them together</summary>
    private static uint? ShownJob(ClassKind kind)
    {
        // MIN and BTN have their own rows
        if (kind != ClassKind.Crafters)
            return null;

        var picked = JobsOf(kind).Where(AddFor.Contains).ToList();
        return picked.Count == 1 ? picked[0] : picked.Contains(MissionData.Who.Job) ? MissionData.Who.Job : null;
    }

    private static void DrawAdd(BestEntry entry, ClassKind kind, float height)
    {
        // There's nothing to pick if it's only for one class
        var jobs = JobsOf(kind);
        var missions = entry.Missions.Where(x => jobs.Count < 2 || CosmicInfo.Missions[x].Jobs.Any(y => jobs.Contains(y) && AddFor.Contains(y))).ToList();
        var added = missions.Count(MissionData.IsAdded);
        var all = missions.Count > 0 && added == missions.Count;

        var classes = string.Join(", ", missions.SelectMany(x => CosmicInfo.Missions[x].Jobs).Where(jobs.Contains).Distinct().Select(CosmicHelper.GetJobName));
        var tooltip = missions.Count == 0 ? "Turn on a class for this one up at \"Add for\" first"
            : all ? $"Added for {classes}, click to remove it"
            : $"Add to your missions for {classes}{(added > 0 ? $"\n{added} of {missions.Count} are added already" : "")}";
        if (!MissionUi.AddButton("##addAll", height, all, tooltip) || missions.Count == 0)
            return;

        if (!all)
        {
            MissionData.AddAll(missions);
            return;
        }
        foreach (var missionId in missions)
            MissionData.SetAdded(missionId, false);
    }

    private static void DrawDetails()
    {
        using var panel = ImRaii.Child("##BestDetails", Vector2.Zero, true);
        if (!panel.Success)
            return;

        if (ScrollDetailsToTop)
        {
            ScrollDetailsToTop = false;
            ImGui.SetScrollY(0);
        }
        MissionDetails.Draw(SelectedId, x => Select(x, false), SelectedShared);
    }

    #endregion
}
