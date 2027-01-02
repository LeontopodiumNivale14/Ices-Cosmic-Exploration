using ICE.Utilities.Cosmic_Helper;
using ICE.Utility_Ex;
using System.Collections.Generic;
using static ICE.ConfigFiles.Config;
using static ICE.Scheduler.Tasks.Task_CheckMissions;

namespace ICE.Scheduler.Tasks
{
    /// <summary>One class of a goal. Changing the goal makes it a different one, so then it gets looked at from scratch</summary>
    internal readonly record struct GoalKey(AgendaGoal Goal, uint Job, int Target, bool MaxToolXp, uint Planet)
    {
        public static GoalKey Of(AgendaGoal goal, uint job) => new(goal, job, goal.Target, goal.MaxToolXp, goal.Planet);
    }

    /// <summary>What happened in this run so far. A new run starts with a new one of these</summary>
    /// <param name="startJob">The class that you were on when you hit start</param>
    internal sealed class GoalMemory(uint startJob)
    {
        public const int MaxTrips = 2; // per class of a goal, to the same planet
        public const int MaxTurnins = 3; // for the same tool stage
        private const int MaxFailedGrabs = 3;

        public uint StartJob => startJob;

        private readonly HashSet<GoalKey> done = new();
        private readonly Dictionary<GoalKey, (string Reason, int Missions)> skipped = new();
        private readonly HashSet<(GoalKey Key, uint Planet)> nothingUp = new();
        private readonly Dictionary<(GoalKey Key, uint Planet), int> trips = new();
        private readonly Dictionary<(uint Job, int Stage), int> turnins = new();
        private readonly Dictionary<uint, int> failedGrabs = new();
        private readonly Dictionary<uint, int> tries = new(); // by group

        /// <summary>In a row, without finding a mission</summary>
        public int Rerolls { get; set; }

        // Done stays done, even if you spend all of it right after
        public bool IsDone(AgendaGoal goal, uint job) => done.Contains(GoalKey.Of(goal, job));
        public void MarkDone(AgendaGoal goal, uint job) => done.Add(GoalKey.Of(goal, job));

        /// <summary>Not doing this one until after the next mission</summary>
        /// <param name="missions">Or after this many of them, if finding out that it can't run takes a while</param>
        public void Skip(AgendaGoal goal, uint job, string reason, int missions = 1) => skipped[GoalKey.Of(goal, job)] = (reason, missions);
        public string? WhySkipped(AgendaGoal goal, uint job) => skipped.TryGetValue(GoalKey.Of(goal, job), out var skip) ? skip.Reason : null;

        /// <summary>There's only weather/timed/red alerts for it on that planet, and none of them are up</summary>
        public void SetNothingUp(AgendaGoal goal, uint job, uint planet) => nothingUp.Add((GoalKey.Of(goal, job), planet));
        public bool NothingUp(AgendaGoal goal, uint job, uint planet) => nothingUp.Contains((GoalKey.Of(goal, job), planet));
        public void ForgetNothingUp() => nothingUp.Clear();

        public void AddTrip(AgendaGoal goal, uint job, uint planet)
        {
            var key = (GoalKey.Of(goal, job), planet);
            trips[key] = trips.GetValueOrDefault(key) + 1;
        }
        public bool TooManyTrips(AgendaGoal goal, uint job, uint planet) => trips.GetValueOrDefault((GoalKey.Of(goal, job), planet)) >= MaxTrips;

        public void AddTurnin(uint job, int stage) => turnins[(job, stage)] = turnins.GetValueOrDefault((job, stage)) + 1;
        public bool TurninKeepsFailing(uint job, int stage) => turnins.GetValueOrDefault((job, stage)) >= MaxTurnins;

        public void GrabFailed(uint missionId) => failedGrabs[missionId] = failedGrabs.GetValueOrDefault(missionId) + 1;
        public bool CantGrab(uint missionId) => failedGrabs.GetValueOrDefault(missionId) >= MaxFailedGrabs;

        // It doesn't have to work out, so this is what keeps it from doing the same one forever
        public void AddTry(uint missionId)
        {
            if (CosmicInfo.Missions.TryGetValue(missionId, out var mission))
                tries[mission.Group[0]] = Tries(mission) + 1;
        }
        public int Tries(CosmicInfo.MissionEntry mission) => tries.GetValueOrDefault(mission.Group[0]);

        /// <summary>It got a mission, so whatever couldn't run before gets another chance</summary>
        public void AfterMission()
        {
            foreach (var (key, (reason, missions)) in skipped.ToList())
            {
                if (missions > 1)
                    skipped[key] = (reason, missions - 1);
                else
                    skipped.Remove(key);
            }
            nothingUp.Clear();
            failedGrabs.Clear();
            Rerolls = 0;
        }
    }

    /// <param name="Planet">Where it'd do it. Could be a different planet than the one you're on</param>
    /// <param name="Problem">Why this class can't run right now, null if it can</param>
    /// <param name="Later">It could still run in a bit without anything changing</param>
    internal sealed record GoalPart(uint Job, bool Done, float Progress, string Text, uint Planet, string? Problem, bool Later);

    /// <summary>How a goal is doing. The parts are the classes of it, in the order that they get done</summary>
    internal sealed class GoalStatus
    {
        public required AgendaGoal Goal { get; init; }
        public required int Number { get; init; }
        public List<GoalPart> Parts { get; init; } = new();
        public bool Done { get; init; }
        public float Progress { get; init; }
        public string Text { get; init; } = "";

        /// <summary>Which class it's on (or would use). 0 = none of them can run</summary>
        public uint Job { get; init; }
        public uint Planet { get; init; }
        public string? Problem { get; init; }
        public bool Later { get; init; }

        public bool CanRun => !Done && Problem == null;
        public string Title => AgendaGoals.Title(Goal);
    }

    /// <param name="Mode">Leveling turns in at bronze, so that's only for the ones off of the leveling list</param>
    /// <param name="Turnin">What it needs to turn in at. Null = whatever you've set for the mission</param>
    internal sealed record GoalPick(uint MissionId, GoalStatus For, string Reason, ModeSelect Mode, TurninState? Turnin = null);

    /// <summary>A mission on the board, for the "Why this one?" table</summary>
    /// <param name="Gains">What it gives for each goal, same order as the goals. Empty = nothing</param>
    internal sealed record GoalExplain(uint MissionId, List<string> Gains, string Verdict, bool Picked);

    /// <summary>
    /// Which goal it's working on, and which mission is the best one for it. Same idea as MissionOrder: none of this DOES anything, the scheduler (Task_Goals) and the ui both ask it. <br></br>
    /// It's only good for one check, since everything that it looks up gets remembered. So make a new one every time
    /// </summary>
    internal sealed class GoalOrder(List<AgendaGoal> goals, MissionPlayer player, GoalMemory memory, Func<uint, bool> canGoTo, Func<uint, int> itemCount)
    {
        /// <summary>For ICE picks on score + credits. If the best one on the board gives less than this much of what the class could get, then it rerolls instead</summary>
        public const double WorthTaking = 0.7;

        /// <summary>After this many it just takes the best one that's there</summary>
        private const int SettleAfterRerolls = 20;

        /// <summary>Anything this close to the best one counts as just as good, and then it's up to the goals below it</summary>
        private const double CloseEnough = 0.8;

        /// <summary>If there's no time for a mission yet, but it gives at least this much of what the best one with a time gives, then it's worth finding out</summary>
        private const double WorthTrying = 0.9;

        /// <summary>How many times it does that before going by the number</summary>
        private const int TryRuns = 2;

        /// <summary>For the times goal. Not every run ends up being the turnin that it wants, so after this many extra ones it gives up on that mission</summary>
        private const int ExtraTries = 3;

        private uint Here => player.Territory;

        #region Where every goal is at

        private List<GoalStatus>? statuses;
        public List<GoalStatus> Goals => statuses ??= CheckGoals();

        /// <summary>The first one that isn't done and can run. This one decides on the class + planet</summary>
        public GoalStatus? Working => Goals.FirstOrDefault(x => x.CanRun);

        /// <summary>If the game told us about the tools yet. Score + mastery come from the same spot</summary>
        public bool ToolsLoaded => toolsLoaded ??= CosmicHelper.SupportedJobs.Any(x => player.Tool(x).CurrentExp.Count > 0);
        private bool? toolsLoaded;

        private List<GoalStatus> CheckGoals()
        {
            // The ones without a class need to know about the classes of the ones below it, so those go last
            var list = new GoalStatus[goals.Count];
            for (var i = 0; i < goals.Count; i++)
            {
                if (goals[i].Type.IsPerClass())
                    list[i] = CheckClassGoal(goals[i], i + 1);
            }
            for (var i = 0; i < goals.Count; i++)
            {
                if (!goals[i].Type.IsPerClass())
                    list[i] = CheckAnyClassGoal(goals[i], i + 1, list);
            }
            return list.ToList();
        }

        private static List<uint> InClassOrder(IEnumerable<uint> jobs)
        {
            var picked = jobs.Where(CosmicHelper.SupportedJobs.Contains).Distinct().ToList();
            return C.JobPrio.Where(picked.Contains).Union(picked).ToList();
        }

        private GoalStatus CheckClassGoal(AgendaGoal goal, int number)
        {
            var parts = InClassOrder(goal.Jobs).Select(job =>
            {
                var (reached, progress, text) = ClassProgress(goal, job);
                if (reached || memory.IsDone(goal, job))
                    return new GoalPart(job, true, 1f, text, 0, null, false);

                var (planet, problem, later) = Where(goal, job);
                return new GoalPart(job, false, progress, text, planet, problem, later);
            }).ToList();

            var left = parts.Where(x => !x.Done).ToList();
            var current = left.FirstOrDefault(x => x.Problem == null);
            var shown = current ?? left.FirstOrDefault() ?? parts.LastOrDefault();
            return new()
            {
                Goal = goal,
                Number = number,
                Parts = parts,
                Done = parts.Count > 0 && left.Count == 0,
                Progress = shown?.Progress ?? 0,
                Text = shown?.Text ?? "",
                Job = current?.Job ?? 0,
                Planet = current?.Planet ?? 0,
                Problem = current != null || (parts.Count > 0 && left.Count == 0) ? null
                    : parts.Count == 0 ? "It doesn't have any classes"
                    : JoinProblems(left.Select(x => (x.Job, x.Problem!))),
                Later = left.Any(x => x.Later),
            };
        }

        private GoalStatus CheckAnyClassGoal(AgendaGoal goal, int number, GoalStatus?[] all)
        {
            var amount = goal.Type == GoalType.Cosmocredits ? itemCount(CosmicHelper.CosmoCreditItemId)
                : goal.Type == GoalType.PlanetCredits && MoonRegistery.TryGetPlanetCreditItemId(goal.Planet, out var credit) ? itemCount(credit)
                : goal.Type == GoalType.Dronebits && MoonRegistery.TryGetDronebit(goal.Planet, out var dronebit) ? itemCount(dronebit.creditId)
                : 0;
            var target = goal.Target;
            if (goal.Type == GoalType.MissionTimes)
                (amount, target) = TimesProgress(goal);
            var done = memory.IsDone(goal, 0) || (target > 0 && amount >= target);

            // Stops at the first class that works, the rest only matters if there's none
            var options = new List<(uint Job, (uint Planet, string? Problem, bool Later) At)>();
            foreach (var job in done ? [] : AnyClassOptions(goal, number, all))
            {
                options.Add((job, Where(goal, job)));
                if (options[^1].At.Problem == null)
                    break;
            }
            var current = options.FirstOrDefault(x => x.At.Problem == null);
            return new()
            {
                Goal = goal,
                Number = number,
                Done = done,
                Progress = done ? 1f : target > 0 ? Share(amount, target) : 0f,
                Text = goal.Type == GoalType.MissionTimes ? $"{amount} / {target} missions timed" : $"{amount:N0} / {target:N0}",
                Job = current.Job,
                Planet = current.At.Planet,
                // Usually it's the same thing for all of them, and 11 classes is a lot of text
                Problem = done || current.Job != 0 ? null : options.Count == 0 ? "There's no class for it" : options[0].At.Problem,
                Later = options.Any(x => x.At.Later),
            };
        }

        /// <summary>The classes that a goal like this could use: whatever the class goals below it still need, and then the one you started on</summary>
        private List<uint> AnyClassOptions(AgendaGoal goal, int number, GoalStatus?[] all)
        {
            if (goal.Jobs.Count > 0)
                return InClassOrder(goal.Jobs);

            var needed = NeededBelow(number, all);
            // A class that's done with its own goal only gets used for this if you started on it
            var finished = all.OfType<GoalStatus>().SelectMany(x => x.Parts).Where(x => x.Done).Select(x => x.Job).ToHashSet();
            return needed.Append(memory.StartJob)
                .Concat(InClassOrder(CosmicHelper.SupportedJobs).Where(x => !finished.Contains(x)))
                .Where(CosmicHelper.SupportedJobs.Contains)
                .Distinct().ToList();
        }

        private static List<uint> NeededBelow(int number, IEnumerable<GoalStatus?> all) => all.OfType<GoalStatus>()
            .Where(x => x.Number > number && x.Goal.Type.IsPerClass())
            .SelectMany(x => x.Parts.Where(y => !y.Done && y.Problem == null).Select(y => y.Job))
            .Distinct().ToList();

        private static string JoinProblems(IEnumerable<(uint Job, string Problem)> problems)
        {
            var groups = problems.GroupBy(x => x.Problem).ToList();
            return groups.Count == 1 ? groups[0].Key
                : string.Join(", ", groups.Select(x => $"{string.Join("/", x.Select(y => CosmicHelper.GetJobName(y.Job)))}: {x.Key}"));
        }

        private static float Share(double now, double target) => target <= 0 ? 1f : (float)Math.Clamp(now / target, 0, 1);

        private (bool Reached, float Progress, string Text) ClassProgress(AgendaGoal goal, uint job)
        {
            if (goal.Type == GoalType.ClassLevel)
                return Simple(player.Level(job));
            if (goal.Type == GoalType.OldGoldMissions || !ToolsLoaded)
                return (false, 0f, "");

            var tool = player.Tool(job);
            if (goal.Type == GoalType.ClassScore)
                return Simple(tool.Score);
            if (goal.Type == GoalType.ToolMastery)
                return Simple(tool.Mastery);

            var top = MoonRegistery.HighestMaxRelicStage;
            if (goal.MaxToolXp && tool.Stage_Current >= top)
            {
                var full = tool.CurrentExp.Count == 0 ? 0f : tool.CurrentExp.Values.Average(x => Share(x.Current, x.Max));
                return (tool.CurrentExp.Count > 0 && tool.CurrentExp.Values.All(x => x.Current >= x.Max), full, $"Level {top}, {full * 100:N0}% of the xp");
            }

            var target = goal.MaxToolXp ? top : goal.Target;
            var next = tool.CurrentExp.Count == 0 ? 0f : tool.CurrentExp.Values.Average(x => Share(x.Current, x.Needed));
            return (!goal.MaxToolXp && tool.Stage_Current >= target, Share(tool.Stage_Current + Math.Min(next, 0.99f), target), $"{tool.Stage_Current} / {target}");

            (bool, float, string) Simple(int now) => (now >= goal.Target, Share(now, goal.Target), $"{now:N0} / {goal.Target:N0}");
        }

        #endregion

        #region Where it can be done

        private readonly Dictionary<(AgendaGoal Goal, uint Job), (uint Planet, string? Problem, bool Later)> whereCache = new();

        /// <summary>
        /// Which planet this class would do the goal on, or why it can't. <br></br>
        /// Staying here always comes first, so it only wants to leave if there's really nothing here for it
        /// </summary>
        private (uint Planet, string? Problem, bool Later) Where(AgendaGoal goal, uint job)
        {
            if (!whereCache.TryGetValue((goal, job), out var where))
                whereCache[(goal, job)] = where = FindWhere(goal, job);
            return where;
        }

        private (uint Planet, string? Problem, bool Later) FindWhere(AgendaGoal goal, uint job)
        {
            var name = CosmicHelper.GetJobName(job);
            if (goal.Type == GoalType.OldGoldMissions)
                return (0, "This kind of goal doesn't exist anymore", false);
            if (goal.Type is GoalType.ToolLevel or GoalType.ClassScore or GoalType.ToolMastery && !ToolsLoaded)
                return (0, "Can't see your tools, that only works on a planet", false);
            if (memory.WhySkipped(goal, job) is { } skipped)
                return (0, skipped, false);
            if (player.Level(job) == 0)
                return (0, $"{name} isn't unlocked", false);
            if (player.HasGearset?.Invoke(job) == false)
                return (0, $"No usable gearset for {name}", false);

            var ready = goal.Type == GoalType.ToolLevel && ReadyForTurnin(job);
            if (ready && TurninProblem(job) is { } turnin)
                return (0, turnin, false);

            string? problem = null;
            foreach (var planet in PlanetsFor(goal, job))
            {
                var missions = Usable(goal, job, planet);
                var alwaysUp = ready || missions.Any(x => !IsSpecial(x));
                if (!alwaysUp && (planet != Here || missions.Count == 0))
                {
                    problem ??= WhyNothing(goal, job, planet);
                    continue;
                }
                if (!alwaysUp && memory.NothingUp(goal, job, planet))
                {
                    // Nothing else is wrong with it, so it only has to wait
                    var elsewhere = PlanetsFor(goal, job).Where(x => x != planet && canGoTo(x) && !memory.TooManyTrips(goal, job, x))
                        .FirstOrDefault(x => Usable(goal, job, x).Any(y => !IsSpecial(y)));
                    return elsewhere != 0 ? (elsewhere, null, false) : (0, "None of the missions for it are up right now", true);
                }
                if (planet != Here)
                {
                    var planetName = MoonRegistery.GetDisplayName(planet);
                    var cantGo = memory.TooManyTrips(goal, job, planet) ? $"Already went to {planetName} for it {GoalMemory.MaxTrips} times"
                        : canGoTo(planet) ? null
                        : Movement.CanChangeZones ? $"Couldn't get to {planetName}"
                        : $"It's on {planetName}, and getting there needs MappingTheRealm";
                    if (cantGo != null)
                    {
                        problem ??= cantGo;
                        continue;
                    }
                }
                return (planet, null, false);
            }
            return (0, problem ?? "There's no planet for it", false);
        }

        private IEnumerable<uint> PlanetsFor(AgendaGoal goal, uint job)
        {
            if (goal.Type.HasPlanet())
                return AgendaGoals.PlanetHas(goal.Type, goal.Planet) ? [goal.Planet] : [];

            if (goal.Type == GoalType.ToolLevel)
            {
                // Can't get the next stage on a planet that's already at its limit
                var stage = player.Tool(job).Stage_Current;
                return MoonRegistery.All
                    .Where(x => x.MaxRelicStage > stage || stage >= MoonRegistery.HighestMaxRelicStage)
                    .OrderBy(x => x.TerritoryId == Here ? 0 : 1).ThenBy(x => x.MaxRelicStage)
                    .Select(x => x.TerritoryId);
            }

            return MoonRegistery.TerritoryIds.Where(x => x == Here)
                .Concat(MoonRegistery.TerritoryIds.Where(x => x != Here).OrderByDescending(x => Usable(goal, job, x).Count(y => !IsSpecial(y))));
        }

        /// <summary>It has all of the xp for the next stage</summary>
        private bool ReadyForTurnin(uint job)
        {
            var tool = player.Tool(job);
            return tool.Stage_Current < MoonRegistery.HighestMaxRelicStage && tool.CurrentExp.Count > 0 && tool.CurrentExp.Values.All(x => x.Current >= x.Needed);
        }

        /// <summary>The goal that it's on needs the tool turned in before anything else</summary>
        public bool TurninIsNext => Working is { Goal.Type: GoalType.ToolLevel } working && working.Planet == Here
            && player.Tool(working.Job).Stage_Current < MoonRegistery.GetMaxRelicStage(Here) && ReadyForTurnin(working.Job);

        private string? TurninProblem(uint job)
        {
            if (Char_Info.Relic_SwapJob && Char_Info.Relic_BattleJob != 0 && player.HasGearset?.Invoke(Char_Info.Relic_BattleJob) == false)
                return "The tool is ready, but the job that it swaps to for the turnin doesn't have a usable gearset";

            return memory.TurninKeepsFailing(job, player.Tool(job).Stage_Current)
                ? $"Turning in the {CosmicHelper.GetJobName(job)} tool didn't work. You can't have it equipped for that, so turn on the job swap in Settings > Gear & Repair"
                : null;
        }

        #endregion

        #region Which missions it can use

        private static readonly Dictionary<(uint Planet, uint Job), List<uint>> missionsOf = new();
        private static int missionsOfCount;

        private static List<uint> MissionsOf(uint planet, uint job)
        {
            if (missionsOfCount != CosmicInfo.Missions.Count)
            {
                missionsOf.Clear();
                missionsOfCount = CosmicInfo.Missions.Count;
                foreach (var (id, mission) in CosmicInfo.Missions)
                {
                    foreach (var missionJob in mission.Jobs.Distinct())
                    {
                        var key = (mission.MapInfo.TerritoryId, missionJob);
                        if (!missionsOf.TryGetValue(key, out var list))
                            missionsOf[key] = list = new();
                        list.Add(id);
                    }
                }
            }
            return missionsOf.GetValueOrDefault((planet, job)) ?? [];
        }

        // Weather, timed, sequence, and red alerts. The rest is always there (or can be rerolled for)
        private static bool IsSpecial(uint missionId) => CosmicInfo.Missions[missionId] is { } x && (x.IsProvisional || x.IsCritical);
        private static bool IsStandard(uint missionId) => MissionOrder.TypeOf(CosmicInfo.Missions[missionId]) == MissionTypes.Standard;
        private static bool IsAdded(uint missionId) => C.MissionConfig.TryGetValue(missionId, out var config) && config.Enabled;

        /// <summary>Leveling has its own list of missions, this is if the goal goes by that one</summary>
        private static bool UsesLevelingList(AgendaGoal goal) => goal.Type == GoalType.ClassLevel && !goal.OnlyMine;

        private readonly Dictionary<(AgendaGoal Goal, uint Job, uint Planet), HashSet<uint>> usableCache = new();
        private readonly Dictionary<(uint Job, uint Planet), Dictionary<MissionKind, List<uint>>> levelingCache = new();

        /// <summary>Every mission that this class could do for the goal, if it was on the board</summary>
        private HashSet<uint> Usable(AgendaGoal goal, uint job, uint planet)
        {
            if (usableCache.TryGetValue((goal, job, planet), out var usable))
                return usable;

            var missions = UsesLevelingList(goal)
                ? LevelingList(job, planet).Values.SelectMany(x => x).Where(x => MissingQuest(CosmicInfo.Missions[x]) == null)
                : MissionsOf(planet, job).Where(x => WhyNot(goal, x, [job]) == null);
            return usableCache[(goal, job, planet)] = missions.ToHashSet();
        }

        private Dictionary<MissionKind, List<uint>> LevelingList(uint job, uint planet)
        {
            if (!levelingCache.TryGetValue((job, planet), out var library))
                levelingCache[(job, planet)] = library = MissionOrder.BuildLibrary(ModeSelect.LevelMode, player with { Job = job, Territory = planet });
            return library;
        }

        /// <summary>Why the goal can't use this mission, null if it can</summary>
        /// <param name="jobs">The classes that it'd be for</param>
        private string? WhyNot(AgendaGoal goal, uint missionId, List<uint> jobs)
        {
            var mission = CosmicInfo.Missions[missionId];
            if (MissionOrder.TypeOf(mission) == null || !C.MissionConfig.ContainsKey(missionId))
                return "Don't know what type this is";
            if (goal.OnlyMine && !IsAdded(missionId))
                return "Not in your missions";
            if (!Counts(goal, mission, jobs))
                return $"Doesn't give any {GainName(goal.Type)}{(goal.Type == GoalType.ToolLevel ? " that it needs" : "")}";
            if (FishingHandler.Problem(missionId, mission) is { } fishing)
                return fishing;
            if (!goal.OnlyMine && UnsupportedMissions.Ids.Contains(missionId))
                return "Has to be done by hand";

            var tooLow = mission.Jobs.FirstOrDefault(x => player.Level(x) < mission.Level);
            if (tooLow != 0)
                return $"Needs Lv {mission.Level} on {CosmicHelper.GetJobName(tooLow)}";
            var noGearset = mission.Jobs.FirstOrDefault(x => player.HasGearset?.Invoke(x) == false);
            if (noGearset != 0)
                return $"No usable gearset for {CosmicHelper.GetJobName(noGearset)}";
            return MissingQuest(mission);
        }

        private bool? hasCollectables, hasReduction;

        private string? MissingQuest(CosmicInfo.MissionEntry mission)
        {
            if (mission.Attributes.HasFlag(MissionAttributes.Collectables) && !(hasCollectables ??= QuestCheck.CollectablesUnlocked()))
                return "Needs collectables, that's the quest \"Inscrutable Tastes\" in Foundation";
            if (mission.Attributes.HasFlag(MissionAttributes.ReducedItems) && !(hasReduction ??= QuestCheck.ReductionUnlocked()))
                return "Needs aetherial reduction, that's the quest \"No Longer a Collectable\" in Mor Dhona";
            return null;
        }

        private string WhyNothing(AgendaGoal goal, uint job, uint planet)
        {
            var (name, planetName) = (CosmicHelper.GetJobName(job), MoonRegistery.GetDisplayName(planet));
            var missions = MissionsOf(planet, job);

            if (goal.Type == GoalType.MissionTimes)
            {
                var untimed = missions.Select(x => CosmicInfo.Missions[x]).Where(x => CanBeTimed(goal, x) && MissionTimes.OwnRuns(x, goal.Turnin) < goal.Target).ToList();
                return untimed.Where(x => Counts(goal, x, [job])).Select(x => WhyNot(goal, x.Id, [job])).OfType<string>().FirstOrDefault()
                    ?? (untimed.Count > 0 ? $"The ones that are left didn't get to {goal.Turnin}" : $"There's nothing left to time for {name} on {planetName}");
            }

            if (UsesLevelingList(goal))
            {
                var leveling = missions.Where(CosmicHelper.QuickLevelList.Contains).Select(x => CosmicInfo.Missions[x]).ToList();
                return leveling.Select(x => FishingHandler.Problem(x.Id, x) ?? MissingQuest(x)).FirstOrDefault(x => x != null)
                    ?? $"There's no leveling mission for {name} Lv {player.Level(job)} on {planetName}";
            }

            if (goal.OnlyMine)
            {
                missions = missions.Where(IsAdded).ToList();
                if (missions.Count == 0)
                    return $"You haven't added any {name} missions on {planetName}";
            }

            // Whatever is stopping the ones that would've worked for it
            var useful = missions.Where(x => Counts(goal, CosmicInfo.Missions[x], [job])).ToList();
            if (useful.Count == 0)
                return $"None of {(goal.OnlyMine ? "your" : "the")} {name} missions on {planetName} give {GainName(goal.Type)}{(goal.Type == GoalType.ToolLevel ? " that it needs" : "")}";
            return useful.Select(x => WhyNot(goal, x, [job])).OfType<string>().GroupBy(x => x).OrderByDescending(x => x.Count()).First().Key;
        }

        #endregion

        #region What a mission gives

        private readonly Dictionary<uint, Dictionary<int, float>> needsCache = new();

        // Stage_Next stops at the limit of the planet you're on, but the goal could be further than that
        private Dictionary<int, float> ToolNeeds(uint job)
        {
            if (needsCache.TryGetValue(job, out var needs))
                return needs;

            var tool = player.Tool(job);
            return needsCache[job] = tool.CurrentExp.Count == 0 ? new() : MissionOrder.RelicNeeds(new()
            {
                Stage_Current = tool.Stage_Current,
                Stage_Next = Math.Min(tool.Stage_Current + 1, MoonRegistery.HighestMaxRelicStage),
                CurrentExp = tool.CurrentExp,
            }).Needs;
        }

        private bool Counts(AgendaGoal goal, CosmicInfo.MissionEntry mission, List<uint> jobs)
            => Amount(goal, jobs, mission) > 0
            // Some of them don't have a score on record until you've done them once. If you added it yourself then that's fine
            || (goal.Type == GoalType.ClassScore && goal.OnlyMine && mission.RewardInfo.ClassScore == 0);

        /// <summary>How much this mission moves the goal. The numbers only mean something next to other missions for the same goal</summary>
        /// <param name="jobs">The classes that still need it</param>
        private double Amount(AgendaGoal goal, IEnumerable<uint> jobs, CosmicInfo.MissionEntry mission, bool perMinute = false)
        {
            if (goal.Type.HasPlanet() && mission.MapInfo.TerritoryId != goal.Planet)
                return 0;

            var info = mission.RewardInfo;
            switch (goal.Type)
            {
                case GoalType.ToolLevel:
                    return mission.IsMaster ? 0 : jobs.Where(mission.Jobs.Contains).Select(x => (double)MissionOrder.RelicScore(mission, ToolNeeds(x))).DefaultIfEmpty().Max();

                case GoalType.ClassLevel:
                    return jobs.Where(mission.Jobs.Contains).Select(x => (double)(player.Level(x) switch
                    {
                        >= 100 => 0,
                        >= 90 => info.ExpModifier_3,
                        >= 50 => info.ExpModifier_2,
                        _ => info.ExpModifier_1,
                    })).DefaultIfEmpty().Max();

                case GoalType.ToolMastery:
                    return mission.IsMaster && jobs.Any(mission.Jobs.Contains) ? Math.Max(1, info.ClassScore) : 0;

                case GoalType.MissionTimes:
                    if (!CanBeTimed(goal, mission) || !jobs.Any(mission.Jobs.Contains) || memory.Tries(mission) >= goal.Target + ExtraTries)
                        return 0;
                    return Math.Max(0, goal.Target - MissionTimes.OwnRuns(mission, goal.Turnin));

                case GoalType.ClassScore when !jobs.Any(mission.Jobs.Contains):
                case GoalType.OldGoldMissions:
                    return 0;
            }

            if (perMinute)
                return PerMinute(goal, mission);

            var raw = goal.Type switch
            {
                GoalType.ClassScore => info.ClassScore,
                GoalType.Cosmocredits => info.CosmoCredit,
                GoalType.PlanetCredits => info.LunarCredit,
                GoalType.Dronebits => info.DronebitReward,
                _ => 0u,
            };
            return raw * (double)Multiplier(mission);
        }

        private static int Multiplier(CosmicInfo.MissionEntry mission)
            => mission.IsCritical || mission.IsMaster || !C.MissionConfig.TryGetValue(mission.Id, out var config) ? 1 : config.TurninGoal switch
            {
                TurninState.Bronze => 1,
                TurninState.Silver => 4,
                _ => 5,
            };

        private static RateKind? KindOf(GoalType type) => type switch
        {
            GoalType.ClassScore => RateKind.Score,
            GoalType.Cosmocredits => RateKind.Cosmocredits,
            GoalType.PlanetCredits => RateKind.PlanetCredits,
            GoalType.Dronebits => RateKind.Dronebits,
            _ => null,
        };

        private readonly Dictionary<(AgendaGoal Goal, uint MissionId), MissionRate?> rateCache = new();

        /// <summary>
        /// The number that the goal goes by, null if nobody has done it yet. <br></br>
        /// If ICE picks and you never changed the turnin of the mission, then it can be for a lower one if that's faster
        /// </summary>
        private MissionRate? RateOf(AgendaGoal goal, CosmicInfo.MissionEntry mission)
        {
            if (KindOf(goal.Type) is not { } kind)
                return null;
            if (!rateCache.TryGetValue((goal, mission.Id), out var rate))
                rateCache[(goal, mission.Id)] = rate = MissionTimes.Best(mission.Id, kind, PicksTurnin(goal, mission) ? null : TurninOf(mission));
            return rate;
        }

        // Gold is what everything starts out as. The next part of a sequence could need the gold, so those always stay on it
        private static TurninState TurninOf(CosmicInfo.MissionEntry mission) => C.MissionConfig.TryGetValue(mission.Id, out var config) ? config.TurninGoal : TurninState.Gold;
        private static bool PicksTurnin(AgendaGoal goal, CosmicInfo.MissionEntry mission)
            => !goal.OnlyMine && !mission.IsCritical && !mission.IsMaster && mission.SequenceMissions_Next.Count == 0 && TurninOf(mission) == TurninState.Gold;

        /// <summary>What it needs to turn in at for this goal, null = what you've set</summary>
        private TurninState? TurninFor(AgendaGoal goal, CosmicInfo.MissionEntry mission)
            => goal.Type == GoalType.MissionTimes ? goal.Turnin
            : PicksTurnin(goal, mission) && RateOf(goal, mission) is { Solid: true, KnownTier: true, Tier: TurninState.Bronze or TurninState.Silver } rate ? rate.Tier
            : null;

        private double PerMinute(AgendaGoal goal, CosmicInfo.MissionEntry mission)
            => KindOf(goal.Type) is { } kind && RateOf(goal, mission) is { } rate ? rate.Of(kind) : 0;

        // Per minute doesn't compare to what it gives in total, so it's only that if there's a number for every single one of them
        private bool HasHistory(AgendaGoal goal, IEnumerable<uint> missions)
            => KindOf(goal.Type) != null && missions.All(x => PerMinute(goal, CosmicInfo.Missions[x]) > 0);

        /// <param name="PerMinute">False = it's just what they give, since there's no numbers for any of them</param>
        /// <param name="Trying">These don't have a (good) number yet, so they count as much as the best one until they do</param>
        private sealed record Compared(Dictionary<uint, double> Values, bool PerMinute, HashSet<uint> Trying);

        /// <summary>Everything in the same numbers, so they can be compared</summary>
        private Compared Compare(AgendaGoal goal, List<uint> jobs, IEnumerable<uint> missions)
        {
            var given = missions.Distinct().ToDictionary(x => x, x => Amount(goal, jobs, CosmicInfo.Missions[x]));
            var rates = given.Keys.ToDictionary(x => x, x => given[x] > 0 ? PerMinute(goal, CosmicInfo.Missions[x]) : 0);
            var known = rates.Where(x => x.Value > 0).Select(x => x.Key).ToList();
            if (known.Count == 0)
                return new(given, false, []);

            var (best, most) = (rates.Values.Max(), known.Max(x => given[x]));
            var trying = given.Keys.Where(x => given[x] >= most * WorthTrying && NeedsTry(x)).ToHashSet();
            foreach (var missionId in trying)
                rates[missionId] = best;
            return new(rates, true, trying);

            bool NeedsTry(uint missionId)
            {
                var mission = CosmicInfo.Missions[missionId];
                var rate = RateOf(goal, mission);
                return rate is not { Solid: true } && (rate?.Runs ?? 0) < TryRuns && memory.Tries(mission) < TryRuns;
            }
        }

        #region Mission times

        // Red alerts are barely ever up, and those + Tool Mastery only have the one turnin
        private static bool CanBeTimed(AgendaGoal goal, CosmicInfo.MissionEntry mission)
            => !mission.IsCritical && !mission.IsMaster && (!goal.OnlyARanks || mission.Rank >= 4) && !UnsupportedMissions.Ids.Contains(mission.Id);

        /// <summary>One class is enough, since it's the same mission for the other ones</summary>
        private static (int Timed, int Total) TimesProgress(AgendaGoal goal)
        {
            var groups = (goal.Jobs.Count > 0 ? goal.Jobs : CosmicHelper.SupportedJobs)
                .SelectMany(x => MissionsOf(goal.Planet, x)).Select(x => CosmicInfo.Missions[x])
                .Where(x => CanBeTimed(goal, x)).DistinctBy(x => x.Group[0]).ToList();
            return (groups.Count(x => MissionTimes.OwnRuns(x, goal.Turnin) >= goal.Target), groups.Count);
        }

        #endregion

        private static string GainName(GoalType type) => type switch
        {
            GoalType.ToolLevel => "tool xp",
            GoalType.ClassLevel => "xp",
            GoalType.ClassScore => "score",
            GoalType.ToolMastery => "mastery",
            GoalType.Cosmocredits => "cosmocredits",
            GoalType.PlanetCredits => "planet credits",
            GoalType.Dronebits => "dronebits",
            GoalType.MissionTimes => "times that it needs",
            _ => "progress",
        };

        private string ToolXpText(CosmicInfo.MissionEntry mission, IEnumerable<uint> jobs)
        {
            var needs = jobs.Where(mission.Jobs.Contains).Select(ToolNeeds).ToList();
            return string.Join(", ", mission.RewardInfo.RelicXpInfo
                .Where(x => x.Value > 0 && needs.Any(y => y.GetValueOrDefault(x.Key) > 0))
                .OrderByDescending(x => needs.Max(y => y.GetValueOrDefault(x.Key)) * x.Value)
                .Select(x => $"{CosmicHelper.ExpDictionary.GetValueOrDefault(x.Key, "?")}:{x.Value}"));
        }

        /// <summary>What it gives for this goal in words, empty if it's nothing</summary>
        private string GainText(GoalStatus status, CosmicInfo.MissionEntry mission)
        {
            var jobs = StillNeeds(status);
            var amount = Amount(status.Goal, jobs, mission);
            if (status.Done || amount <= 0)
                return "";

            return status.Goal.Type switch
            {
                GoalType.ToolLevel => ToolXpText(mission, jobs),
                GoalType.ClassLevel => $"{amount:N0}% xp",
                GoalType.ToolMastery => "mastery",
                GoalType.MissionTimes => $"{amount:N0} more to go",
                _ => $"+{amount:N0}",
            };
        }

        #endregion

        #region Which classes still need it

        /// <summary>Every class that isn't done with the goal yet, even if it can't run right now. The ones that don't care about the class can use any of them</summary>
        private static IEnumerable<uint> StillNeeds(GoalStatus status)
            => status.Goal.Type.IsPerClass() ? status.Parts.Where(x => !x.Done).Select(x => x.Job)
            : status.Goal.Jobs.Count > 0 ? status.Goal.Jobs
            : CosmicHelper.SupportedJobs;

        /// <summary>
        /// The classes that a mission can be for if it gets picked for this goal. Once a class is done with the goal it's not in here anymore, so added or not, none of its missions get picked for it
        /// </summary>
        private List<uint> ClassesFor(GoalStatus status)
        {
            if (status.Goal.Type.IsPerClass())
                return status.Parts.Where(x => !x.Done && x.Problem == null && x.Planet == Here).Select(x => x.Job).ToList();

            var jobs = status.Goal.Jobs.Count > 0 ? InClassOrder(status.Goal.Jobs) : NeededBelow(status.Number, Goals).Append(status.Job);
            return jobs.Distinct().Where(x => x != 0 && Where(status.Goal, x) is { Problem: null } at && at.Planet == Here).ToList();
        }

        #endregion

        #region Picking

        /// <summary>The best mission on the board for the goal that it's on, or null if it needs to reroll</summary>
        public GoalPick? Pick(MissionBoard board, Action<string>? log = null)
        {
            if (Working is not { } working || working.Planet != Here)
                return null;

            board = OnlyGrabbable(board);
            var own = PickForWorking(working, board, log);
            if (!C.Agenda_CutIn || (own != null && IsSpecial(own.MissionId)))
                return own;

            // The weather/time runs out, the rest is still going to be there after
            foreach (var lower in Goals.Where(x => x.Number > working.Number && x.CanRun))
            {
                if (PickBest(lower, ClassesFor(lower), [.. board.Provisional, .. board.Critical], [], log) is { } cutIn)
                    return cutIn with { Reason = $"{cutIn.Reason}. It goes first since it's not always up" };
            }
            return own;
        }

        // It'd stop (or try the same one forever) if it went for any of these
        private MissionBoard OnlyGrabbable(MissionBoard board)
        {
            return new(Filter(board.Basic), Filter(board.Provisional), Filter(board.Critical), Filter(board.Mastery));

            List<uint> Filter(List<uint> missions) => missions
                .Where(x => CosmicInfo.Missions.TryGetValue(x, out var mission) && !memory.CantGrab(x) && MissingQuest(mission) == null).ToList();
        }

        private GoalPick? PickForWorking(GoalStatus working, MissionBoard board, Action<string>? log)
        {
            var who = player with { Job = working.Job };
            if (UsesLevelingList(working.Goal))
            {
                var leveling = MissionOrder.InOrder(LevelingList(working.Job, Here), MissionTypes.Standard);
                return MissionOrder.PickForLeveling(leveling, board, who, log) is { } level
                    ? new(level.MissionId, working, Reason(working, level.MissionId, level.Reason), ModeSelect.LevelMode) : null;
            }

            // Unlocking the ranks takes missions that might not be on your list, so that's only if it gets to pick
            if (working.Goal is { Type: GoalType.ToolLevel, OnlyMine: false } && MissionOrder.RankToUnlock(board, who, log) is { } unlock)
                return new(unlock.MissionId, working, Reason(working, unlock.MissionId, unlock.Reason), ModeSelect.RelicMode);

            return PickBest(working, ClassesFor(working), [.. board.Basic, .. board.Provisional, .. board.Critical, .. board.Mastery], board.Basic, log);
        }

        /// <param name="basic">What's on the basic tab. Leave it empty if it should take anything, no matter how little it gives</param>
        private GoalPick? PickBest(GoalStatus status, List<uint> jobs, List<uint> available, List<uint> basic, Action<string>? log)
        {
            var goal = status.Goal;
            var options = available.Distinct().Where(x => jobs.Any(job => Usable(goal, job, Here).Contains(x))).ToList();
            log?.Invoke($"[{status.Title}] Classes that still need it: {string.Join(", ", jobs.Select(CosmicHelper.GetJobName))}. Missions that it could use: {string.Join(", ", options)}");
            if (options.Count == 0)
                return null;

            // Everything that gets compared needs to be in the same numbers
            var reference = Reference(status, basic);
            var compared = Compare(goal, jobs, options.Concat(reference));
            var perMinute = compared.PerMinute;
            var amounts = options.ToDictionary(x => x, x => compared.Values[x]);
            var best = amounts.Values.Max();
            var settled = false;

            if (reference.Count > 0)
            {
                var enough = reference.Max(x => compared.Values[x]) * WorthTaking;
                settled = best < enough;
                if (settled && memory.Rerolls < SettleAfterRerolls)
                {
                    log?.Invoke($"The best one is {best:N1}, and it could be at least {enough:N1}. So it's worth a reroll");
                    return null;
                }
            }

            var close = options.Where(x => amounts[x] >= best * CloseEnough).ToList();
            var help = HelpBelow(status, close);
            var picked = close.OrderByDescending(x => help[x]).ThenByDescending(x => amounts[x]).ThenByDescending(x => Amount(goal, jobs, CosmicInfo.Missions[x])).First();
            foreach (var missionId in options)
                log?.Invoke($"[{missionId}] {amounts[missionId]:N1}{(perMinute ? "/min" : "")}, for the goals below: {(help.TryGetValue(missionId, out var value) ? $"{value:N2}" : "not close enough")}");

            var mission = CosmicInfo.Missions[picked];
            var why = goal.Type switch
            {
                GoalType.ToolLevel => $"it has {(amounts[picked] >= best ? "the best" : "good")} tool xp that you still need ({ToolXpText(mission, jobs)})",
                GoalType.ToolMastery => "it's a Tool Mastery mission",
                GoalType.ClassLevel => $"it gives {amounts[picked]:N0}% xp",
                GoalType.MissionTimes => $"it still needs {amounts[picked]:N0} more {(amounts[picked] == 1 ? "run" : "runs")} at {goal.Turnin}",
                _ when compared.Trying.Contains(picked) => "it gives a lot, but I don't know how long it takes yet. So I'm trying it out",
                _ when amounts[picked] <= 0 => "it's in your missions",
                _ => $"it gives around {amounts[picked]:N0} {GainName(goal.Type)}{(perMinute ? " per minute" : "")}",
            };
            if (settled)
                why += $", and nothing better showed up after {memory.Rerolls} rerolls";
            else if (amounts[picked] < best)
                why += ", that's close to the best one and it does more for the goals below it";

            var turnin = TurninFor(goal, mission);
            if (turnin != null && goal.Type != GoalType.MissionTimes)
                why += $", turning it in at {turnin.ToString()!.ToLower()} since that's faster";
            return new(picked, status, Reason(status, picked, why), ModeSelect.RelicMode, turnin);
        }

        /// <summary>
        /// Almost everything gives a bit of score/credits, so this is what it could get instead: all of the normal missions for the class, up to the highest rank that's on the board. Empty = it doesn't matter
        /// </summary>
        private List<uint> Reference(GoalStatus status, List<uint> basic)
        {
            if (basic.Count == 0 || status.Goal.OnlyMine || status.Goal.Type is not (GoalType.ClassScore or GoalType.Cosmocredits or GoalType.PlanetCredits or GoalType.Dronebits))
                return [];

            var highestRank = basic.Max(x => CosmicInfo.Missions[x].Rank);
            // A and EX share their spots
            if (highestRank == 4)
                highestRank = 5;
            return Usable(status.Goal, status.Job, Here).Where(x => IsStandard(x) && CosmicInfo.Missions[x].Rank <= highestRank).ToList();
        }

        private List<GoalStatus> Below(GoalStatus status) => Goals.Where(x => x.Number > status.Number && !x.Done).ToList();

        /// <summary>How much each of them does for the goals below. The first one counts for the most, then half of that, and so on</summary>
        private Dictionary<uint, double> HelpBelow(GoalStatus status, List<uint> missions)
        {
            var help = missions.ToDictionary(x => x, _ => 0d);
            var weight = 1d;
            foreach (var lower in Below(status))
            {
                var jobs = StillNeeds(lower).ToList();
                var perMinute = HasHistory(lower.Goal, missions.Where(x => Amount(lower.Goal, jobs, CosmicInfo.Missions[x]) > 0));
                var amounts = missions.ToDictionary(x => x, x => Amount(lower.Goal, jobs, CosmicInfo.Missions[x], perMinute));
                var most = amounts.Values.DefaultIfEmpty().Max();
                if (most > 0)
                {
                    foreach (var missionId in missions)
                        help[missionId] += weight * amounts[missionId] / most;
                }
                weight *= 0.5;
            }
            return help;
        }

        /// <summary>The goals below the one that it's for, that also get something out of this mission</summary>
        public List<GoalStatus> AlsoHelps(GoalStatus status, uint missionId)
            => CosmicInfo.Missions.TryGetValue(missionId, out var mission) ? Below(status).Where(x => GainText(x, mission).Length > 0).ToList() : [];

        private string Reason(GoalStatus status, uint missionId, string why)
        {
            var jobs = CosmicInfo.Missions[missionId].Jobs;
            var job = jobs.Contains(status.Job) ? status.Job : jobs.First();
            var also = AlsoHelps(status, missionId);
            return $"For goal {status.Number} ({status.Title}, {CosmicHelper.GetJobName(job)}): {char.ToLower(why[0])}{why[1..]}"
                + (also.Count == 0 ? "" : $". Also helps {string.Join(" + ", also.Select(x => $"goal {x.Number} ({x.Title})"))}");
        }

        #endregion

        #region Rerolling

        /// <summary>The normal missions that are worth rerolling for. Empty = there's none for this goal, so it can only wait</summary>
        public Dictionary<MissionKind, List<uint>> WorthRerollingFor(GoalStatus working, List<uint> basic)
        {
            var known = basic.Where(CosmicInfo.Missions.ContainsKey).ToList();
            if (UsesLevelingList(working.Goal))
                return LevelingList(working.Job, Here);

            var wanted = Usable(working.Goal, working.Job, Here).Where(IsStandard).ToList();
            var reference = Reference(working, known);
            if (reference.Count > 0)
            {
                var amounts = Compare(working.Goal, [working.Job], reference).Values;
                var enough = amounts.Values.Max() * WorthTaking;
                wanted = reference.Where(x => amounts[x] >= enough).ToList();
            }

            var library = Enum.GetValues<MissionKind>().ToDictionary(x => x, _ => new List<uint>());
            foreach (var missionId in wanted)
                library[MissionOrder.KindOf(CosmicInfo.Missions[missionId])].Add(missionId);
            return library;
        }

        public static ModeSelect RerollMode(GoalStatus working) => UsesLevelingList(working.Goal) ? ModeSelect.LevelMode : ModeSelect.RelicMode;

        /// <summary>The weather/timed/sequence missions + red alerts that the goal could use here</summary>
        public List<uint> Specials(GoalStatus status)
            => ClassesFor(status).SelectMany(x => Usable(status.Goal, x, Here)).Where(IsSpecial).Distinct().ToList();

        /// <summary>Every mission here that it could still pick for a goal that's not done yet, and which goal that's for</summary>
        public Dictionary<uint, GoalStatus> UsedHere()
        {
            var used = new Dictionary<uint, GoalStatus>();
            foreach (var status in Goals.Where(x => x.CanRun))
            {
                foreach (var missionId in ClassesFor(status).SelectMany(x => Usable(status.Goal, x, Here)))
                    used.TryAdd(missionId, status);
            }
            return used;
        }

        #endregion

        #region Why this one?

        public List<GoalExplain> Explain(MissionBoard board)
        {
            var pick = Pick(board);
            var working = Working;
            var jobs = working != null ? ClassesFor(working) : [];
            var known = board.Basic.Where(CosmicInfo.Missions.ContainsKey).ToList();
            var worthIt = working != null && Reference(working, known).Count > 0
                ? WorthRerollingFor(working, known).Values.SelectMany(x => x).ToHashSet() : null;

            return new[] { board.Basic, board.Provisional, board.Critical, board.Mastery }.SelectMany(x => x).Distinct()
                .Where(CosmicInfo.Missions.ContainsKey)
                .Select(x => new GoalExplain(x, Goals.Select(y => GainText(y, CosmicInfo.Missions[x])).ToList(), Verdict(x), pick?.MissionId == x))
                .OrderByDescending(x => x.Picked).ThenBy(x => x.Gains.FindIndex(y => y.Length > 0) is var first && first < 0 ? int.MaxValue : first)
                .ToList();

            string Verdict(uint missionId)
            {
                if (pick?.MissionId == missionId)
                    return "This is the one";
                if (working == null)
                    return "There's no goal to do right now";
                if (memory.CantGrab(missionId))
                    return "Tried to grab it, but it wasn't there";

                var mission = CosmicInfo.Missions[missionId];
                if (!mission.Jobs.Any(jobs.Contains))
                {
                    var done = working.Parts.FirstOrDefault(x => x.Done && mission.Jobs.Contains(x.Job));
                    return done != null ? $"{CosmicHelper.GetJobName(done.Job)} is already done with goal {working.Number}" : $"Goal {working.Number} doesn't need this class";
                }
                if (UsesLevelingList(working.Goal) && !jobs.Any(x => Usable(working.Goal, x, Here).Contains(missionId)))
                    return "Not the leveling mission for your level";
                if (WhyNot(working.Goal, missionId, jobs) is { } problem && !UsesLevelingList(working.Goal))
                    return problem;
                if (worthIt != null && IsStandard(missionId) && !worthIt.Contains(missionId) && memory.Rerolls < SettleAfterRerolls)
                    return "Gives too little, rerolling gets a better one";
                return pick != null ? "The other one is better" : "Not worth it";
            }
        }

        #endregion
    }
}
