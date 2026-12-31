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
        // Agenda picks the class by itself, so while that's going it's whatever goal it's on. A relic run doesn't care about the mode that you have selected
        var running = SchedulerMain.State != IceState.Idle;
        Mode = running && Mission_Settings.RelicRun != null ? Mission_Settings.Mode : C.SelectedMode;
        Who = running ? MissionPlayer.Real(Mission_Settings.SelectedJob) : MissionData.Who;
        UsesList = MissionOrder.UsesAddedList(Mode);

        var source = (MissionData.AddedVersion, Mode, Job, Who.Territory, C.XPRelicOnlyEnabled);
        var now = Environment.TickCount64;
        if (!Dirty && source == BuiltFrom && now < NextRefresh)
            return;

        NextRefresh = now + 1000;
        BuiltFrom = source;
        Dirty = false;
        if (Mode == ModeSelect.AgendaMode)
            GoalView.Refresh();

        var added = MissionData.Rows.Where(x => MissionData.IsAdded(x.Id)).ToList();
        AddedCount = added.Count;

        var library = MissionOrder.BuildLibrary(Mode, Who);
        if (running)
            Task_OtherPlanets.LimitToTrip(library);
        NeedsMtr = Mode == ModeSelect.Standard && !Movement.CanChangeZones;
        NoFishing = Mode == ModeSelect.AgendaMode ? "" : FishingHandler.Note(Job, Who.Territory);
        Next = GetUpNext(library, running);
        Groups = Mode == ModeSelect.LevelMode ? GetLevelingGroups(added)
            : Mode == ModeSelect.RelicMode ? GetRelicGroups(added, library)
            : Mode == ModeSelect.AgendaMode ? GetGoalGroups(added)
            : UsesList ? GetGroups(added, library)
            : [new(null, "Added, but this mode doesn't use them", string.Empty, added.Select(x => (x, WithGoal(x, string.Empty))).ToList())];
    }

    /// <summary>It'd go to the other planets, but MappingTheRealm isn't there for it</summary>
    public static bool NeedsMtr { get; private set; }

    /// <summary>If it's skipping the fisher missions since there's no plugin for it. Empty if it isn't</summary>
    public static string NoFishing { get; private set; } = string.Empty;

    #region Up next

    /// <summary>The basic tab only has the missions of whatever class it's on, which could be a different one if you've been clicking around in it</summary>
    private static bool StandardTabIsForJob => MissionOrder.BoardIsFor(Job, MissionData.Board.Basic);

    private static UpNext GetUpNext(Dictionary<Task_CheckMissions.MissionKind, List<uint>> library, bool running)
    {
        const string cantTell = "Can't tell what's next";

        if (Mode == ModeSelect.AgendaMode)
            return GoalView.Next;

        if (Who.Pretend)
        {
            return library.All(x => x.Value.Count == 0)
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

        if (running && Task_Travel.ChangingPlanet)
            return new(cantTell, "It checks the board once it gets there.");
        if (!PlayerHelper.IsInCosmicZone())
            return new(cantTell, "You're not on one of the planets right now.");
        if (!running && !CosmicHelper.ClassInfoDict.ContainsKey((uint)Player.Job))
            return new(cantTell, "You need to be on a crafter or gatherer.");
        if (library.All(x => x.Value.Count == 0) && running && Task_OtherPlanets.IsAway)
            return new("Heading back", "It's done with what it came here for.");
        if (library.All(x => x.Value.Count == 0) && (Task_OtherPlanets.FindNext(Who) ?? Task_OtherPlanets.FindNextPlanet(Who)) is { } onlyAway)
            return new("Up next", $"{onlyAway.Reason}.", onlyAway.MissionId);
        if (library.All(x => x.Value.Count == 0) && Task_OtherPlanets.CouldLeaveLater(Who))
            return new("Nothing's available yet", "There's nothing to run here, so it'll wait until one of your missions on the other planets is up.");
        if (library.All(x => x.Value.Count == 0))
            return new("Nothing to run", NoFishing.Length > 0 ? $"{NoFishing} There's nothing else that can run here with this class, so it'd stop right away." : UsesList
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

            var missions = MissionOrder.InOrder(library, type);

            // These get checked right after the provisionals that are here
            if (type == MissionTypes.Provisional && Task_OtherPlanets.FindNext(Who) is { } away
                && MissionOrder.Pick(type, missions, MissionData.Board, Mode, Who) == null)
                return new("Up next", $"{away.Reason}.{Skipped(skipped)}", away.MissionId);

            if (!MissionOrder.GetsChecked(type, missions))
            {
                skipped.Add($"there's no {TypeName(type)} missions to run");
                continue;
            }

            // One class at a time, same as the run
            if (type == MissionTypes.Standard && MissionOrder.DoesEverything)
            {
                foreach (var (job, wanted) in MissionOrder.StandardByClass(library, Job))
                {
                    if (job != Job && wanted.All(x => Task_CheckMissions.WasNotOnBoard(x)))
                        continue;

                    if (!MissionOrder.BoardIsFor(job, MissionData.Board.Basic))
                    {
                        return new(cantTell, job == Job
                            ? $"The mission window isn't on {CosmicHelper.GetJobName(job)} right now, so I can't see those missions.{Skipped(skipped)}"
                            : $"It's going to check the {CosmicHelper.GetJobName(job)} missions next, but the game only shows one class at a time so I can't see those from here.{Skipped(skipped)}");
                    }

                    if (MissionOrder.Pick(type, wanted, MissionData.Board, Mode, Who) is { } found)
                        return new("Up next", $"{(job == Job ? found.Reason : MissionOrder.OtherClassReason(found.Reason, job))}.{Skipped(skipped)}", found.MissionId);

                    skipped.Add($"none of the {CosmicHelper.GetJobName(job)} missions it wants are available");
                }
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

        return new("Nothing's available yet", Task_CheckMissions.OnlySpecialsLeft(library)
            ? $"It'll wait for one of them to show up.{Skipped(skipped)}"
            : $"It'll reroll the {RerollClass(library)} missions until something shows up.{Skipped(skipped)}");
    }

    private static string RerollClass(Dictionary<Task_CheckMissions.MissionKind, List<uint>> library)
        => MissionOrder.DoesEverything ? CosmicHelper.GetJobName(MissionOrder.StandardByClass(library, Job)[0].Job) : "standard";

    private static string Skipped(List<string> skipped)
        => skipped.Count == 0 ? string.Empty : $"\nAlready checked: {string.Join(", ", skipped)}.";

    #endregion

    #region Groups

    private static List<PlanGroup> GetGroups(List<MissionRow> added, Dictionary<Task_CheckMissions.MissionKind, List<uint>> library)
    {
        var rows = added.ToDictionary(x => x.Id);
        var groups = new List<PlanGroup>();

        var elsewhere = Task_OtherPlanets.Allowed ? MissionOrder.LibraryElsewhere(Mode, Who, Task_OtherPlanets.CanGoTo) : null;

        foreach (var type in MissionOrder.CheckOrder().Distinct())
        {
            var missions = new List<(MissionRow Row, RowValue Value)>();
            var inOrder = type == MissionTypes.Standard
                ? MissionOrder.StandardByClass(library, Job).SelectMany(x => x.Missions).Distinct()
                : MissionOrder.InOrder(library, type);
            foreach (var missionId in inOrder)
            {
                if (rows.Remove(missionId, out var row))
                    missions.Add((row, GetState(row, type)));
            }

            // The board can only show one class, so the other ones get their own count
            var otherClasses = type == MissionTypes.Standard ? missions.Where(x => !x.Row.Info.Jobs.Contains(Job)).ToList() : [];
            var status = GetStatus(type, missions.Except(otherClasses).ToList());
            if (otherClasses.Count > 0)
                status = $"{(missions.Count > otherClasses.Count ? $"{status}, " : "")}{otherClasses.Count} for other classes";

            // It checks the other planets right after the ones that are here, so they go in the same spot
            if (type == MissionTypes.Provisional && elsewhere != null)
            {
                var away = TakeElsewhere(MissionOrder.WorthATrip(elsewhere));
                if (away.Count > 0)
                    status = $"{(missions.Count > 0 ? $"{status}, " : "")}{away.Count} on other planets";
                missions.AddRange(away);
            }
            groups.Add(new(type, Title(type), status, missions));
        }

        // These are never the reason to leave while there's still something to do here, so they get their own spot
        if (elsewhere != null && C.OtherPlanet_DoEverything)
        {
            var extra = TakeElsewhere(MissionOrder.CheckOrder().Distinct()
                .Where(x => x is MissionTypes.Critical or MissionTypes.Standard or MissionTypes.ToolMastery)
                .SelectMany(x => MissionOrder.InOrder(elsewhere, x)));
            if (extra.Count > 0)
                groups.Add(new(null, "Also on the other planets", $"{extra.Count}", extra, Collapsed: true));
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

        List<(MissionRow, RowValue)> TakeElsewhere(IEnumerable<uint> missions)
        {
            var taken = new List<(MissionRow, RowValue)>();
            foreach (var missionId in missions)
            {
                if (rows.Remove(missionId, out var row))
                    taken.Add((row, GetElsewhereState(row) with { Planet = row.Info.MapInfo.TerritoryId }));
            }
            return taken;
        }
    }

    /// <summary>Your missions, split up by if any of your goals could use them right now</summary>
    private static List<PlanGroup> GetGoalGroups(List<MissionRow> added)
    {
        var used = added.Where(x => GoalView.Used.ContainsKey(x.Id)).ToList();
        var rest = added.Except(used).ToList();
        return
        [
            new(null, "Your goals can use these", $"{used.Count}", used
                .OrderBy(x => GoalView.Used[x.Id].Number)
                .Select(x => (x, CosmicHelper.CurrentLunarMission == x.Id ? WithGoal(x, "Running now", MissionUi.Green)
                    : Next.MissionId == x.Id ? WithGoal(x, "Up next", MissionUi.Green)
                    : WithGoal(x, $"Goal {GoalView.Used[x.Id].Number}")))
                .ToList()),
            new(null, "None of your goals need these right now", $"{rest.Count}", rest.Select(x => (x, WithGoal(x, string.Empty))).ToList(), Collapsed: true),
        ];
    }

    /// <summary>For the ones on another planet. The board is only for the planet you're on, so this goes by the weather/time</summary>
    private static RowValue GetElsewhereState(MissionRow row)
    {
        if (Next.MissionId == row.Id)
            return WithGoal(row, "Up next", MissionUi.Green);
        if (Task_OtherPlanets.Home == row.Info.MapInfo.TerritoryId)
            return WithGoal(row, "Once it's back home");
        if (Task_OtherPlanets.IsSkipped(row.Id))
            return WithGoal(row, "Already went for it");

        var window = MissionData.GetWindow(row.Info);
        if (window is { HasWindow: true, IsUp: true })
        {
            var left = window.Remaining is { } time ? $" {MissionUi.FormatTime(time)}" : string.Empty;
            return MissionOrder.EnoughTimeLeft(window)
                ? WithGoal(row, $"Up there{left}", MissionUi.Green)
                : WithGoal(row, $"Too late to go{left}", MissionUi.Orange);
        }
        if (window.HasWindow)
            return MissionUi.WindowValue(row.Info) with { Goal = GoalName(row) };

        if (row.Info.SequenceMissions_Previous.Count > 0)
            return WithGoal(row, "After the one before it");
        return WithGoal(row, row.Info.IsProvisional ? "Can go any time" : row.Info.IsCritical ? "If it's up during a trip" : "While it's there");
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
            groups = [new(null, couldAdd.Count > 0 ? "None of your missions work for this. These would, if you add them" : NoFishing.Length > 0 ? $"Fisher needs {FishingHandler.PluginName}" : "Nothing on this planet gives tool xp that you need", $"{couldAdd.Count}", couldAdd, Button: RowButton.Add)];
        }

        var leftover = added.Where(x => !used.Contains(x.Id)).Select(x => (x, WithGoal(x, WhyRelicSkipsIt(x), MissionUi.Orange))).ToList();
        if (leftover.Count > 0)
            groups.Add(new(null, "Won't run right now", $"{leftover.Count}", leftover));
        return groups;

        List<(MissionRow Row, RowValue Value)> Best(Dictionary<Task_CheckMissions.MissionKind, List<uint>> from, MissionTypes type) => MissionOrder.InOrder(from, type)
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
            state = FishingHandler.Problem(row.Id, row.Info) is { } noFishing ? new(noFishing, MissionUi.Orange)
                : new(row.Info.Level > level ? $"From Lv {row.Info.Level}" : "Already past this");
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
    {
        var planet = row.Info.MapInfo.TerritoryId;
        var isTripMission = row.Info.IsProvisional || C.OtherPlanet_DoEverything;
        if (planet != Who.Territory && Task_OtherPlanets.Allowed && isTripMission)
        {
            // It's allowed to go there, so being on another planet isn't the reason
            if (MissionOrder.WhyItCantRun(row.Id, row.Info, Mode, Who with { Territory = planet }) is { } reason)
                return reason;
            if (!Movement.CanChangeZones)
                return $"{MoonRegistery.GetDisplayName(planet)}, needs MappingTheRealm";
            if (!Task_OtherPlanets.CanGoTo(planet))
                return $"Couldn't get to {MoonRegistery.GetDisplayName(planet)}";
            if (row.Info.SequenceMissions_Previous.Any(x => !MissionData.IsAdded(x)))
                return "Needs one that isn't added";
        }

        return MissionOrder.WhyItCantRun(row.Id, row.Info, Mode, Who)
            ?? (MissionOrder.TypeOf(row.Info) == null ? "Don't know what type this is"
            : Task_OtherPlanets.WasDone(row.Id) ? "Already did it on this trip"
            : Task_OtherPlanets.IsAway ? "Not part of this trip"
            : "Class isn't in your job order");
    }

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

        // The normal ones only show up on the board of their own class
        var otherClass = type == MissionTypes.Standard && !row.Info.Jobs.Contains(Job);
        var canSee = otherClass
            ? !Who.Pretend && MissionData.CanSeeBoard && row.Info.Jobs.Any(x => MissionOrder.BoardIsFor(x, MissionData.Board.Basic))
            : CanSee(type);
        if (canSee && BoardFor(type).Contains(row.Id))
            return WithGoal(row, "Waiting its turn");
        if (otherClass && Task_CheckMissions.WasNotOnBoard(row.Id))
            return WithGoal(row, "Not available");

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
