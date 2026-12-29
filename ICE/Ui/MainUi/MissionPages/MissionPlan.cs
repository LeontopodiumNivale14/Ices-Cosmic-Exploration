using ICE.Scheduler;
using ICE.Scheduler.Tasks;
using ICE.Utilities.Cosmic_Helper;
using ICE.Utility_Ex;
using System.Collections.Generic;

namespace ICE.Ui.MainUi.MissionPages;

/// <summary>One of the priority groups on My Missions. No type = the group at the bottom that isn't in the priority</summary>
/// <param name="Collapsed">Folded up until you click on it</param>
/// <param name="Button">What's in front of the rows</param>
internal sealed record PlanGroup(MissionTypes? Type, string Title, string Status, List<(MissionRow Row, RowValue Value)> Rows, bool Collapsed = false, RowButton Button = RowButton.Remove);

/// <summary>What's on the "up next" strip. No mission id = there's nothing to point at, and the text says why</summary>
internal sealed record UpNext(string Title, string Text, uint MissionId = 0);

/// <summary>
/// Works out what the My Missions page says: what's next, and what every added mission is waiting on. <br></br>
/// All of the actual picking is in MissionOrder, same as what the scheduler runs. If something can't be known, then it needs to say that instead of guessing
/// </summary>
internal static class MissionPlan
{
    public static ModeSelect Mode { get; private set; }
    public static MissionPlayer Who { get; private set; } = MissionPlayer.Real(8);
    private static uint Job => Who.Job;
    public static bool UsesList { get; private set; }
    public static int AddedCount { get; private set; }
    public static UpNext Next { get; private set; } = new("Up next", string.Empty);
    public static List<PlanGroup> Groups { get; private set; } = new();

    private static (int Added, ModeSelect Mode, uint Job, uint Territory, bool OnlyEnabled) BuiltFrom;
    private static bool Dirty = true;
    private static long NextRefresh;

    public static void SetDirty() => Dirty = true;

    public static void Refresh()
    {
        // Agenda swaps the mode + class around by itself, so while that's going it's whatever goal it's on
        var running = SchedulerMain.State != IceState.Idle;
        var agenda = C.SelectedMode == ModeSelect.AgendaMode || Mission_Settings.RelicRun != null;
        Mode = running && agenda ? Mission_Settings.Mode : C.SelectedMode;
        Who = running ? MissionPlayer.Real(Mission_Settings.SelectedJob) : MissionData.Who;
        UsesList = MissionOrder.UsesAddedList(Mode);

        var source = (MissionData.AddedVersion, Mode, Job, Who.Territory, C.XPRelicOnlyEnabled);
        var now = Environment.TickCount64;
        if (!Dirty && source == BuiltFrom && now < NextRefresh)
            return;

        NextRefresh = now + 1000;
        BuiltFrom = source;
        Dirty = false;

        var added = MissionData.Rows.Where(x => MissionData.IsAdded(x.Id)).ToList();
        AddedCount = added.Count;

        var library = MissionOrder.BuildLibrary(Mode, Who);
        Next = GetUpNext(library, running);
        Groups = Mode == ModeSelect.LevelMode ? GetLevelingGroups(added)
            : Mode == ModeSelect.RelicMode ? GetRelicGroups(added, library)
            : UsesList ? GetGroups(added, library)
            : [new(null, "Added, but this mode doesn't use them", string.Empty, added.Select(x => (x, WithGoal(x, string.Empty))).ToList())];
    }

    #region Up next

    /// <summary>The basic tab only has the missions of whatever class it's on, which could be a different one if you've been clicking around in it</summary>
    private static bool StandardTabIsForJob
        => MissionData.Board.Basic.Count > 0
        && MissionData.Board.Basic.All(x => CosmicInfo.Missions.TryGetValue(x, out var info) && info.Jobs.Contains(Job));

    private static UpNext GetUpNext(Dictionary<Task_CheckMissions.MissionKind, List<uint>> library, bool running)
    {
        const string cantTell = "Can't tell what's next";

        if (Who.Pretend)
        {
            return library.All(x => x.Value.Count == 0) && Mode != ModeSelect.AgendaMode
                ? new("Nothing to run", "There's nothing that this class could run here, so it'd stop right away.")
                : new("Can't preview what's next", "The mission board is still your real one, so there's no telling what it'd grab. The list below is what it'd go for.");
        }

        if (CosmicHelper.CurrentLunarMission is var current && current != 0)
        {
            var reason = Mission_Settings.LastPick is { } last && last.MissionId == current
                ? last.Reason
                : "I didn't pick this one. It was either grabbed by hand, or before the plugin got loaded";
            return new("Running now", $"{reason}.", current);
        }

        if (!PlayerHelper.IsInCosmicZone())
            return new(cantTell, "You're not on one of the planets right now.");
        if (Mode == ModeSelect.AgendaMode)
            return new(cantTell, "It goes by your agenda, so it's whatever the first goal that isn't done yet needs.");
        if (!running && !CosmicHelper.ClassInfoDict.ContainsKey((uint)Player.Job))
            return new(cantTell, "You need to be on a crafter or gatherer.");
        if (library.All(x => x.Value.Count == 0))
            return new("Nothing to run", UsesList
                ? "None of your added missions can run on this planet with this class, so it'd stop right away."
                : "This mode doesn't have anything for this class on this planet, so it'd stop right away.");
        if (!MissionData.CanSeeBoard)
            return new(cantTell, "The game only shows what's available while the mission window is open. Open it, or just hit Start.");

        // These two go by the standard missions no matter what type it's checking
        var needsStandardTab = Mode is ModeSelect.RelicMode or ModeSelect.LevelMode;
        var skipped = new List<string>();
        var checkedTypes = new HashSet<MissionTypes>();

        foreach (var type in MissionOrder.CheckOrder())
        {
            if (!checkedTypes.Add(type))
                continue;

            // Relic never looks at the Tool Mastery tab
            if (Mode == ModeSelect.RelicMode && type == MissionTypes.ToolMastery)
                continue;

            if (type == MissionTypes.DroneSearch)
            {
                skipped.Add(MissionOrder.DroneSearchRuns(Who.Territory) ? "drone search goes first if there's one to find"
                    : C.Cosmodrone_Run ? "there's no drone search on this planet"
                    : "drone search is off");
                continue;
            }

            var missions = MissionOrder.InOrder(library, type, Mode);
            if (!MissionOrder.GetsChecked(type, missions))
            {
                skipped.Add($"there's no {TypeName(type)} missions to run");
                continue;
            }

            if ((needsStandardTab || (type == MissionTypes.Standard && missions.Count > 0)) && !StandardTabIsForJob)
                return new(cantTell, $"The mission window isn't on {CosmicHelper.GetJobName(Job)} right now, so I can't see those missions.{Skipped(skipped)}");

            if (type == MissionTypes.ToolMastery && !MissionData.CanSeeMastery)
            {
                skipped.Add("Tool Mastery can only be checked with the mission window open");
                continue;
            }

            if (Mode == ModeSelect.LevelMode && MissionOrder.MissingCollectablesQuest(missions))
                return new("It'd stop right away", "The leveling mission for your level needs collectables. Go to Foundation and complete \"Inscrutable Tastes\" first.");

            if (MissionOrder.Pick(type, missions, MissionData.Board, Mode, Who) is { } pick)
                return new("Up next", $"{pick.Reason}.{Skipped(skipped)}", pick.MissionId);

            skipped.Add(type == MissionTypes.Critical && MissionData.Board.Critical.Count == 0
                ? "no red alert is up"
                : $"none of the {TypeName(type)} missions it wants are available");
        }

        return new("Nothing's available yet", Task_CheckMissions.OnlySpecialsLeft(Mode, library)
            ? $"It'll wait for one of them to show up.{Skipped(skipped)}"
            : $"It'll reroll the standard missions until something shows up.{Skipped(skipped)}");
    }

    private static string Skipped(List<string> skipped)
        => skipped.Count == 0 ? string.Empty : $"\nAlready checked: {string.Join(", ", skipped)}.";

    #endregion

    #region Groups

    private static List<PlanGroup> GetGroups(List<MissionRow> added, Dictionary<Task_CheckMissions.MissionKind, List<uint>> library)
    {
        var rows = added.ToDictionary(x => x.Id);
        var groups = new List<PlanGroup>();

        foreach (var type in MissionOrder.CheckOrder().Distinct())
        {
            var missions = new List<(MissionRow, RowValue)>();
            foreach (var missionId in MissionOrder.InOrder(library, type, Mode))
            {
                if (rows.Remove(missionId, out var row))
                    missions.Add((row, GetState(row, type)));
            }
            groups.Add(new(type, Title(type), GetStatus(type, missions), missions));
        }

        // Whatever is left over didn't make it into any of those, so it's not going to run
        if (rows.Count > 0)
        {
            var leftover = added
                .Where(x => rows.ContainsKey(x.Id))
                .Select(x => (x, WithGoal(x, WhyItsLeftOut(x), MissionUi.Orange)))
                .ToList();
            groups.Add(new(null, "Won't run right now", $"{leftover.Count}", leftover));
        }
        return groups;
    }

    /// <summary>
    /// Everything that relic could use with your class on this planet, best tool xp first (same score that it picks with). <br></br>
    /// If it's only allowed to use your missions, then it's just the ones out of those. And if none of those work, it shows what would
    /// </summary>
    private static List<PlanGroup> GetRelicGroups(List<MissionRow> added, Dictionary<Task_CheckMissions.MissionKind, List<uint>> library)
    {
        var tool = CosmicHelper.SupportedJobs.Contains(Job) ? Who.Tool(Job) : null;
        if ((!Who.Pretend && !PlayerHelper.IsInCosmicZone()) || tool == null || tool.CurrentExp.Count == 0)
        {
            return [new(null, "Can't see your tool xp right now", "It shows up once you're on a planet", []),
                new(null, "Your added missions", $"{added.Count}", added.Select(x => (x, WithGoal(x, string.Empty))).ToList(), Collapsed: true)];
        }

        var needs = MissionOrder.RelicNeeds(tool).Needs;
        var allRows = MissionData.Rows.ToDictionary(x => x.Id);
        var button = UsesList ? RowButton.Remove : RowButton.Add;
        var used = new HashSet<uint>();
        var groups = new List<PlanGroup>();

        foreach (var type in MissionOrder.CheckOrder().Distinct().Where(x => x != MissionTypes.ToolMastery))
        {
            var missions = Best(library, type);
            used.UnionWith(missions.Select(x => x.Row.Id));

            // Weather/timed/sequence never get used here, so no point in having an empty spot for it
            if (missions.Count == 0 && type == MissionTypes.Provisional)
                continue;

            var status = type != MissionTypes.DroneSearch && missions.Count == 0 ? "Nothing that gives tool xp you need" : GetStatus(type, missions);
            groups.Add(new(type, Title(type), status, missions, Button: button));
        }

        if (!UsesList)
        {
            if (added.Count > 0)
                groups.Add(new(null, "Your added missions (not used right now)", $"{added.Count}", added.Select(x => (x, WithGoal(x, string.Empty))).ToList(), Collapsed: true));
            return groups;
        }

        if (used.Count == 0)
        {
            // Nothing in your list works, so here's what you could add
            var everything = MissionOrder.BuildLibrary(Mode, Who, false);
            var couldAdd = MissionOrder.CheckOrder().Distinct().Where(x => x != MissionTypes.ToolMastery).SelectMany(x => Best(everything, x)).ToList();
            groups = [new(null, couldAdd.Count > 0 ? "None of your missions work for this. These would, if you add them" : "Nothing on this planet gives tool xp that you need", $"{couldAdd.Count}", couldAdd, Button: RowButton.Add)];
        }

        var leftover = added.Where(x => !used.Contains(x.Id)).Select(x => (x, WithGoal(x, WhyRelicSkipsIt(x), MissionUi.Orange))).ToList();
        if (leftover.Count > 0)
            groups.Add(new(null, "Won't run right now", $"{leftover.Count}", leftover));
        return groups;

        List<(MissionRow Row, RowValue Value)> Best(Dictionary<Task_CheckMissions.MissionKind, List<uint>> from, MissionTypes type) => MissionOrder.InOrder(from, type, Mode)
            .Select(x => allRows[x])
            .Where(x => MissionOrder.GivesNeededXp(x.Info, needs))
            .OrderByDescending(x => MissionOrder.RelicScore(x.Info, needs))
            .Select(x => (x, GetRelicValue(x, needs)))
            .ToList();
    }

    // The eye already says if it's available, so this only needs the xp + if it's the one
    private static RowValue GetRelicValue(MissionRow row, Dictionary<int, float> needs)
    {
        var text = CosmicHelper.CurrentLunarMission == row.Id ? "Running now" : Next.MissionId == row.Id ? "Up next" : string.Empty;
        return new(text, MissionUi.Green, MissionUi.GetXp(row.Info), XpNeeds: needs);
    }

    private static string WhyRelicSkipsIt(MissionRow row)
        => row.Info.IsMaster ? "Relic skips these"
        : MissionOrder.WhyItCantRun(row.Id, row.Info, Mode, Who) ?? "No tool xp you need";

    /// <summary>Leveling picks for you, so this shows the ones it goes for with your class on this planet instead of what you've added</summary>
    private static List<PlanGroup> GetLevelingGroups(List<MissionRow> added)
    {
        var level = Who.Level(Job);
        var missions = MissionData.Rows
            .Where(x => CosmicHelper.QuickLevelList.Contains(x.Id) && x.Info.Jobs.Contains(Job) && x.Info.MapInfo.TerritoryId == Who.Territory)
            .OrderBy(x => x.Info.Level)
            .Select(x => (x, GetLevelingState(x, level)))
            .ToList();

        int[] tiers = [10, 50, 90];
        var missing = tiers.Where(x => missions.All(y => y.x.Info.Level != x)).Select(Bracket).ToList();
        var status = missions.Count == 0 ? "None on this planet"
            : missing.Count > 0 ? $"{CosmicHelper.GetJobName(Job)} Lv {level}, there's nothing for {string.Join(" or ", missing)} here"
            : $"{CosmicHelper.GetJobName(Job)} Lv {level}";

        List<PlanGroup> groups = [new(null, "Leveling missions", status, missions, Button: RowButton.None)];
        if (added.Count > 0)
            groups.Add(new(null, "Your added missions (not used in Leveling)", $"{added.Count}", added.Select(x => (x, WithGoal(x, string.Empty))).ToList(), Collapsed: true));
        return groups;
    }

    private static RowValue GetLevelingState(MissionRow row, int level)
    {
        RowValue state;
        if (MissionOrder.WhyItCantRun(row.Id, row.Info, Mode, Who) == null)
        {
            // This is the one for your level, so it should stand out even when it's not available
            state = GetState(row, MissionTypes.Standard);
            state = state with { Text = state.Color != null ? state.Text : state.Text.Length > 0 ? $"Your level: {state.Text}" : "Your level", Color = state.Color ?? MissionUi.BoardColor };
        }
        else
        {
            state = new(row.Info.Level > level ? $"From Lv {row.Info.Level}" : "Already past this");
        }
        return state with { Goal = Bracket((int)row.Info.Level) };
    }

    private static string Bracket(int tier) => tier switch
    {
        10 => "Lv 10-49",
        50 => "Lv 50-89",
        90 => "Lv 90+",
        _ => $"Lv {tier}",
    };

    private static string WhyItsLeftOut(MissionRow row)
        => MissionOrder.WhyItCantRun(row.Id, row.Info, Mode, Who)
        ?? (MissionOrder.TypeOf(row.Info) == null ? "Don't know what type this is" : "Class isn't in your job order");

    private static string GetStatus(MissionTypes type, List<(MissionRow Row, RowValue Value)> missions)
    {
        if (type == MissionTypes.DroneSearch)
            return MissionOrder.DroneSearchRuns(Who.Territory) ? "On" : C.Cosmodrone_Run ? "Not on this planet" : "Off";
        if (missions.Count == 0)
            return "Nothing added that can run";
        if (!CanSee(type))
            return $"{missions.Count} mission{(missions.Count == 1 ? "" : "s")}";

        var available = missions.Count(x => BoardFor(type).Contains(x.Row.Id));
        return type == MissionTypes.Critical && MissionData.Board.Critical.Count == 0
            ? $"{missions.Count} mission{(missions.Count == 1 ? "" : "s")}, no red alert is up"
            : $"{available} of {missions.Count} available";
    }

    private static RowValue GetState(MissionRow row, MissionTypes type)
    {
        if (CosmicHelper.CurrentLunarMission == row.Id)
            return WithGoal(row, "Running now", MissionUi.Green);
        if (Next.MissionId == row.Id)
            return WithGoal(row, "Up next", MissionUi.Green);

        var canSee = CanSee(type);
        if (canSee && BoardFor(type).Contains(row.Id))
            return WithGoal(row, "Waiting its turn");

        if (row.Info.SequenceMissions_Previous.Any(x => !MissionData.IsAdded(x)))
            return WithGoal(row, "Needs one that isn't added", MissionUi.Orange);

        var window = MissionData.GetWindow(row.Info);
        if (window is { HasWindow: true, IsUp: false })
            return MissionUi.WindowValue(row.Info) with { Goal = GoalName(row) };

        if (row.Info.SequenceMissions_Previous.Count > 0)
            return WithGoal(row, "After the one before it");

        return WithGoal(row, canSee ? "Not available" : Who.Pretend ? string.Empty : "Can't see it yet");
    }

    private static RowValue WithGoal(MissionRow row, string text, Vector4? color = null) => new(text, color, Goal: GoalName(row));

    private static string GoalName(MissionRow row)
        => C.MissionConfig.TryGetValue(row.Id, out var config) ? MissionUi.GoalName(row.Info, config) : string.Empty;

    // If it's a preview then the board isn't for that class/planet, so it doesn't count
    private static bool CanSee(MissionTypes type) => !Who.Pretend && type switch
    {
        MissionTypes.Standard => MissionData.CanSeeBoard && StandardTabIsForJob,
        MissionTypes.ToolMastery => MissionData.CanSeeMastery,
        _ => MissionData.CanSeeBoard,
    };

    private static List<uint> BoardFor(MissionTypes type) => type switch
    {
        MissionTypes.Critical => MissionData.Board.Critical,
        MissionTypes.Provisional => MissionData.Board.Provisional,
        MissionTypes.ToolMastery => MissionData.Board.Mastery,
        _ => MissionData.Board.Basic,
    };

    #endregion

    private static string Title(MissionTypes type) => type switch
    {
        MissionTypes.DroneSearch => "Drone Search",
        MissionTypes.Critical => "Red Alert",
        MissionTypes.Provisional => "Provisional",
        MissionTypes.Standard => "Standard",
        MissionTypes.ToolMastery => "Tool Mastery",
        _ => type.ToString(),
    };

    private static string TypeName(MissionTypes type) => type switch
    {
        MissionTypes.Critical => "red alert",
        MissionTypes.Provisional => "provisional",
        MissionTypes.Standard => "standard",
        _ => Title(type),
    };
}
