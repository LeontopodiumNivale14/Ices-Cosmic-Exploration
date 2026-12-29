using ICE.Utilities.Cosmic_Helper;
using ICE.Utility_Ex;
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
    internal sealed record MissionPlayer(uint Job, uint Territory, Func<uint, int> Level, Func<uint, CosmicHelper.ClassInfo> Tool, bool Pretend = false)
    {
        public static MissionPlayer Real(uint job)
        {
            // Reads every class at once, so only doing that when something asks for it
            var tools = new Lazy<Dictionary<uint, CosmicHelper.ClassInfo>>(CosmicHelper.Cosmic_ClassInfo);
            return new(job, Player.Territory.RowId, x => Player.GetLevel((Job)x), x => tools.Value[x]);
        }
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

        /// <summary>Why this mission would get skipped. Null = it can run. Doesn't look at if it's added or not</summary>
        public static string? WhyItCantRun(uint missionId, CosmicInfo.MissionEntry mission, ModeSelect mode, MissionPlayer player)
        {
            var job = player.Job;
            if (mission.MapInfo.TerritoryId != player.Territory)
                return $"On {MoonRegistery.GetDisplayName(mission.MapInfo.TerritoryId)}";

            var hasJob = mission.Jobs.Contains(job);
            var wrongClass = $"Needs {string.Join(" / ", mission.Jobs.Select(CosmicHelper.GetJobName))}";
            var tooLow = Math.Min(player.Level(mission.Jobs.First()), player.Level(mission.Jobs.Last())) < mission.Level
                ? $"Needs Lv {mission.Level}"
                : null;

            // Provisional + red alerts can be for a different class, as long as you have that turned on
            var classAllowed = hasJob || (mission.IsProvisional ? C.GrindAllProvisionals : mission.IsCritical && C.GrindOffClassRedAlert);

            switch (mode)
            {
                case ModeSelect.Standard:
                    return tooLow ?? (classAllowed ? null : wrongClass);

                case ModeSelect.RelicMode:
                    if (mission.IsProvisional)
                        return "Relic skips these";
                    if (mission.IsCritical && !C.Relic_IncludeCriticals)
                        return "Red alerts are off";
                    return tooLow ?? (hasJob ? null : wrongClass);

                case ModeSelect.LevelMode:
                    if (!CosmicHelper.QuickLevelList.Contains(missionId))
                        return "Not a leveling mission";
                    if (!hasJob)
                        return wrongClass;

                    return mission.Level == LevelingTier(player.Level(job)) ? null : $"For Lv {mission.Level}";

                case ModeSelect.MissionGoldMode:
                    if (CosmicHandler.IsMissionGold(missionId))
                        return "Already gold";
                    return classAllowed ? null : wrongClass;

                default:
                    return "This mode doesn't pick missions";
            }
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

                // Can't get gold on a sequence without the rest of the chain, so those need to come along even if they're gold already
                if (mode == ModeSelect.MissionGoldMode && mission.IsProvisional)
                {
                    foreach (var linked in mission.SequenceMissions_Previous.Concat(mission.SequenceMissions_Next))
                    {
                        if (CosmicInfo.Missions.TryGetValue(linked, out var linkedMission))
                            Add(linked, linkedMission);
                    }
                }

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
        public static List<uint> InOrder(Dictionary<MissionKind, List<uint>> library, MissionTypes type, ModeSelect mode)
        {
            switch (type)
            {
                case MissionTypes.Critical:
                    return library[MissionKind.Critical];

                case MissionTypes.ToolMastery:
                    return library[MissionKind.Master];

                case MissionTypes.Standard:
                    MissionKind[] ranks = [MissionKind.Ex, MissionKind.A, MissionKind.B, MissionKind.C, MissionKind.D];
                    if (mode == ModeSelect.MissionGoldMode)
                        ranks = [MissionKind.D, MissionKind.C, MissionKind.B, MissionKind.A, MissionKind.Ex];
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

        #region Picking

        /// <summary>The mission that gets picked out of this type, or null if there's nothing for it and it moves onto the next type</summary>
        public static (uint MissionId, string Reason)? Pick(MissionTypes type, List<uint> missions, MissionBoard board, ModeSelect mode, MissionPlayer player, Action<string>? log = null) => mode switch
        {
            ModeSelect.LevelMode => PickForLeveling(missions, board, player, log),
            ModeSelect.RelicMode => PickForRelic(missions, board, player, log),
            ModeSelect.Standard or ModeSelect.MissionGoldMode => PickFirst(type, missions, board, mode, log),
            _ => null,
        };

        // Standard + Gold both just take the first one that's available
        private static (uint, string)? PickFirst(MissionTypes type, List<uint> missions, MissionBoard board, ModeSelect mode, Action<string>? log)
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
                    return (missionId, FirstReason(missionId, mode));
            }

            log?.Invoke($"No missions were found for: {type}. Continuing on");
            return null;
        }

        private static string FirstReason(uint missionId, ModeSelect mode)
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
            var source = mode != ModeSelect.MissionGoldMode ? "It's in your missions"
                : CosmicHandler.IsMissionGold(missionId) ? "It's part of a sequence that isn't all gold yet"
                : "It's not gold yet";

            return $"{source}, and {kind} was the highest thing in your priority order that was available";
        }

        private static (uint, string)? PickForLeveling(List<uint> missions, MissionBoard board, MissionPlayer player, Action<string>? log)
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
                .Where(x => rankFilter(CosmicInfo.Missions[x]))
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
        private static (uint, string)? RankToUnlock(MissionBoard board, MissionPlayer player, Action<string>? log)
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
                var missionId = board.Basic.FirstOrDefault(x => CosmicInfo.Missions[x].CompletionStatus < below && rankFilter(CosmicInfo.Missions[x]));
                return missionId == 0 ? null : (missionId, reason);
            }
        }

        #endregion
    }
}
