using ICE.Ui.MainUi.MissionPages;
using ICE.Utilities.Cosmic_Helper;
using ICE.Utility_Ex;
using FFXIVClientStructs.FFXIV.Client.UI.Misc;
using System.Collections.Generic;
using static ICE.Scheduler.Tasks.Task_CheckMissions;

namespace ICE.Scheduler.Tasks
{
    /// <summary>What the game has available to pick from right now, split up by the tab that it's on</summary>
    internal sealed record MissionBoard(List<uint> Basic, List<uint> Provisional, List<uint> Critical, List<uint> Mastery)
    {
        public static MissionBoard Read() => new(
            CosmicHandler.Basic_AvailableMissions(),
            CosmicHandler.Provisional_AvailableMissions(),
            CosmicHandler.Critical_AvailableMissions(),
            CosmicHandler.Mastery_AvailableMissions());
    }

    /// <summary>
    /// Whose class, level, planet, and tool it's working things out for. Anything that actually runs has to use Real <br></br>
    /// (Pretend is only for the preview on the mission pages in debug builds)
    /// </summary>
    internal sealed record MissionPlayer(uint Job, uint Territory, Func<uint, int> Level, Func<uint, CosmicHelper.ClassInfo> Tool, bool Pretend = false, Func<uint, bool>? HasGearset = null)
    {
        public static MissionPlayer Real(uint job)
        {
            // Reads every class at once, so only doing that when something asks for it
            var tools = new Lazy<Dictionary<uint, CosmicHelper.ClassInfo>>(CosmicHelper.Cosmic_ClassInfo);
            var gearsets = new Lazy<HashSet<uint>>(ClassesWithGearset);
            return new(job, Player.Territory.RowId, x => Player.GetLevel((Job)x), x => tools.Value[x], HasGearset: x => gearsets.Value.Contains(x));
        }

        // Swapping always takes the first gearset of the class, so that's the one that needs to be usable
        private static unsafe HashSet<uint> ClassesWithGearset()
        {
            var seen = new HashSet<uint>();
            var usable = new HashSet<uint>();
            var module = RaptureGearsetModule.Instance();
            if (module == null)
                return usable;

            foreach (ref var gearset in module->Entries)
            {
                if (module->IsValidGearset(gearset.Id) && seen.Add(gearset.ClassJob) && !gearset.Flags.HasFlag(RaptureGearsetModule.GearsetFlag.MainHandMissing))
                    usable.Add(gearset.ClassJob);
            }
            return usable;
        }
    }

    /// <summary>What happened with the rerolls so far, that's what the next one goes by</summary>
    internal sealed class RerollHistory
    {
        public const int StuckAfter = 3;

        public MissionKind LastRank = MissionKind.Unknown;

        /// <summary>How many rerolls in a row each mission has been on the board for</summary>
        public Dictionary<uint, int> TimesSeen { get; private set; } = new();

        /// <summary>Call this once per reroll. Anything that's not on the board anymore gets forgotten</summary>
        public void Update(List<uint> board)
            => TimesSeen = board.Distinct().ToDictionary(x => x, x => TimesSeen.GetValueOrDefault(x) + 1);
    }

    /// <summary>
    /// Which missions can run, what order they get checked in, and which one gets picked. <br></br>
    /// None of this DOES anything, it just answers the question. The scheduler and the My Missions page both use it, so what the ui says is what's going to happen
    /// </summary>
    internal static class MissionOrder
    {
        public static MissionKind KindOf(CosmicInfo.MissionEntry mission)
        {
            if (mission.IsWeather) return MissionKind.Weather;
            if (mission.IsTimed) return MissionKind.Timed;
            if (mission.IsSequence) return MissionKind.Sequence;
            if (mission.IsCritical) return MissionKind.Critical;
            if (mission.IsMaster) return MissionKind.Master;

            return mission.Rank switch
            {
                5 => MissionKind.Ex,
                4 => MissionKind.A,
                3 => MissionKind.B,
                2 => MissionKind.C,
                1 => MissionKind.D,
                _ => MissionKind.Unknown,
            };
        }

        public static MissionTypes? TypeOf(CosmicInfo.MissionEntry mission) => KindOf(mission) switch
        {
            MissionKind.Weather or MissionKind.Timed or MissionKind.Sequence => MissionTypes.Provisional,
            MissionKind.Critical => MissionTypes.Critical,
            MissionKind.Master => MissionTypes.ToolMastery,
            MissionKind.Unknown => null,
            _ => MissionTypes.Standard,
        };

        /// <summary>If the mode only goes for the missions that you've added</summary>
        public static bool UsesAddedList(ModeSelect mode)
            => mode == ModeSelect.Standard || (mode == ModeSelect.RelicMode && C.XPRelicOnlyEnabled);

        /// <summary>
        /// Which level of missions leveling should be doing <br></br>
        /// 90+ = 90 | 50-89 = 50 | 10-49 = 10
        /// </summary>
        public static int LevelingTier(int jobLevel) => jobLevel >= 90 ? 90 : jobLevel >= 50 ? 50 : 10;

        /// <summary>The picker stops everything if the leveling mission is a collectable one and you haven't done the quest for it</summary>
        public static bool MissingCollectablesQuest(List<uint> missions)
            => CosmicInfo.Missions.TryGetValue(missions.FirstOrDefault(), out var mission)
            && mission.Attributes.HasFlag(MissionAttributes.Collectables) && !QuestCheck.CollectablesUnlocked();

        /// <summary>
        /// Your own Standard run does everything that's on your list: every class, and the other planets too. <br></br>
        /// Leveling and Relic Grind are for one class on the planet you're on, so those never do. The agenda has its own way of picking (GoalOrder)
        /// </summary>
        public static bool DoesEverything => C.SelectedMode == ModeSelect.Standard && Mission_Settings.RelicRun == null;

        /// <summary>Why this mission would get skipped. Null = it can run. Doesn't look at if it's added or not</summary>
        public static string? WhyItCantRun(uint missionId, CosmicInfo.MissionEntry mission, ModeSelect mode, MissionPlayer player)
        {
            var job = player.Job;
            if (mission.MapInfo.TerritoryId != player.Territory)
                return $"On {MoonRegistery.GetDisplayName(mission.MapInfo.TerritoryId)}";

            var hasJob = mission.Jobs.Contains(job);
            var wrongClass = $"Needs {string.Join(" / ", mission.Jobs.Select(CosmicHelper.GetJobName))}";
            var dualClass = mission.Jobs.Count > 1;
            var lowJob = mission.Jobs.FirstOrDefault(x => player.Level(x) < mission.Level);
            var tooLow = lowJob == 0 ? null
                : dualClass || !hasJob ? $"Needs Lv {mission.Level} on {CosmicHelper.GetJobName(lowJob)}"
                : $"Needs Lv {mission.Level}";

            // These can be for a different class (Leveling + Relic Grind don't look at this, those only do their own)
            var everyClass = mode == ModeSelect.Standard && DoesEverything;
            var classAllowed = hasJob || (mission.IsProvisional ? everyClass
                : mission.IsCritical ? C.GrindOffClassRedAlert
                : everyClass && TypeOf(mission) == MissionTypes.Standard);
            var classProblem = !classAllowed ? wrongClass : FishingHandler.Problem(missionId, mission) ?? (hasJob && !dualClass ? null : MissingGearset());

            switch (mode)
            {
                case ModeSelect.Standard:
                    return tooLow ?? classProblem;

                case ModeSelect.RelicMode:
                    if (mission.IsProvisional)
                        return "Relic skips these";
                    if (mission.IsCritical && !C.Relic_IncludeCriticals)
                        return "Red alerts are off";
                    return tooLow ?? (hasJob ? classProblem : wrongClass);

                case ModeSelect.LevelMode:
                    if (!CosmicHelper.QuickLevelList.Contains(missionId))
                        return "Not a leveling mission";
                    if (!hasJob)
                        return wrongClass;
                    if (((dualClass ? tooLow : null) ?? classProblem) is { } problem)
                        return problem;

                    return mission.Level == LevelingTier(player.Level(job)) ? null : $"For Lv {mission.Level}";

                default:
                    return "This mode doesn't pick missions";
            }

            // It'd get stuck on trying to swap without one. That goes for the class you started on too, since it has to get back to that
            string? MissingGearset()
            {
                foreach (var needed in mission.Jobs.Append(job))
                {
                    if (player.HasGearset?.Invoke(needed) == false)
                        return $"No usable gearset for {CosmicHelper.GetJobName(needed)}";
                }
                return null;
            }
        }

        /// <summary>
        /// The dual class ones need both classes to be high enough + have a gearset. Null = it's fine (or it's not a dual class one)
        /// </summary>
        public static string? DualClassProblem(CosmicInfo.MissionEntry mission, MissionPlayer player)
        {
            if (mission.Jobs.Count < 2)
                return null;

            foreach (var job in mission.Jobs)
            {
                if (player.Level(job) < mission.Level)
                    return $"{CosmicHelper.GetJobName(job)} needs to be Lv {mission.Level}";
                if (player.HasGearset?.Invoke(job) == false)
                    return $"{CosmicHelper.GetJobName(job)} doesn't have a usable gearset";
            }
            return null;
        }

        /// <summary>Why it's ignoring some of the dual class ones that are on the board. Empty if it isn't</summary>
        public static string IgnoredDualClass(List<uint> basic, MissionPlayer player)
        {
            var problems = basic.Where(CosmicInfo.Missions.ContainsKey).Select(x => DualClassProblem(CosmicInfo.Missions[x], player)).OfType<string>().Distinct().ToList();
            return problems.Count == 0 ? "" : $"Ignoring the dual class ones: {string.Join(", ", problems)}";
        }

        /// <summary>Every mission that could get picked with this mode + class, on the planet you're on. Sorted by the job priority</summary>
        /// <param name="onlyAdded">Leave it empty to go by what the mode does</param>
        public static Dictionary<MissionKind, List<uint>> BuildLibrary(ModeSelect mode, MissionPlayer player, bool? onlyAdded = null)
        {
            var needsAdded = onlyAdded ?? UsesAddedList(mode);
            var library = Enum.GetValues<MissionKind>().ToDictionary(x => x, _ => new List<uint>());

            void Add(uint missionId, CosmicInfo.MissionEntry mission)
            {
                var list = library[KindOf(mission)];
                if (!list.Contains(missionId))
                    list.Add(missionId);
            }

            foreach (var (missionId, mission) in CosmicInfo.Missions)
            {
                if (mission.MapInfo.TerritoryId != player.Territory || !C.MissionConfig.TryGetValue(missionId, out var config))
                    continue;
                if (needsAdded && !config.Enabled)
                    continue;
                if (WhyItCantRun(missionId, mission, mode, player) != null)
                    continue;

                Add(missionId, mission);
            }

            foreach (var kind in library.Keys.ToList())
                library[kind] = library[kind].OrderBy(x => JobPriority(CosmicInfo.Missions[x])).ToList();

            return library;
        }

        /// <summary>Where the best class on the mission is in the job priority. Lower = sooner</summary>
        private static int JobPriority(CosmicInfo.MissionEntry mission) => mission.Jobs
            .Select(job => C.JobPrio.IndexOf(job))
            .Where(i => i >= 0)
            .DefaultIfEmpty(int.MaxValue)
            .Min();

        /// <summary>The missions of this type, in the order that they get checked</summary>
        public static List<uint> InOrder(Dictionary<MissionKind, List<uint>> library, MissionTypes type)
        {
            switch (type)
            {
                case MissionTypes.Critical:
                    return library[MissionKind.Critical];

                case MissionTypes.ToolMastery:
                    return library[MissionKind.Master];

                case MissionTypes.Standard:
                    MissionKind[] ranks = [MissionKind.Ex, MissionKind.A, MissionKind.B, MissionKind.C, MissionKind.D];
                    return ranks.SelectMany(x => library[x]).ToList();

                case MissionTypes.Provisional:
                    List<uint> provisionals = new();
                    foreach (var provisionalPrio in C.MissionPrio)
                    {
                        var kind = provisionalPrio switch
                        {
                            ProvisionalTypes.ProvisionalWeather => MissionKind.Weather,
                            ProvisionalTypes.ProvisionalSequential => MissionKind.Sequence,
                            ProvisionalTypes.ProvisionalTimed => MissionKind.Timed,
                            _ => MissionKind.Unknown
                        };

                        foreach (var jobId in C.JobPrio)
                        {
                            // Add missions that match this provisional type AND this job
                            foreach (var missionId in library[kind])
                            {
                                if (CosmicInfo.Missions[missionId].Jobs.Contains(jobId) && !provisionals.Contains(missionId))
                                    provisionals.Add(missionId);
                            }
                        }
                    }
                    return provisionals;

                default:
                    return [];
            }
        }

        /// <summary>
        /// The normal missions split up by class, in the order that they get checked: the class you started on, and then the rest by the class order. <br></br>
        /// The board only shows one class at a time, so each of these is its own check. Classes without any missions aren't in here
        /// (one with two classes is in both of them, since it could be on the board of either)
        /// </summary>
        public static List<(uint Job, List<uint> Missions)> StandardByClass(Dictionary<MissionKind, List<uint>> library, uint startingJob)
        {
            var missions = InOrder(library, MissionTypes.Standard);
            var others = missions.Where(x => !CosmicInfo.Missions[x].Jobs.Contains(startingJob)).ToList();

            List<(uint Job, List<uint> Missions)> classes = [(startingJob, missions.Except(others).ToList())];
            classes.AddRange(C.JobPrio.Union(CosmicHelper.SupportedJobs)
                .Where(x => x != startingJob)
                .Select(job => (job, others.Where(x => CosmicInfo.Missions[x].Jobs.Contains(job)).ToList())));
            return classes.Where(x => x.Missions.Count > 0).ToList();
        }

        /// <summary>Same library, but the only normal missions left in it are these</summary>
        public static Dictionary<MissionKind, List<uint>> WithStandard(Dictionary<MissionKind, List<uint>> library, List<uint> missions)
            => library.ToDictionary(x => x.Key, x => x.Key is MissionKind.Ex or MissionKind.A or MissionKind.B or MissionKind.C or MissionKind.D
                ? x.Value.Where(missions.Contains).ToList()
                : x.Value);

        /// <summary>If the basic tab is on this class. It could be a different one if you've been clicking around in it, or it's still loading</summary>
        public static bool BoardIsFor(uint job, List<uint> basic)
            => basic.Count > 0 && basic.All(x => CosmicInfo.Missions.TryGetValue(x, out var info) && info.Jobs.Contains(job));

        /// <summary>
        /// The order the types get checked in. Tool Mastery always gets checked at the end no matter what,
        /// so it's in here twice unless it's already last
        /// </summary>
        public static List<MissionTypes> CheckOrder()
        {
            var order = C.MissionTypePrio.ToList();
            if (order.LastOrDefault() != MissionTypes.ToolMastery)
                order.Add(MissionTypes.ToolMastery);
            return order;
        }

        /// <summary>If this type even gets looked at. Standard always does, since that's also where the ranks get unlocked from</summary>
        public static bool GetsChecked(MissionTypes type, List<uint> missions)
            => type == MissionTypes.Standard || (type != MissionTypes.DroneSearch && missions.Count > 0);

        /// <summary>Drone search is on + the planet you're on has it</summary>
        public static bool DroneSearchRuns(uint territory)
            => C.Cosmodrone_Run && MoonRegistery.TryGetMoon(territory, out var hub) && hub.HasCosmodrome;

        #region Other planets

        /// <param name="Missions">Everything to do over there. More than one if it's a sequence</param>
        /// <param name="Until">When it stops being up. Max if it's always up</param>
        internal sealed record AwayPick(uint MissionId, List<uint> Missions, DateTime Until, string Reason);

        // Getting there takes a bit. Once it's grabbed then it doesn't matter if the weather/time runs out
        private static readonly TimeSpan TimeToGetThere = TimeSpan.FromMinutes(3);

        /// <summary>It's up, and it will be for long enough to still get there</summary>
        public static bool EnoughTimeLeft(MissionWindow window) => !(window.Remaining < TimeToGetThere);

        /// <summary>The first weather/timed/sequence mission that's up on another planet, same order as the ones that are here</summary>
        /// <param name="early">Also counts if it starts within this long</param>
        public static AwayPick? PickElsewhere(ModeSelect mode, MissionPlayer player, Func<uint, bool> canGoTo, Func<uint, bool> skip, TimeSpan early)
        {
            var library = LibraryElsewhere(mode, player, canGoTo);
            var runnable = library.Values.SelectMany(x => x).ToHashSet();

            foreach (var missionId in WorthATrip(library))
            {
                if (skip(missionId))
                    continue;

                var mission = CosmicInfo.Missions[missionId];
                List<uint> needed = [.. mission.SequenceMissions_Previous.AsEnumerable().Reverse(), missionId];

                var windows = needed.Select(x => (Info: CosmicInfo.Missions[x], Window: MissionData.GetWindow(CosmicInfo.Missions[x]))).Where(x => x.Window.HasWindow).ToList();
                if (!windows.All(x => x.Window.IsUp ? EnoughTimeLeft(x.Window) : x.Window.Remaining <= early))
                    continue;

                var until = windows.Count == 0 ? DateTime.MaxValue : windows.Min(x => WindowEnd(x.Info, x.Window));
                var planet = MoonRegistery.GetDisplayName(mission.MapInfo.TerritoryId);
                return new(missionId, [.. needed, .. mission.SequenceMissions_Next.TakeWhile(runnable.Contains)], until,
                    $"It's in your missions, and {KindOf(mission)} was the highest thing in your priority order {(windows.All(x => x.Window.IsUp) ? "that's up" : "that's about to start")} on another planet ({planet})");
            }
            return null;
        }

        // Weather goes for 23m 20s at a time, and an Eorzea hour is 175 seconds
        public static DateTime WindowEnd(CosmicInfo.MissionEntry mission, MissionWindow window)
        {
            // No time on it means that it's staying up for longer than the forecast goes
            var left = window.Remaining ?? TimeSpan.FromHours(1);
            if (!window.IsUp)
                left += TimeSpan.FromSeconds(mission.IsWeather ? 1400 : (mission.EndTime + 24 - mission.StartTime) % 24 * 175);
            return DateTime.UtcNow + left;
        }

        /// <summary>
        /// The normal missions on another planet, for when there's nothing left to do on this one. Goes for the entire planet at once
        /// </summary>
        public static AwayPick? PickPlanet(ModeSelect mode, MissionPlayer player, Func<uint, bool> canGoTo, Func<uint, bool> skip)
        {
            foreach (var planet in MoonRegistery.TerritoryIds.Where(x => x != player.Territory && canGoTo(x)))
            {
                var library = BuildLibrary(mode, player with { Territory = planet });
                var missions = StandardByClass(library, player.Job).SelectMany(x => x.Missions).Distinct().Concat(library[MissionKind.Master]).Where(x => !skip(x)).ToList();
                if (missions.Count > 0)
                    return new(missions[0], missions, DateTime.MaxValue, $"There's nothing left to run here, and you have {missions.Count} of your missions left on {MoonRegistery.GetDisplayName(planet)}");
            }
            return null;
        }

        /// <summary>If there's anything on the other planets to go for, even if it's not up right now</summary>
        public static bool AnyElsewhere(ModeSelect mode, MissionPlayer player, Func<uint, bool> canGoTo, Func<uint, bool> skip)
        {
            return WorthATrip(LibraryElsewhere(mode, player, canGoTo)).Any(x => !skip(x));
        }

        /// <summary>The weather/timed/sequence missions that it can leave the planet for, in the order that they get checked</summary>
        /// <param name="elsewhere">From LibraryElsewhere</param>
        public static List<uint> WorthATrip(Dictionary<MissionKind, List<uint>> elsewhere)
        {
            // A sequence has to be done from the start, so it needs all of the ones before it
            var runnable = elsewhere.Values.SelectMany(x => x).ToHashSet();
            return InOrder(elsewhere, MissionTypes.Provisional)
                .Where(x => CosmicInfo.Missions[x].SequenceMissions_Previous.All(runnable.Contains))
                .ToList();
        }

        /// <summary>Everything that can run on the planets that you're NOT on</summary>
        public static Dictionary<MissionKind, List<uint>> LibraryElsewhere(ModeSelect mode, MissionPlayer player, Func<uint, bool> canGoTo)
        {
            var planets = MoonRegistery.TerritoryIds
                .Where(x => x != player.Territory && canGoTo(x))
                .Select(x => BuildLibrary(mode, player with { Territory = x }))
                .ToList();

            return Enum.GetValues<MissionKind>().ToDictionary(x => x, kind => planets
                .SelectMany(x => x[kind])
                .OrderBy(x => JobPriority(CosmicInfo.Missions[x]))
                .ToList());
        }

        #endregion

        #region Rerolling

        /// <summary>
        /// Which mission to grab + abandon, so that something else takes its spot. Null = the ranks that we're going for aren't on the board at all <br></br>
        /// Goes for the same rank as what we want. A and EX share their spots, so it swaps between those two
        /// </summary>
        public static (uint MissionId, MissionKind Rank)? PickReroll(Dictionary<MissionKind, List<uint>> library, List<uint> basic, ModeSelect mode, MissionPlayer player, RerollHistory history)
        {
            // Can't grab a dual class one unless both of the classes can do it, so those just get ignored
            var onBoard = basic.Where(x => CosmicInfo.Missions.TryGetValue(x, out var info) && DualClassProblem(info, player) == null).ToLookup(x => CosmicInfo.Missions[x].Rank switch
            {
                >= 5 => MissionKind.Ex,
                4 => MissionKind.A,
                3 => MissionKind.B,
                2 => MissionKind.C,
                _ => MissionKind.D,
            });

            if (RankToReroll() is not { } rank)
                return null;

            // The ones that we're not high enough for are only worth trying if there's nothing else
            var options = onBoard[rank].ToList();
            var highEnough = options.Where(x => CosmicInfo.Missions[x].Jobs.All(job => player.Level(job) >= CosmicInfo.Missions[x].Level)).ToList();
            if (highEnough.Count > 0)
                options = highEnough;

            // The dual class ones can start on the other class, so if there's something else then it doesn't have to swap just for a reroll
            var sameClass = mode is ModeSelect.LevelMode or ModeSelect.RelicMode
                ? options.Where(x => CosmicInfo.Missions[x].Jobs.First() == player.Job).ToList() : [];
            if (mode == ModeSelect.LevelMode && sameClass.Count > 0)
                options = sameClass;

            // If one has been sitting there for a while then it's just taking up a spot
            var stuck = options.Where(x => history.TimesSeen.GetValueOrDefault(x) >= RerollHistory.StuckAfter)
                .OrderByDescending(x => history.TimesSeen[x])
                .FirstOrDefault();
            if (stuck != 0)
                return (stuck, rank);

            // Relic still gets to the dual class ones through the stuck check, otherwise the ones without the right xp would never leave
            if (sameClass.Count > 0)
                options = sameClass;
            return (options[Random.Shared.Next(options.Count)], rank);

            bool Wants(MissionKind kind) => library[kind].Count > 0;
            MissionKind? FirstOnBoard(params MissionKind[] kinds) => kinds.Where(onBoard.Contains).Select(x => (MissionKind?)x).FirstOrDefault();

            MissionKind? RankToReroll()
            {
                if ((Wants(MissionKind.Ex) || Wants(MissionKind.A)) && FirstOnBoard(MissionKind.Ex, MissionKind.A) != null)
                {
                    var ex = onBoard[MissionKind.Ex].Count();
                    var a = onBoard[MissionKind.A].Count();
                    if (ex > 2 || a == 0)
                        return MissionKind.Ex;
                    if (a > 2 || ex == 0)
                        return MissionKind.A;
                    return history.LastRank == MissionKind.A ? MissionKind.Ex : MissionKind.A;
                }

                if (FirstOnBoard(new[] { MissionKind.B, MissionKind.C, MissionKind.D }.Where(Wants).ToArray()) is { } wanted)
                    return wanted;

                // Leveling only has the one mission, so if that rank isn't there yet it needs to go through the lower ones
                if (mode == ModeSelect.LevelMode)
                {
                    if (Wants(MissionKind.B))
                        return FirstOnBoard(MissionKind.C, MissionKind.D);
                    if (Wants(MissionKind.C))
                        return FirstOnBoard(MissionKind.D);
                }
                return null;
            }
        }

        #endregion

        #region Picking

        /// <summary>The mission that gets picked out of this type, or null if there's nothing for it and it moves onto the next type</summary>
        public static (uint MissionId, string Reason)? Pick(MissionTypes type, List<uint> missions, MissionBoard board, ModeSelect mode, MissionPlayer player, Action<string>? log = null) => mode switch
        {
            ModeSelect.LevelMode => PickForLeveling(missions, board, player, log),
            ModeSelect.RelicMode => PickForRelic(missions, board, player, log),
            ModeSelect.Standard => PickFirst(type, missions, board, log),
            _ => null,
        };

        // Standard just takes the first one that's available
        private static (uint, string)? PickFirst(MissionTypes type, List<uint> missions, MissionBoard board, Action<string>? log)
        {
            var available = type switch
            {
                MissionTypes.Standard => board.Basic,
                MissionTypes.Provisional => board.Provisional,
                MissionTypes.Critical => board.Critical,
                MissionTypes.ToolMastery => board.Mastery,
                _ => [],
            };
            log?.Invoke($"Checking missions for the following mode:\n" +
                $"Mode: {type}\n" +
                $"Loaded mission count: {missions.Count}\n" +
                $"Amount of available missions: {available.Count}");

            foreach (var missionId in missions)
            {
                if (available.Contains(missionId))
                    return (missionId, FirstReason(missionId));
            }

            log?.Invoke($"No missions were found for: {type}. Continuing on");
            return null;
        }

        public static string OtherClassReason(string reason, uint job)
            => $"{reason} for {CosmicHelper.GetJobName(job)}. There was nothing for the class you started on";

        private static string FirstReason(uint missionId)
        {
            var kind = KindOf(CosmicInfo.Missions[missionId]) switch
            {
                MissionKind.Critical => "Red Alert",
                MissionKind.Master => "Tool Mastery",
                MissionKind.Ex or MissionKind.A => "A Rank",
                MissionKind.B => "B Rank",
                MissionKind.C => "C Rank",
                MissionKind.D => "D Rank",
                var other => other.ToString(),
            };

            return $"It's in your missions, and {kind} was the highest thing in your priority order that was available";
        }

        public static (uint MissionId, string Reason)? PickForLeveling(List<uint> missions, MissionBoard board, MissionPlayer player, Action<string>? log)
        {
            var levelingMission = missions.FirstOrDefault();
            if (levelingMission != 0 && board.Basic.Contains(levelingMission))
                return (levelingMission, $"It's the Lv. {CosmicInfo.Missions[levelingMission].Level} leveling mission for your class");

            log?.Invoke("We seem to have not found the mission. Going to double check to make sure we have the tab unlocked");
            if (board.Basic.Count == 0)
                return null;

            var highestRank = board.Basic.Max(x => CosmicInfo.Missions[x].Rank);
            var level = player.Level(player.Job);
            uint missionId = 0;

            if (level >= 50 && highestRank < 2)
            {
                missionId = FirstToUnlock(x => x.Drank);
                log?.Invoke($"We need to unlock the Lv. 50 Missions [C Rank] so we get better exp gains. Mission: {missionId}");
            }
            else if (level >= 90 && highestRank < 3)
            {
                missionId = FirstToUnlock(x => x.CRank);
                log?.Invoke($"We need to unlock the Lv. 90 Missions [B Rank] so we get better exp gains. Mission: {missionId}");
            }

            if (missionId != 0)
                return (missionId, "It needs to be completed to unlock the next rank of missions");

            log?.Invoke("For one reason or another, we seem to have reached the bottom. Which either means rerolling for specific mission or just rerolling for unlocking purposes");
            return null;

            uint FirstToUnlock(Func<CosmicInfo.MissionEntry, bool> rankFilter) => board.Basic
                .Where(x => CosmicHelper.Unlock_MissionList.Contains(x))
                .Where(x => rankFilter(CosmicInfo.Missions[x]) && DualClassProblem(CosmicInfo.Missions[x], player) == null && FishingHandler.Problem(x, CosmicInfo.Missions[x]) == null)
                .Where(x => CosmicInfo.Missions[x].CompletionStatus is CosmicHelper.Status.None)
                .FirstOrDefault();
        }

        /// <summary>How badly each kind of tool xp is needed. If it's all done, then the last kind gets counted so it still has something to go for</summary>
        public static (Dictionary<int, float> Needs, bool AllDone) RelicNeeds(CosmicHelper.ClassInfo classInfo)
        {
            // Same numbers that the "XP I need" sort uses on the All Missions page
            var urgency = CosmicHelper.RelicUrgency(classInfo);
            var allDone = urgency.All(x => x.Value <= 0);
            if (allDone)
                urgency[urgency.LastOrDefault().Key] = 1;
            return (urgency, allDone);
        }

        public static bool GivesNeededXp(CosmicInfo.MissionEntry mission, Dictionary<int, float> needs)
            => mission.RewardInfo.RelicXpInfo.Any(x => needs.GetValueOrDefault(x.Key) > 0);

        /// <summary>Relic takes whichever available mission has the highest one of these</summary>
        public static float RelicScore(CosmicInfo.MissionEntry mission, Dictionary<int, float> needs)
            => mission.RewardInfo.RelicXpInfo.Sum(x => Math.Max(0, needs.GetValueOrDefault(x.Key) * x.Value));

        private static (uint, string)? PickForRelic(List<uint> missions, MissionBoard board, MissionPlayer player, Action<string>? log)
        {
            var classInfo = player.Tool(player.Job);

            var (urgency, allDone) = RelicNeeds(classInfo);
            log?.Invoke($"Relic mode was enabled. So going to do checks to see what exp we need. Current Stage is the max stage? {classInfo.Stage_Current == classInfo.Stage_Next}");
            foreach (var exp in classInfo.CurrentExp)
                log?.Invoke($"Kind: [{exp.Key}] | Current: {exp.Value.Current} / Needed: {exp.Value.Needed} | Max: {exp.Value.Max}");

            if (allDone)
                log?.Invoke("We seem to be completed with the exp, but also, I don't have a mode setup for score farming yet. So setting the last exp value to be 1 so it just grabs a mission");

            if (RankToUnlock(board, player, log) is { } unlock)
                return unlock;

            foreach (var exp in urgency)
                log?.Invoke($"{exp.Key} : Value: {exp.Value:N2}");

            uint bestMissionId = 0;
            float bestScore = float.NegativeInfinity;

            foreach (var missionId in missions)
            {
                if (!board.Basic.Contains(missionId) && !board.Provisional.Contains(missionId) && !board.Critical.Contains(missionId))
                    continue;

                var mission = CosmicInfo.Missions[missionId];
                if (!GivesNeededXp(mission, urgency))
                    continue;

                if (mission.Jobs.Any(x => player.Level(x) < mission.Level))
                {
                    log?.Invoke($"Skipping Mission: {missionId} due to not high enough lv [Mission: {mission.Level}]");
                    continue;
                }

                var score = RelicScore(mission, urgency);
                if (score > bestScore)
                {
                    bestScore = score;
                    bestMissionId = missionId;
                }
            }

            if (bestMissionId == 0)
            {
                log?.Invoke("We've searched through all the missions and none had the exp we needed, which means time to reoll WOOOO!");
                return null;
            }

            if (allDone)
                return (bestMissionId, "Your tool xp is all done, so it just took one that gives some");

            var neededXp = CosmicInfo.Missions[bestMissionId].RewardInfo.RelicXpInfo
                .Where(x => x.Value > 0 && urgency.GetValueOrDefault(x.Key) > 0)
                .OrderByDescending(x => urgency[x.Key] * x.Value)
                .Select(x => $"{CosmicHelper.ExpDictionary.GetValueOrDefault(x.Key, "?")}:{x.Value}");
            return (bestMissionId, $"It has the best tool xp that you still need out of what was available ({string.Join(", ", neededXp)})");
        }

        /// <summary>If the higher ranks aren't unlocked yet, then that comes before anything else in relic mode</summary>
        public static (uint MissionId, string Reason)? RankToUnlock(MissionBoard board, MissionPlayer player, Action<string>? log)
        {
            if (board.Basic.Count == 0)
                return null;

            var job = player.Job;
            var jobLv = player.Level(job);
            var highestRank = board.Basic.Max(x => CosmicInfo.Missions[x].Rank);

            if (jobLv >= 100 && highestRank < 4)
            {
                log?.Invoke("Hey! Lv 100 Missions still need to be unlocked, so going to check to see what need to do unlock those..");
                if (highestRank < 2)
                    return FirstIncomplete(x => x.Drank, "D Rank");
                if (highestRank < 3)
                    return FirstIncomplete(x => x.CRank, "C Rank");

                var bRanks = CosmicInfo.Missions.Values
                    .Where(x => x.MapInfo.TerritoryId == player.Territory && x.BRank && x.Jobs.Contains(job))
                    .ToList();
                var goldCount = bRanks.Count(x => x.CompletionStatus == CosmicHelper.Status.Gold);
                var completedCount = bRanks.Count(x => x.CompletionStatus > CosmicHelper.Status.None);
                log?.Invoke($"Woooooo B Ranks unlocked! Status | Gold [{goldCount} / 3] | Completed: [{completedCount} / 5]");

                if (goldCount < 3 && FirstNotGold(x => x.BRank, "B Rank") is { } gold)
                    return gold;
                return completedCount < 5 ? FirstIncomplete(x => x.BRank, "B Rank") : null;
            }

            if (jobLv >= 90 && highestRank < 3)
                return FirstIncomplete(x => x.CRank, "C Rank");
            if (jobLv >= 50 && highestRank < 2)
                return FirstIncomplete(x => x.Drank, "D Rank");

            return null;

            (uint, string)? FirstIncomplete(Func<CosmicInfo.MissionEntry, bool> rankFilter, string rank)
                => First(rankFilter, CosmicHelper.Status.Completed, $"It's not completed yet, and you need more {rank} completions to unlock the next rank");

            (uint, string)? FirstNotGold(Func<CosmicInfo.MissionEntry, bool> rankFilter, string rank)
                => First(rankFilter, CosmicHelper.Status.Gold, $"It's not gold yet, and you need more {rank} golds to unlock the next rank");

            (uint, string)? First(Func<CosmicInfo.MissionEntry, bool> rankFilter, CosmicHelper.Status below, string reason)
            {
                var missionId = board.Basic.FirstOrDefault(x => CosmicInfo.Missions[x].CompletionStatus < below && rankFilter(CosmicInfo.Missions[x])
                    && DualClassProblem(CosmicInfo.Missions[x], player) == null && FishingHandler.Problem(x, CosmicInfo.Missions[x]) == null);
                return missionId == 0 ? null : (missionId, reason);
            }
        }

        #endregion
    }
}
