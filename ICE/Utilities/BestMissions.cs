using ICE.Utilities.Cosmic_Helper;
using System.Collections.Generic;

namespace ICE.Utilities
{
    internal enum ClassKind { Crafters, Gatherers, Fisher }

    /// <summary>One line on the Best missions tab</summary>
    /// <param name="Missions">All of the ones that are the same thing. For crafters that's usually one for each class</param>
    /// <param name="Shown">The one that the number is for</param>
    /// <param name="Shared">The number is from all of the classes together, and not only the one that's shown</param>
    internal sealed record BestEntry(List<uint> Missions, uint Shown, bool Shared, MissionRate? Rate);

    /// <summary>Which missions are worth farming on every planet. It's all from the numbers in MissionTimes, so it changes by itself when those do</summary>
    internal static class BestMissions
    {
        /// <summary>Giving at least this much of what the best one that's always up gives makes it a good one too</summary>
        private const double GoodEnough = 0.8;

        private static readonly Dictionary<(uint MissionId, bool Shared), List<string>> tags = new();
        private static readonly HashSet<uint> good = new();
        private static readonly List<string> noTags = [];
        private static (int Version, int Missions) builtFrom = (-1, 0);

        // Which missions there are never changes, only the numbers do
        private static readonly Dictionary<(uint Planet, ClassKind Kind), List<List<uint>>> groups = new();
        private static int groupedFrom;

        /// <summary>Two at most. Never anything for the ones that don't have a number</summary>
        /// <param name="shared">Going by the number of all the classes together, same as on BestEntry</param>
        public static List<string> Tags(uint missionId, bool shared = false)
        {
            Refresh();
            return tags.GetValueOrDefault((missionId, shared)) ?? noTags;
        }

        public static bool IsGood(uint missionId)
        {
            Refresh();
            return good.Contains(missionId);
        }

        public static ClassKind KindOf(uint job) => job switch
        {
            18 => ClassKind.Fisher,
            16 or 17 => ClassKind.Gatherers,
            _ => ClassKind.Crafters,
        };

        /// <summary>No waiting on weather, the time, or a red alert. At most you have to reroll for them</summary>
        public static bool AlwaysUp(CosmicInfo.MissionEntry mission) => !mission.IsProvisional && !mission.IsCritical;

        /// <summary>Best one first, the ones without a number are at the end</summary>
        /// <param name="job">Crafters only: goes by what this class gets. Null = all of them together</param>
        public static List<BestEntry> List(uint planet, ClassKind kind, RateKind rate, uint? job) => Groups(planet, kind)
            .Select(x => ToEntry(x, kind, rate, job))
            .OrderByDescending(x => x.Rate?.Of(rate) ?? 0)
            .ToList();

        private static BestEntry ToEntry(List<uint> missions, ClassKind kind, RateKind rate, uint? job)
        {
            var own = job == null ? 0 : missions.FirstOrDefault(x => CosmicInfo.Missions[x].Jobs.Contains(job.Value));
            var shared = kind == ClassKind.Crafters && own == 0;
            var shown = own != 0 ? own : missions[0];
            return new(missions, shown, shared, MissionTimes.Best(shown, rate, shared: shared));
        }

        private static List<List<uint>> Groups(uint planet, ClassKind kind)
        {
            if (groupedFrom != CosmicInfo.Missions.Count)
            {
                groups.Clear();
                groupedFrom = CosmicInfo.Missions.Count;
            }
            if (!groups.TryGetValue((planet, kind), out var list))
            {
                groups[(planet, kind)] = list = CosmicInfo.Missions.Values
                    .Where(x => x.MapInfo.TerritoryId == planet && x.Jobs.Any(y => KindOf(y) == kind))
                    // The nodes are different for MIN and BTN, so those stay apart
                    .GroupBy(x => kind == ClassKind.Crafters ? x.Group[0] : x.Id)
                    .Select(x => x.Select(y => y.Id).Order().ToList())
                    .ToList();
            }
            return list;
        }

        private static void Refresh()
        {
            var source = (MissionTimes.Version, CosmicInfo.Missions.Count);
            if (source == builtFrom)
                return;
            builtFrom = source;
            tags.Clear();
            good.Clear();

            foreach (var planet in CosmicInfo.Missions.Values.Select(x => x.MapInfo.TerritoryId).Distinct().ToList())
            {
                foreach (var job in CosmicHelper.SupportedJobs)
                    AddTags(planet, KindOf(job), job);
                AddTags(planet, ClassKind.Crafters, null);
            }
            foreach (var mission in CosmicInfo.Missions.Values.Where(x => x.BestSPM.SPM > 0))
                good.Add(mission.Id);
        }

        private static void AddTags(uint planet, ClassKind kind, uint? job)
        {
            var scores = Solid(RateKind.Score);
            var always = scores.FirstOrDefault(x => AlwaysUp(CosmicInfo.Missions[x.Missions[0]]));
            Tag(scores.FirstOrDefault(), job, "Best score");
            Tag(always, job, "Best any time");
            Tag(Solid(RateKind.Dronebits).FirstOrDefault(), job, "Best dronebits");

            if (always == null || job == null)
                return;
            foreach (var entry in scores.Where(x => x.Rate!.Score >= always.Rate!.Score * GoodEnough))
                good.UnionWith(entry.Missions.Where(x => IsFor(x, job)));

            // One or two runs could've just been lucky, so those don't get to be the best
            List<BestEntry> Solid(RateKind rate) => List(planet, kind, rate, job)
                .Where(x => x.Rate is { Solid: true } && IsFor(x.Shown, job) && !x.Missions.All(UnsupportedMissions.Ids.Contains))
                .ToList();
        }

        private static bool IsFor(uint missionId, uint? job) => job == null || CosmicInfo.Missions[missionId].Jobs.Contains(job.Value);

        private static void Tag(BestEntry? entry, uint? job, string tag)
        {
            foreach (var missionId in entry?.Missions.Where(x => IsFor(x, job)) ?? [])
            {
                if (!tags.TryGetValue((missionId, job == null), out var list))
                    tags[(missionId, job == null)] = list = [];
                if (list.Count < 2 && !list.Contains(tag))
                    list.Add(tag);
                if (job != null)
                    good.Add(missionId);
            }
        }
    }
}
