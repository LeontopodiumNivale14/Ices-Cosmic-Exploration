using ICE.Utilities.Cosmic_Helper;
using ICE.Utility_Ex.Sheets;
using Newtonsoft.Json;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using static ICE.ConfigFiles.Config;

namespace ICE.Utilities
{
    /// <summary>Where a number came from</summary>
    internal enum TimeSource { Notes, BuiltIn, Shared, SameType, Own }

    internal enum RateKind { Score, Cosmocredits, PlanetCredits, Dronebits }

    /// <summary>What a mission gives per minute at one turnin</summary>
    /// <param name="Seconds">0 = there's no time for it, it's only a score that someone wrote down</param>
    /// <param name="Estimate">It's from the MIN/BTN twin. They want the same things, but the nodes are somewhere else</param>
    /// <param name="Solid">Enough runs to go by</param>
    /// <param name="From">The classes that the runs are from. Empty if they're not yours</param>
    /// <param name="KnownTier">The notes don't always say what to turn in at</param>
    internal sealed record MissionRate(TurninState Tier, double Seconds, int Runs, TimeSource Source, bool Estimate, bool Solid, bool KnownTier, List<uint> From,
        double Score, double Cosmocredits, double PlanetCredits, double Dronebits)
    {
        public double Of(RateKind kind) => kind switch
        {
            RateKind.Score => Score,
            RateKind.Cosmocredits => Cosmocredits,
            RateKind.PlanetCredits => PlanetCredits,
            _ => Dronebits,
        };
    }

    /// <summary>
    /// How long missions take + what that makes them give per minute. Everything that wants to know goes through here, so it's the same number everywhere. <br></br>
    /// Your own times go first, then your times on the same mission for a different class, then imported ones, the ones that come with the plugin, and then the notes
    /// </summary>
    internal static class MissionTimes
    {
        /// <summary>How many runs it takes before a number is worth trusting</summary>
        public const int MinRuns = 3;

        private const double ShortestTime = 5, LongestTime = 7200;
        private const double Outlier = 5; // Times longer than the usual one (or shorter, the other way around)
        private const double MostOutliers = 0.1; // If it's more of them than this, then that's just how long it takes sometimes

        private static readonly Dictionary<(uint MissionId, bool Shared), List<MissionRate>> cache = new();
        private static readonly Dictionary<(uint Group, TurninState Tier), (double Seconds, int Runs)> groupCache = new();
        private static readonly Dictionary<uint, uint> scoreCache = new();
        private static Dictionary<(uint Group, TurninState Tier), (double Seconds, int Runs)>? shared, builtIn;
        private static int builtFor;

        /// <summary>Goes up every time that something changed</summary>
        public static int Version { get; private set; }

        public static void SetDirty()
        {
            Version++;
            cache.Clear();
            groupCache.Clear();
            scoreCache.Clear();
            shared = null;
            builtIn = null;
        }

        #region Per minute

        /// <summary>The best one that there is for this mission. It only goes for one without a lot of runs if there's nothing better</summary>
        /// <param name="tier">Only this turnin. Null = whatever is best. Red alerts and Tool Mastery only have the one, so it doesn't matter for those</param>
        /// <param name="shared">All of the classes together, even if this one has enough runs by itself</param>
        public static MissionRate? Best(uint missionId, RateKind kind, TurninState? tier = null, bool shared = false)
        {
            if (!CosmicInfo.Missions.TryGetValue(missionId, out var mission))
                return null;

            var rates = Rates(mission, shared).Where(x => x.Of(kind) > 0).ToList();
            if (tier is { } wanted && !mission.IsCritical && !mission.IsMaster)
                rates = rates.Where(x => x.Tier == wanted || (x.Tier == TurninState.SequenceGold && wanted == TurninState.Gold)).ToList();

            // If it's a sequence then you have to do the entire thing, so only the last one doesn't say much
            var chain = rates.FirstOrDefault(x => x.Tier == TurninState.SequenceGold);
            if (chain != null)
                return chain;

            // The notes are better than one or two runs, but not better than a couple of them
            return rates.Where(x => x.Solid).MaxBy(x => x.Of(kind)) ?? rates.MaxBy(x => x.Of(kind));
        }

        private static List<MissionRate> Rates(CosmicInfo.MissionEntry mission, bool shared)
        {
            if (builtFor != CosmicInfo.Missions.Count)
            {
                builtFor = CosmicInfo.Missions.Count;
                SetDirty();
            }
            if (cache.TryGetValue((mission.Id, shared), out var rates))
                return rates;

            rates = new();
            foreach (var tier in TiersOf(mission))
            {
                if (Time(mission, tier, shared) is { } time)
                    rates.Add(ToRate(tier, time, Rewards(mission, tier)));
            }
            if (mission.IsSequence && mission.SequenceMissions_Previous.Count > 0 && ChainRate(mission, shared) is { } chain)
                rates.Add(chain);
            AddNote(mission, rates);

            return cache[(mission.Id, shared)] = rates;
        }

        public static List<TurninState> TiersOf(CosmicInfo.MissionEntry mission)
            => mission.IsMaster ? [TurninState.Master_Score]
            : mission.IsCritical ? [TurninState.Critical]
            : [TurninState.Bronze, TurninState.Silver, TurninState.Gold];

        private static (double Score, double Cosmo, double Planet, double Dronebits) Rewards(CosmicInfo.MissionEntry mission, TurninState tier)
        {
            var multiplier = tier switch
            {
                TurninState.Silver => 4,
                TurninState.Gold => 5,
                _ => 1,
            };
            if (!scoreCache.TryGetValue(mission.Id, out var score))
                scoreCache[mission.Id] = score = CosmicInfo.GroupScore(mission);
            var info = mission.RewardInfo;
            return (score * multiplier, info.CosmoCredit * multiplier, info.LunarCredit * multiplier, info.DronebitReward * multiplier);
        }

        private readonly record struct FoundTime(double Seconds, int Runs, TimeSource Source, bool Estimate, bool Solid, List<uint> From);

        private static MissionRate ToRate(TurninState tier, FoundTime time, (double Score, double Cosmo, double Planet, double Dronebits) give)
        {
            var perMinute = 60 / time.Seconds;
            return new(tier, time.Seconds, time.Runs, time.Source, time.Estimate, time.Solid, true, time.From,
                give.Score * perMinute, give.Cosmo * perMinute, give.Planet * perMinute, give.Dronebits * perMinute);
        }

        /// <summary>All of the missions before it + this one, on gold</summary>
        private static MissionRate? ChainRate(CosmicInfo.MissionEntry mission, bool shared)
        {
            var steps = mission.SequenceMissions_Previous.Append(mission.Id).Select(x => CosmicInfo.Missions[x]).ToList();
            var times = steps.Select(x => Time(x, TurninState.Gold, shared)).ToList();
            if (times.Any(x => x == null))
                return null;

            var give = steps.Select(x => Rewards(x, TurninState.Gold)).ToList();
            var found = new FoundTime(times.Sum(x => x!.Value.Seconds), times.Min(x => x!.Value.Runs), times.Min(x => x!.Value.Source), times.Any(x => x!.Value.Estimate), times.All(x => x!.Value.Solid),
                times.SelectMany(x => x!.Value.From).Distinct().Order().ToList());
            return ToRate(TurninState.SequenceGold, found, (give.Sum(x => x.Score), give.Sum(x => x.Cosmo), give.Sum(x => x.Planet), give.Sum(x => x.Dronebits)));
        }

        // It's only a score, and it only counts if there's no good time for the same turnin
        private static void AddNote(CosmicInfo.MissionEntry mission, List<MissionRate> rates)
        {
            var note = mission.BestSPM;
            if (note.SPM <= 0)
                return;

            var tier = mission.IsMaster || mission.IsCritical ? TiersOf(mission)[0]
                : mission.IsSequence && mission.SequenceMissions_Previous.Count > 0 ? TurninState.SequenceGold
                : note.Turnin is TurninState.None ? TurninState.Gold : note.Turnin;
            var timed = rates.FirstOrDefault(x => x.Tier == tier);
            if (timed is { Solid: true })
                return;

            // The rest of what it gives can still come from the one or two runs
            rates.Remove(timed!);
            rates.Add(new(tier, 0, 0, TimeSource.Notes, false, true, note.Turnin != TurninState.None || mission.IsMaster || mission.IsCritical, [], note.SPM, 0, 0, 0));
            if (timed != null)
                rates.Add(timed with { Score = 0 });
        }

        #endregion

        #region Times

        private static FoundTime? Time(CosmicInfo.MissionEntry mission, TurninState tier, bool onlyShared)
        {
            var gatherer = mission.IsGatherMission;
            var own = onlyShared ? default : Average(OwnTimes(mission, tier));
            // Different nodes, so for these even one of your own is better
            if (own.Runs >= (gatherer ? 1 : MinRuns))
                return new(own.Seconds, own.Runs, TimeSource.Own, false, own.Runs >= MinRuns, mission.Jobs);

            var group = GroupTime(mission, tier);
            if (group.Runs >= MinRuns)
                return new(group.Seconds, group.Runs, TimeSource.SameType, gatherer, true, ClassesWithRuns(mission, tier));

            shared ??= Combine(C.Imported_Times.Values.SelectMany(x => x));
            var imported = shared.GetValueOrDefault((mission.Group[0], tier));
            if (imported.Runs >= MinRuns)
                return new(imported.Seconds, imported.Runs, TimeSource.Shared, gatherer, true, []);

            // Never together with the other ones, these could be the same runs
            builtIn ??= Combine(Bundled);
            var plugin = builtIn.GetValueOrDefault((mission.Group[0], tier));
            if (plugin.Runs >= MinRuns)
                return new(plugin.Seconds, plugin.Runs, TimeSource.BuiltIn, gatherer, true, []);

            return own.Runs > 0 ? new(own.Seconds, own.Runs, TimeSource.Own, false, false, mission.Jobs)
                : group.Runs > 0 ? new(group.Seconds, group.Runs, TimeSource.SameType, gatherer, false, ClassesWithRuns(mission, tier))
                : imported.Runs > 0 ? new(imported.Seconds, imported.Runs, TimeSource.Shared, gatherer, false, [])
                : plugin.Runs > 0 ? new(plugin.Seconds, plugin.Runs, TimeSource.BuiltIn, gatherer, false, [])
                : null;
        }

        private static (double Seconds, int Runs) GroupTime(CosmicInfo.MissionEntry mission, TurninState tier)
        {
            var key = (mission.Group[0], tier);
            if (!groupCache.TryGetValue(key, out var time))
                groupCache[key] = time = Average(mission.Group.SelectMany(x => OwnTimes(CosmicInfo.Missions[x], tier)));
            return time;
        }

        private static List<uint> ClassesWithRuns(CosmicInfo.MissionEntry mission, TurninState tier) => mission.Group
            .Select(x => CosmicInfo.Missions[x]).Where(x => OwnTimes(x, tier).Any(IsTime))
            .SelectMany(x => x.Jobs).Distinct().Order().ToList();

        private static IEnumerable<MissionSettings.TurninData> OwnRecords(CosmicInfo.MissionEntry mission, TurninState tier)
            => !C.MissionConfig.TryGetValue(mission.Id, out var config) ? []
            : mission.IsMaster || mission.IsCritical ? config.TurninRecords
            : config.TurninRecords.Where(x => x.State == tier);

        private static IEnumerable<double> OwnTimes(CosmicInfo.MissionEntry mission, TurninState tier) => OwnRecords(mission, tier).Select(x => x.Time);

        /// <summary>How many times you've done it, or the same one on a different class</summary>
        public static int OwnRuns(CosmicInfo.MissionEntry mission, TurninState tier)
        {
            // These get turned in as soon as they can, so you don't get to pick
            var any = mission.Attributes.HasFlag(MissionAttributes.Score_TimeRemaining);
            return mission.Group.Select(x => CosmicInfo.Missions[x]).Sum(x => (any ? TiersOf(x) : [tier]).Sum(y => OwnTimes(x, y).Count(IsTime)));
        }

        /// <summary>From turning in the last one until this one started, so the rerolls + traveling. Null = not enough runs yet</summary>
        public static double? TimeBetween(CosmicInfo.MissionEntry mission)
        {
            var between = Average(mission.Group.SelectMany(x => C.MissionConfig.TryGetValue(x, out var config) ? config.TimesBetween : []), 0);
            return between.Runs >= MinRuns ? between.Seconds : null;
        }

        private static bool IsTime(double seconds) => seconds is >= ShortestTime and <= LongestTime;

        // The slow runs count too, otherwise it says that you get more than you really do. It's only for the one where you went afk
        private static (double Seconds, int Runs) Average(IEnumerable<double> times, double shortest = ShortestTime)
        {
            var sorted = times.Where(x => x >= shortest && x <= LongestTime).Order().ToList();
            if (sorted.Count == 0)
                return (0, 0);

            var middle = Middle(sorted);
            var normal = sorted.Where(x => x <= middle * Outlier && x >= middle / Outlier).ToList();
            if (sorted.Count - normal.Count > sorted.Count * MostOutliers)
                normal = sorted;
            return (normal.Average(), normal.Count);
        }

        private static double Middle(List<double> sorted)
            => sorted.Count % 2 == 1 ? sorted[sorted.Count / 2] : (sorted[sorted.Count / 2 - 1] + sorted[sorted.Count / 2]) / 2;

        #endregion

        #region Sharing

        private const string Prefix = "ICETIMES1:";
        private const int MaxTimes = 5000; // in one string
        private const int MaxImports = 50;
        private const int MaxText = 1_000_000, MaxUnpacked = 4_000_000;
        private const int MostRuns = 500; // So one person can't outweigh everyone else

        private static List<SharedTime>? bundled;

        /// <summary>The ones that come with the plugin. One line for each mission + turnin, so you can see what changed in git</summary>
        private static List<SharedTime> Bundled
        {
            get
            {
                if (bundled != null)
                    return bundled;

                bundled = [];
                using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("ICE.Resources.MissionTimes.txt");
                if (stream == null)
                    return bundled;

                using var reader = new StreamReader(stream);
                return bundled = ReadLines(reader.ReadToEnd());
            }
        }

        private const string FileHeader = "# mission,turnin,runs,seconds,gear stats";

        // What the copy button makes works in here too. Lines that don't make sense get skipped
        private static List<SharedTime> ReadLines(string text)
        {
            if (text.StartsWith(Prefix))
                return Read(text.Trim()) ?? [];

            var times = new List<SharedTime>();
            foreach (var line in text.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            {
                var parts = line.Split(',');
                if (line.StartsWith('#') || parts.Length is < 4 or > 5
                    || !uint.TryParse(parts[0], out var mission) || !Enum.TryParse<TurninState>(parts[1], out var tier) || !int.TryParse(parts[2], out var runs)
                    || !double.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out var seconds))
                    continue;

                int[]? stats = parts.Length == 5 ? parts[4].Split('/').Select(x => int.TryParse(x, out var stat) ? stat : -1).ToArray() : null;
                times.Add(new() { Mission = mission, Tier = tier, Runs = runs, Seconds = seconds, Stats = stats });
            }
            return times.Where(IsOkay).DistinctBy(x => (x.Mission, x.Tier)).ToList();
        }

        private static Dictionary<(uint, TurninState), (double, int)> Combine(IEnumerable<SharedTime> times) => times
            .Where(x => CosmicInfo.Missions.ContainsKey(x.Mission))
            .GroupBy(x => (CosmicInfo.Missions[x.Mission].Group[0], x.Tier))
            .ToDictionary(x => x.Key, x => (x.Sum(y => y.Seconds * y.Runs) / x.Sum(y => y.Runs), x.Sum(y => y.Runs)));

        /// <summary>Only the mission, the turnin, how many runs, the time, and your gear stats if it has those. Nothing about who you are</summary>
        private static List<SharedTime> OwnToShare()
        {
            var times = new List<SharedTime>();
            foreach (var mission in CosmicInfo.Missions.Values)
            {
                foreach (var tier in TiersOf(mission))
                {
                    var time = Average(OwnTimes(mission, tier));
                    if (time.Runs == 0)
                        continue;

                    var stats = OwnRecords(mission, tier).Select(x => x.Stats).OfType<int[]>().Where(x => x.Length == 3).ToList();
                    times.Add(new()
                    {
                        Mission = mission.Id,
                        Tier = tier,
                        Runs = Math.Min(time.Runs, MostRuns),
                        Seconds = Math.Round(time.Seconds, 1),
                        Stats = stats.Count == 0 ? null : Enumerable.Range(0, 3).Select(i => (int)Middle(stats.Select(x => (double)x[i]).Order().ToList())).ToArray(),
                    });
                }
            }
            return times;
        }

        /// <returns>What to put on the clipboard + how many times are in it. Null if you don't have any</returns>
        public static (string Text, int Count)? Export()
        {
            var times = OwnToShare();
            if (times.Count == 0)
                return null;

            using var packed = new MemoryStream();
            using (var deflate = new DeflateStream(packed, CompressionLevel.SmallestSize))
                deflate.Write(Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(times)));
            return (Prefix + Convert.ToBase64String(packed.ToArray()), times.Count);
        }

#if DEBUG
        /// <summary>Puts your own times in the file that comes with the plugin, so the next build has them. Only works on the pc that built it, since it needs the source</summary>
        public static (bool Worked, string Message) SaveToPlugin()
        {
            var times = OwnToShare().OrderBy(x => x.Mission).ThenBy(x => x.Tier).ToList();
            if (times.Count == 0)
                return (false, "You don't have any times yet");

            var folder = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(ThisFile()) ?? "", "..", "Resources"));
            if (!Directory.Exists(folder))
                return (false, $"Can't find the source of the plugin, it should be at {folder}");

            try
            {
                var file = Path.Combine(folder, "MissionTimes.txt");
                var before = (File.Exists(file) ? ReadLines(File.ReadAllText(file)) : []).ToDictionary(x => (x.Mission, x.Tier), ToLine);
                var changed = times.Count(x => before.TryGetValue((x.Mission, x.Tier), out var old) && old != ToLine(x));
                var added = times.Count(x => !before.ContainsKey((x.Mission, x.Tier)));
                var gone = before.Keys.Except(times.Select(x => (x.Mission, x.Tier))).Count();

                // Swaps it in at the end, so there's never half of a file
                var text = string.Join("\n", times.Select(ToLine).Prepend(FileHeader)) + "\n";
                File.WriteAllText($"{file}.tmp", text);
                File.Move($"{file}.tmp", file, true);

                // So you don't have to build it first to see them
                bundled = ReadLines(text);
                SetDirty();
                return (true, $"Saved {times.DistinctBy(x => x.Mission).Count():N0} missions ({times.Sum(x => x.Runs):N0} runs), these are in the next build.\n{added:N0} new, {changed:N0} changed, {gone:N0} gone since the last time");
            }
            catch (Exception e)
            {
                IceLogging.Error($"Couldn't save the times: {e.Message}", "Mission Times");
                return (false, "Couldn't save the file, check the log");
            }
        }

        // Has to get called from in here, since it's the path of whoever calls it
        private static string ThisFile([System.Runtime.CompilerServices.CallerFilePath] string path = "") => path;

        private static string ToLine(SharedTime time)
            => FormattableString.Invariant($"{time.Mission},{time.Tier},{time.Runs},{time.Seconds}{(time.Stats == null ? "" : $",{string.Join("/", time.Stats)}")}");
#endif

        /// <summary>These go in their own spot, so your own times never change</summary>
        public static (bool Worked, string Message) Import(string text)
        {
            text = text.Trim();
            if (Read(text) is not { Count: > 0 } times)
                return (false, "That's not something I can read. Copy the entire thing, it starts with ICETIMES1");

            var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..16];
            if (C.Imported_Times.ContainsKey(key))
                return (false, "You already have this one");
            if (C.Imported_Times.Count >= MaxImports)
                return (false, "You already have a lot of these, clear the imported ones first");

            C.Imported_Times[key] = times;
            C.Save();
            SetDirty();
            return (true, $"Imported {times.Count:N0} times");
        }

        public static void ClearImported()
        {
            C.Imported_Times.Clear();
            C.Save();
            SetDirty();
        }

        // This can come from anyone, so anything that doesn't make sense gets left out
        private static List<SharedTime>? Read(string text)
        {
            if (text.Length > MaxText || !text.StartsWith(Prefix))
                return null;

            try
            {
                using var packed = new MemoryStream(Convert.FromBase64String(text[Prefix.Length..]));
                using var deflate = new DeflateStream(packed, CompressionMode.Decompress);
                using var unpacked = new MemoryStream();
                var buffer = new byte[16_384];
                int read;
                while ((read = deflate.Read(buffer)) > 0)
                {
                    unpacked.Write(buffer, 0, read);
                    if (unpacked.Length > MaxUnpacked)
                        return null;
                }

                var times = JsonConvert.DeserializeObject<List<SharedTime>>(Encoding.UTF8.GetString(unpacked.ToArray()));
                return times?.Where(IsOkay).DistinctBy(x => (x.Mission, x.Tier)).Take(MaxTimes).ToList();
            }
            catch (Exception e)
            {
                IceLogging.Debug($"Couldn't read the times: {e.Message}", "Mission Times");
                return null;
            }
        }

        private static bool IsOkay(SharedTime? time)
            => time != null && CosmicInfo.Missions.TryGetValue(time.Mission, out var mission) && TiersOf(mission).Contains(time.Tier)
            && time.Runs is > 0 and <= MostRuns && IsTime(time.Seconds)
            && (time.Stats == null || (time.Stats.Length == 3 && time.Stats.All(x => x is >= 0 and < 100_000)));

        #endregion
    }
}
