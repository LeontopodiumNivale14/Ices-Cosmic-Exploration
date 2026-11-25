using ECommons.GameHelpers;
using ICE.Utilities.Cosmic_Helper;
using ICE.Utilities.GatheringHelper;
using ICE.Utilities.GatheringHelper.RouteLoader;
using MissionCandidate = (uint id, ICE.Utilities.Cosmic_Helper.CosmicHelper.CosmicInfo m, (bool Golded, double Rate, double AvgTime) rec);
using System.Collections.Generic;

namespace ICE.Utilities.Dailies;

/// <summary>
/// The Dailies mode's decisions: which class and which mission to do next, following the character's perk
/// priorities (DailiesPerks). Reads game state only; Task_Dailies acts on the plan, and the debug tab shows it.
/// </summary>
public static class DailiesPlanner
{
    public const int MaxClassLevel = 100;
    private const uint FirstJob = 8;  // CRP
    private const uint LastJob = 18;  // FSH

    public class ClassEval
    {
        public uint Job;
        public string Abbrev = "";
        public int Level;
        public bool IsLeveling => Level < MaxClassLevel;
        public bool IsGatherer => Job >= 16; // MIN, BTN, FSH
        /// <summary>
        /// "DoL on max research bonus": a DoL class only works on a tier at the max bonus (150%), so the slower
        /// DoL missions never take a tier's 0/50/100% slots. True when this class should wait.
        /// </summary>
        public bool WaitsForMaxBonus => C.Dailies_DoLAtMaxBonus && IsGatherer && NextThreshold > 0 && BonusPct < 150;
        public int HighestUnlockedRank;          // 0 none, 1 D, 2 C, 3 B, 4 A
        public Dictionary<uint, int> RankDone = new();   // rank -> missions of this class ever completed (incl. golded)
        public Dictionary<uint, int> RankGold = new();   // rank -> missions of this class ever golded
        public double PickGoldOdds = -1;
        /// <summary>Share of completed missions of this rank that this character golded; -1 = no record yet.</summary>
        public double GoldOdds(uint rank)
            => RankDone.TryGetValue(rank, out var d) && d > 0 ? (double)RankGold.GetValueOrDefault(rank) / d : -1;
        public bool ResearchAvailable;
        public int RelicStage;
        public int NextThreshold;                // 0 when maxed
        public int OthersAtThreshold;
        public int BonusPct;
        public bool CanCompleteHere;             // relic stage below this moon's cap
        public List<int> NeedTypes = new();      // research types with Current < Needed
        public List<int> BankTypes = new();      // research types with Current < Max (and not in NeedTypes)
        public Dictionary<int, int> NeedLeft = new(); // type -> Needed - Current
        public Dictionary<int, int> NeedTotal = new(); // type -> Needed
        public Dictionary<int, int> MaxLeft = new();  // type -> Max - Current (all types with room left)
        public bool FinalLevel;                  // working on the last relic level: research past Needed is wasted
        public int PickNeededAmount;             // usable research from the pick (needed, plus banked up to Max)
        public double PickResearchValue;         // see ResearchValue
        /// <summary>Research type -> value per point for this class, the same on every moon (see ResearchWeights).</summary>
        public Dictionary<int, double> ResearchWeights = new();
        /// <summary>Research type -> total the class's missions on all moons give (the supply side of ResearchWeights).</summary>
        public Dictionary<int, int> ResearchSupply = new();
        /// <summary>The missions counted for ResearchSupply.</summary>
        public List<uint> SupplyMissions = new();
        public List<uint> EligibleMissions = new();
        public int NeedMissionCount;
        public int BankMissionCount;
        // What the class keys compare, from the picked mission.
        public double PickGoldPref;
        public uint PickSpawns;                  // the ungolded sequential this pick unlocks (0 = none)
        public int PickGoldChainOrder;
        public int PickCreditPref;
        public uint PickCosmo;
        public uint PickLunar;
        public uint PickTokens;
        public uint PickDronebits;
        public double PickExpectedSeconds;
        public bool PickTimeEstimated;
        public bool LowerRanksAllowed;           // ungolded D/C/B for a level-100 class (Gold above Credit)
        public bool LowerRanksForRelic;          // any D/C/B for a level-100 class: Relic on, 0 golds (no chain to lose)
        public bool DualAllowed;                 // dual-class missions (Gold above Credit; other class level 100)
        public bool PickIsCritical;
        public int PickTier;                     // travel tier: 2 here (DoH always), 1 area, 0 far
        public bool PickNearDoL;                 // a DoL mission in the vicinity (the case where staying put matters)
        public bool PickPreferredCritical;
        public bool IsCandidate;
        public string Reason = "";
        public uint PickedMission;
        public string PickedMissionNote = "";
        /// <summary>Every mission the pick was chosen from, best first (Pool[0] is the pick).</summary>
        public List<PoolEntry> Pool = new();
    }

    /// <summary>One mission in a class's pool, with what the keys compared (for the debug tab).</summary>
    /// <param name="Research">Research it gives: "III +8 (need), IV +5".</param>
    /// <param name="Distance">Straight line to its nearest node / spot (DoL only).</param>
    /// <param name="MapDistance">Straight line to the edge of its circle on the map (DoL only; decides the tier).</param>
    /// <param name="Xp">XP weight for a leveling class (see XpWeight); 0 for a level-100 class.</param>
    /// <param name="Seconds">Expected seconds to a gold (see ExpectedSeconds); Estimated when ICE has no record.</param>
    public record PoolEntry(uint Id, string Research, int Usable, double Value, double Xp, int Tier, float? Distance, float? MapDistance, double GoldRate,
        double Seconds, bool Estimated);

    public class Plan
    {
        public uint Territory;
        public string MoonName = "";
        public int MoonCap;
        public List<int> Thresholds = new();
        public List<ClassEval> Classes = new();
        public List<ClassEval> Order = new();
        public int? ChainCount;
        public List<DailiesPerk> Perks = new();
        public bool LevelingAllowed;
        public string LevelingNote = "";
        public bool GoldAboveCredit;            // Gold ranks above every enabled chain perk (Credit, Dronebits)
        public bool DronebitsCapped;
        public bool CosmoCapped;                // Cosmocredit at its cap: more is wasted
        public bool MoonCapped;                 // this moon's credit at its cap
        public HashSet<uint> CriticalsUp = new();
        public HashSet<uint> ProvisionalsUp = new();
        public DailiesHardMissions Hard = new();
        public List<string> Notes = new();
        public bool AtHub;                      // every DoL mission counts as area (see Location)

        /// <summary>The next pick: the first class in the order that has a mission; null when nothing fits.</summary>
        public ClassEval? Next => Order.FirstOrDefault(c => c.PickedMission != 0);
        /// <summary>Gold chain for decisions: -1 when unknown (treated as a running chain, the safe side).</summary>
        public int Chain => ChainCount ?? -1;
        /// <summary>A chain perk (Credit, Dronebits) is enabled, so missions that would break the chain rank lower.</summary>
        public bool ChainProtected => DailiesPerks.ChainPerks.Any(Perks.Contains);
    }

    /// <param name="boards">Missions last seen on each class's board (job id → mission ids). The board shows
    /// only a subset of a class's missions, so picks are limited to it when known.</param>
    /// <param name="criticalsUp">Critical missions currently up (from the mission window), if known.</param>
    public static Plan Evaluate(int? chainCount, IReadOnlyDictionary<uint, HashSet<uint>> boards, IReadOnlySet<uint>? doneToday = null,
        IReadOnlySet<uint>? criticalsUp = null, bool dronebitsCapped = false, IReadOnlySet<uint>? provisionalsUp = null)
    {
        var plan = new Plan
        {
            Territory = Player.Territory.RowId,
            ChainCount = chainCount,
            Perks = DailiesPerks.Current(),
        };
        var chain = chainCount ?? -1; // -1 = unknown: treated as a running chain (safe side)
        _locationCache.Clear();
        _banded.Clear();
        plan.AtHub = _atHub = AtHub();

        plan.DronebitsCapped = dronebitsCapped;
        // Credit caps (HUD): at a cap that currency is wasted, so the Credit perk stops counting it
        // (like Dronebits). Both capped: Credit only keeps its chain-safety ordering.
        if (DailiesReader.TryReadCredits(out var cosmo, out var cosmoCap, out var moonCredit, out var moonCreditCap))
        {
            plan.CosmoCapped = cosmo >= cosmoCap;
            plan.MoonCapped = moonCreditCap > 0 && moonCredit >= moonCreditCap;
            if (plan.CosmoCapped || plan.MoonCapped)
                plan.Notes.Add($"At the cap: {string.Join(" and ", new[] { plan.CosmoCapped ? $"Cosmocredit {cosmo}/{cosmoCap}" : null, plan.MoonCapped ? $"moon credit {moonCredit}/{moonCreditCap}" : null }.Where(x => x != null))}; the Credit perk ignores {(plan.CosmoCapped && plan.MoonCapped ? "credit amounts" : "it")}.");
        }

        // Leveling breaks the chain (D/C/B). Above every chain perk (Credit, Dronebits): allowed anyway.
        // Otherwise only at 0 golds.
        var levelingOn = plan.Perks.Contains(DailiesPerk.Leveling);
        var levelingFirst = DailiesPerks.AboveChainPerks(plan.Perks, DailiesPerk.Leveling);
        var topChain = DailiesPerks.TopChainPerk(plan.Perks);
        plan.LevelingAllowed = levelingOn && (chain == 0 || levelingFirst);
        plan.LevelingNote = !levelingOn ? "Leveling off."
            : chain == 0 ? "Chain at 0: leveling classes take part."
            : levelingFirst ? $"Leveling ranks above {(topChain?.ToString() ?? "the chain perks")}: leveling classes take part (a D/C/B mission breaks the {chain}-gold chain)."
            : chain < 0 ? "Chain unknown: no leveling (safe side)."
            : $"Chain at {chain} and {topChain} ranks above Leveling: no leveling until the chain is at 0.";

        // EX, EX+ and provisional missions only with the character's opt-in: whether a character can gold them
        // depends on gear, melds, soul crystal, food/tincture — the player knows, the planner can't tell.
        plan.GoldAboveCredit = DailiesPerks.AboveChainPerks(plan.Perks, DailiesPerk.Gold);
        plan.Hard = DailiesHardMissions.Current();
        BuildSpawners(plan);
        if (criticalsUp != null)
            plan.CriticalsUp = criticalsUp.ToHashSet();
        if (provisionalsUp != null)
            plan.ProvisionalsUp = provisionalsUp.ToHashSet();

        if (CosmicMoonRegistry.ByTerritoryId.TryGetValue(plan.Territory, out var moon))
        {
            plan.MoonName = moon.DisplayName;
            plan.MoonCap = moon.MaxRelicStage;
        }
        else
        {
            plan.Notes.Add("Not on a Cosmic Exploration moon; results are for reference only.");
            plan.MoonCap = CosmicMoonRegistry.HighestMaxRelicStage;
        }

        plan.Thresholds = CosmicMoonRegistry.All.Select(m => m.MaxRelicStage).Distinct().OrderBy(x => x).ToList();

        var classInfo = CosmicHelper.Cosmic_ClassInfo();

        // Relic stage per class first, so the bonus can count the others.
        var stages = new Dictionary<uint, int>();
        for (var job = FirstJob; job <= LastJob; job++)
            stages[job] = classInfo.TryGetValue(job, out var ci) ? ci.Stage_Current : 0;

        for (var job = FirstJob; job <= LastJob; job++)
        {
            var eval = new ClassEval
            {
                Job = job,
                Abbrev = ((Job)job).ToString(),
                Level = Player.GetLevel((Job)job),
            };

            ComputeUnlocks(eval);
            // Achievement first (Gold above Credit): ungolded D/C/B are reliable golds; the chain cost is accepted.
            eval.LowerRanksAllowed = plan.GoldAboveCredit && !eval.IsLeveling;
            // Relic at 0 golds: no chain to lose, so a D/C/B with better research can compete with the A missions.
            eval.LowerRanksForRelic = plan.Perks.Contains(DailiesPerk.Relic) && plan.Chain == 0 && !eval.IsLeveling;
            // Dual-class missions are part of the all-gold achievement: in the pool when Gold is above the chain perks.
            eval.DualAllowed = plan.GoldAboveCredit && !eval.IsLeveling && eval.HighestUnlockedRank >= 4;
            ComputeRelic(eval, classInfo, stages, plan);
            ComputeMissions(eval, plan);

            if (eval.Level < 10)
                eval.Reason = "Below level 10";
            else if (eval.EligibleMissions.Count == 0)
                eval.Reason = eval.IsLeveling ? "No D/C/B missions here at this level" : "No regular A-rank missions here";
            else if (!eval.IsLeveling && eval.HighestUnlockedRank < 4)
                eval.Reason = "Level 100 but class A not unlocked";
            else if (eval.IsLeveling && !plan.LevelingAllowed)
                eval.Reason = "Leveling class (leveling not allowed now)";
            else
                eval.IsCandidate = true;

            plan.Classes.Add(eval);
        }

        foreach (var c in plan.Classes.Where(c => c.IsCandidate))
            PickMission(c, plan, boards, doneToday);

        // Class order: classes with a pick first; an ungolded critical that's up (scarce, fast, chain-neutral, with Gold
        // on and serving every perk above Gold); then each enabled perk in priority order; then fallbacks.
        var keys = new List<Func<ClassEval, double>> { c => c.PickedMission != 0 ? 1 : 0, c => c.PickPreferredCritical ? 1 : 0 };
        foreach (var perk in plan.Perks)
            keys.AddRange(ClassKeys(perk, plan));
        keys.Add(c => c.PickTier);                             // less travel, whatever the perks
        keys.Add(c => -c.PickExpectedSeconds);                 // then the quickest gold (see ExpectedSeconds)
        keys.Add(c => -c.Job);
        plan.Order = OrderByKeys(plan.Classes.Where(c => c.IsCandidate), keys);

        if (classInfo.Values.All(ci => ci.CurrentExp.Count == 0))
            plan.Notes.Add("No research data read (Cosmic Research not available, or not on a DoH/DoL job / not on a moon). Relic ordering is skipped.");

        return plan;
    }

    // ---------- per-class pieces ----------

    /// <summary>A D/C/B mission for a level-100 class: any at 0 golds with Relic on, else ungolded with Gold first.</summary>
    private static bool LowerRankCounts(ClassEval eval, uint id)
        => eval.LowerRanksForRelic || (eval.LowerRanksAllowed && CosmicHandler.MissionStatus(id) != CosmicHelper.Status.Gold);

    private static bool IsStandard(CosmicHelper.CosmicInfo m)
        => !m.IsProvisional && !m.IsCritical && !m.IsMaster;

    private static void ComputeUnlocks(ClassEval eval)
    {
        // Wiki rules: C = 3 unique D completed (lv 50), B = 4 unique C completed (lv 90),
        // A = 5 unique B completed with 3 gold (lv 100). Unlocks are per class, on every moon.
        int done(uint rank) => CosmicHelper.SheetMissionDict.Values.Count(m =>
            m.Jobs.Contains(eval.Job) && m.Rank == rank && IsStandard(m)
            && CosmicHandler.MissionStatus(m.MissionId) >= CosmicHelper.Status.Completed);
        int gold(uint rank) => CosmicHelper.SheetMissionDict.Values.Count(m =>
            m.Jobs.Contains(eval.Job) && m.Rank == rank && IsStandard(m)
            && CosmicHandler.MissionStatus(m.MissionId) == CosmicHelper.Status.Gold);

        // Also this character's own gold record per tier for this class: a real per-character signal of how likely
        // a gold is, reflecting gear, melds and food. Flags only say "ever completed / ever golded", so it flatters a
        // little (a miss followed by a gold counts as golded).
        for (uint r = 1; r <= 6; r++)
        {
            eval.RankDone[r] = done(r);
            eval.RankGold[r] = gold(r);
        }

        var highest = 0;
        if (eval.Level >= 10) highest = 1;
        if (eval.Level >= 50 && eval.RankDone[1] >= 3) highest = 2;
        if (eval.Level >= 90 && eval.RankDone[2] >= 4) highest = 3;
        if (eval.Level >= 100 && (eval.RankDone[4] + eval.RankDone[5] > 0 || (eval.RankDone[3] >= 5 && eval.RankGold[3] >= 3))) highest = 4;
        eval.HighestUnlockedRank = highest;
    }

    private static void ComputeRelic(ClassEval eval, Dictionary<uint, CosmicHelper.ClassInfo> classInfo,
        Dictionary<uint, int> stages, Plan plan)
    {
        if (!classInfo.TryGetValue(eval.Job, out var ci))
            return;

        eval.RelicStage = ci.Stage_Current;
        eval.ResearchAvailable = ci.CurrentExp.Count > 0;
        eval.CanCompleteHere = eval.RelicStage < plan.MoonCap;
        (eval.ResearchWeights, eval.ResearchSupply, eval.SupplyMissions) = ResearchWeights(eval, ci, plan);

        eval.NextThreshold = plan.Thresholds.FirstOrDefault(t => t > eval.RelicStage);
        if (eval.NextThreshold > 0)
        {
            eval.OthersAtThreshold = stages.Count(kv => kv.Key != eval.Job && kv.Value >= eval.NextThreshold);
            eval.BonusPct = eval.OthersAtThreshold switch
            {
                0 => 0,
                <= 2 => 50,
                <= 4 => 100,
                _ => 150,
            };
        }

        eval.FinalLevel = eval.RelicStage + 1 >= plan.Thresholds.Max();
        foreach (var (type, exp) in ci.CurrentExp)
        {
            if (exp.Max > exp.Current)
                eval.MaxLeft[type] = exp.Max - exp.Current;
            if (exp.Needed > 0 && exp.Current < exp.Needed)
            {
                eval.NeedTypes.Add(type);
                eval.NeedLeft[type] = exp.Needed - exp.Current;
                eval.NeedTotal[type] = exp.Needed;
            }
            else if (exp.Max > 0 && exp.Current < exp.Max)
            {
                eval.BankTypes.Add(type);
            }
        }
    }

    private static void ComputeMissions(ClassEval eval, Plan plan)
    {
        var goldOn = plan.Perks.Contains(DailiesPerk.Gold);
        foreach (var (id, m) in CosmicHelper.SheetMissionDict)
        {
            if (m.TerritoryId != plan.Territory)
                continue;
            if (!m.Jobs.Contains(eval.Job))
                continue;
            if (m.Jobs.Count > 1 && !(eval.DualAllowed && m.Jobs.All(j => Player.GetLevel((Job)j) >= MaxClassLevel)))
                continue; // single-class only, unless Gold first (all-gold achievement includes dual-class missions)

            bool HardAllowed() => plan.Hard.Allows(m, goldOn, CosmicHandler.MissionStatus(id) == CosmicHelper.Status.Gold);

            bool eligible;
            if (m.IsCritical)
            {
                // Critical missions: only while up; any rank-free class at its level. Chain-neutral.
                eligible = plan.CriticalsUp.Contains(id) && m.Level <= eval.Level;
            }
            else if (!IsStandard(m))
            {
                // Provisional (incl. all EX+): only with the player's opt-in, only while up,
                // only for level-100 classes with A unlocked. Tool Mastery: never.
                if (!(m.IsProvisional && !m.IsMaster && plan.ProvisionalsUp.Contains(id)
                      && !eval.IsLeveling && eval.HighestUnlockedRank >= 4 && HardAllowed()))
                    continue;
                eligible = true;
            }
            else if (eval.IsLeveling)
            {
                eligible = m.Rank >= 1 && m.Rank <= Math.Min(3, eval.HighestUnlockedRank) && m.Level <= eval.Level;
            }
            else
            {
                eligible = m.Rank == 4                                                    // regular A
                    || (m.Rank is 5 or 6 && HardAllowed())                                // EX / EX+ only if opted in
                    || (m.Rank is >= 1 and <= 3 && LowerRankCounts(eval, id));
            }

            if (!eligible)
                continue;

            eval.EligibleMissions.Add(id);
            if (m.RelicXpInfo.Keys.Any(k => eval.NeedTypes.Contains(k)))
                eval.NeedMissionCount++;
            else if (m.RelicXpInfo.Keys.Any(k => eval.BankTypes.Contains(k)))
                eval.BankMissionCount++;
        }
    }

    private static void PickMission(ClassEval eval, Plan plan, IReadOnlyDictionary<uint, HashSet<uint>> boards, IReadOnlySet<uint>? doneToday)
    {
        var board = boards.TryGetValue(eval.Job, out var b) ? b : null;
        var chain = plan.Chain;
        // Never a mission already done today: a repeat doesn't count toward "three types of stellar missions".
        IEnumerable<uint> pool = doneToday == null ? eval.EligibleMissions : eval.EligibleMissions.Where(id => !doneToday.Contains(id)).ToList();
        var boardNote = "";
        if (board != null)
        {
            // Criticals and provisionals (EX+) aren't on the basic board; they're checked against their own "up" lists.
            // A dual-class mission may sit on the other class's board.
            pool = pool.Where(id =>
            {
                var pm2 = CosmicHelper.SheetMissionDict[id];
                return board.Contains(id) || pm2.IsCritical || pm2.IsProvisional
                    || pm2.Jobs.Any(j => boards.TryGetValue(j, out var ob) && ob.Contains(id));
            }).ToList();
            if (!pool.Any())
            {
                eval.PickedMissionNote = "none of its eligible missions are on the board right now";
                return;
            }
        }
        else
        {
            boardNote = "; board not seen yet";
        }

        if (eval.IsLeveling && eval.HighestUnlockedRank < 4)
        {
            // Work toward the next unlock: prefer missions of the highest unlocked rank that still count.
            var rank = (uint)Math.Min(3, eval.HighestUnlockedRank);
            var counting = pool.Where(id =>
            {
                var m = CosmicHelper.SheetMissionDict[id];
                if (m.IsCritical) return true; // criticals stay in the pool; they're judged by the perks
                if (m.Rank != rank) return false;
                var status = CosmicHandler.MissionStatus(id);
                return rank == 3 ? status < CosmicHelper.Status.Gold : status < CosmicHelper.Status.Completed;
            }).ToList();

            if (counting.Count > 0)
            {
                pool = counting;
                eval.PickedMissionNote = $"toward next unlock (rank {RankName(rank)})";
            }
        }

        var keys = new List<Func<MissionCandidate, double>>
        {
            x => PreferredCritical(x.m, x.id, eval, plan.Perks) ? 1 : 0,
        };
        foreach (var perk in plan.Perks)
            keys.AddRange(MissionKeys(perk, eval, plan));
        keys.Add(x => Location(x.m).Tier);                                  // less travel, whatever the perks
        keys.Add(x => -ExpectedSeconds(x.m, x.rec).Seconds);                // then the quickest gold (ICE's time / gold rate)
        // Last resort: a leveling class's higher rank first, an A-rank class's regular before EX before EX+.
        keys.Add(x => eval.IsLeveling ? x.m.Rank : -x.m.Rank);
        keys.Add(x => -x.id);
        var ranked = OrderByKeys(pool.Select(id => (id, m: CosmicHelper.SheetMissionDict[id], rec: GoldRecord(id))), keys);

        if (ranked.Count == 0)
            return;

        var usableLeft = eval.FinalLevel ? eval.NeedLeft : eval.MaxLeft;
        eval.Pool = ranked.Select(x =>
        {
            var (seconds, estimated) = ExpectedSeconds(x.m, x.rec);
            return new PoolEntry(x.id, PoolResearchText(x.m.RelicXpInfo, eval), UsefulAmount(x.m.RelicXpInfo, usableLeft),
                TimedResearchValue(x.m, x.rec, eval), eval.IsLeveling ? XpWeight(x.m, eval.Level) : 0, Location(x.m).Tier, IsDoL(x.m) ? DoLDistance(x.m) : null,
                IsDoL(x.m) ? MapDistance(x.m) : null, x.rec.Rate, seconds, estimated);
        }).ToList();

        eval.PickedMission = ranked[0].id;
        var pm = ranked[0].m;
        eval.PickGoldPref = GoldPreference(eval.PickedMission);
        eval.PickSpawns = _spawners.TryGetValue(eval.PickedMission, out var spawned) ? spawned : 0;
        eval.PickGoldOdds = eval.GoldOdds(pm.Rank);
        eval.PickGoldChainOrder = GoldChainOrder(pm, eval.PickedMission, chain, plan.ChainProtected);
        eval.PickCreditPref = CreditPreference(pm, eval.PickedMission);
        eval.PickIsCritical = pm.IsCritical;
        (eval.PickTier, eval.PickNearDoL) = Location(pm);
        eval.PickPreferredCritical = PreferredCritical(pm, eval.PickedMission, eval, plan.Perks);
        eval.PickCosmo = plan.CosmoCapped ? 0 : pm.CosmoCredit;
        eval.PickLunar = plan.MoonCapped ? 0 : pm.LunarCredit;
        eval.PickTokens = pm.TokenItemId != 0 ? pm.TokenItemAmount : 0;
        eval.PickDronebits = plan.DronebitsCapped ? 0 : pm.DronebitReward;
        (eval.PickExpectedSeconds, eval.PickTimeEstimated) = ExpectedSeconds(pm, ranked[0].rec);
        eval.PickNeededAmount = UsefulAmount(pm.RelicXpInfo, eval.FinalLevel ? eval.NeedLeft : eval.MaxLeft);
        eval.PickResearchValue = TimedResearchValue(pm, ranked[0].rec, eval);
        var why = pm.RelicXpInfo.Keys.Any(k => eval.NeedTypes.Contains(k)) ? $"gives needed research ({ResearchText(pm.RelicXpInfo, eval)}; {eval.PickNeededAmount} usable{(eval.FinalLevel ? ", final level: capped at needed" : "")})"
            : pm.RelicXpInfo.Keys.Any(k => eval.BankTypes.Contains(k)) ? "banks research"
            : "no research use";
        var statusText = CosmicHandler.MissionStatus(eval.PickedMission) switch
        {
            CosmicHelper.Status.Gold => "golded before",
            CosmicHelper.Status.Completed => "completed, never golded",
            _ => "never attempted",
        };
        var hard = pm.IsCritical ? (eval.PickPreferredCritical ? "; CRITICAL (ungolded, up now)" : "; critical")
            : pm.Rank >= 5 ? $"; {RankName(pm.Rank)}"
            : pm.Rank <= 3 && !eval.IsLeveling ? $"; {RankName(pm.Rank)} ({(plan.Chain == 0 ? "0 golds: no chain to break" : "breaks a running chain")})" : "";
        var credit = $"; {pm.CosmoCredit} cosmo{(plan.CosmoCapped ? " (capped)" : "")} / {pm.LunarCredit} moon{(plan.MoonCapped ? " (capped)" : "")}{(eval.PickTokens > 0 ? $" / {eval.PickTokens} tokens" : "")}{(pm.DronebitReward > 0 ? $" / {pm.DronebitReward} bits" : "")}";
        var time = $"; ~{eval.PickExpectedSeconds:0}s{(eval.PickTimeEstimated ? " est." : "")}";
        var odds = eval.PickGoldOdds < 0 ? "" : $"; golds {eval.RankGold.GetValueOrDefault(pm.Rank)}/{eval.RankDone.GetValueOrDefault(pm.Rank)} of its {RankName(pm.Rank)}";
        var where = IsDoL(pm) ? $"; {TierName(eval.PickTier)}" : "";
        var spawns = eval.PickSpawns != 0 && CosmicHelper.SheetMissionDict.TryGetValue(eval.PickSpawns, out var sm)
            ? $"; spawns {sm.Name} ({eval.PickSpawns}, ungolded)" : "";
        var detail = $"{why}; {statusText}{spawns}{hard}{where}{credit}{odds}{time}{boardNote}";
        eval.PickedMissionNote = string.IsNullOrEmpty(eval.PickedMissionNote) ? detail : $"{eval.PickedMissionNote}; {detail}";
    }

    // ---------- perk keys (higher = better) ----------

    private static IEnumerable<Func<ClassEval, double>> ClassKeys(DailiesPerk perk, Plan plan) => perk switch
    {
        DailiesPerk.Relic => new Func<ClassEval, double>[]
        {
            // Classes that still need research for their next level before classes that can only bank:
            // a class whose research is ready to report shows as "bank only" and shouldn't keep taking missions.
            // A bank-only DoL class whose pick is right where the player stands counts as needing
            // (banking for the next stage at the same spot beats travelling; do it, then report the relic).
            c => c.NeedMissionCount > 0 || (c.BankMissionCount > 0 && c.PickNearDoL) ? 2 : c.BankMissionCount > 0 ? 1 : 0,
            // DoL on max research bonus: DoL only at 150% — except for a critical, which is short even for DoL.
            c => c.WaitsForMaxBonus && !c.PickIsCritical ? 0 : 1,
            c => c.BonusPct,
            // Same bonus: a pick with clearly more research value wins (ResearchValue, in tiers), then a class
            // with a mission right here beats one that means travelling. Below the bonus, so a class still
            // building toward the tier's 150% keeps priority.
            Band<ClassEval>(c => c.PickResearchValue),
            c => c.PickTier,
            c => c.CanCompleteHere ? 1 : 0,
            c => c.NextThreshold == 0 ? double.MinValue : -(c.NextThreshold - c.RelicStage), // closest to its tier
        },
        DailiesPerk.Gold => new Func<ClassEval, double>[] { c => c.PickGoldPref, c => c.PickGoldChainOrder },
        // Reward amounts in the same tier (Band) count as equal; then no travel; then the exact amount.
        DailiesPerk.Credit => new Func<ClassEval, double>[]
        {
            c => c.PickCreditPref, c => OddsKey(c.PickGoldOdds),
            Band<ClassEval>(c => c.PickCosmo), Band<ClassEval>(c => c.PickLunar), c => c.PickTier,
            c => c.PickCosmo, c => c.PickLunar,
        },
        // Tokens: compared exactly (they build toward booklets), then no travel.
        DailiesPerk.Tokens => new Func<ClassEval, double>[] { c => c.PickTokens, c => c.PickTier },
        DailiesPerk.Dronebits => new Func<ClassEval, double>[]
        {
            c => c.PickCreditPref, Band<ClassEval>(c => c.PickDronebits), c => c.PickTier, c => c.PickDronebits,
        },
        // Leveling classes; with Relic on, one whose pick also gives usable research first (a tool at its cap would
        // waste it); then one with a mission right here; then the one closest to 100.
        DailiesPerk.Leveling => new Func<ClassEval, double>[]
        {
            c => c.IsLeveling ? 1 : 0,
            c => c.IsLeveling && plan.Perks.Contains(DailiesPerk.Relic) && c.PickResearchValue > 0 ? 1 : 0,
            c => c.IsLeveling ? c.PickTier : 0,
            c => c.IsLeveling ? c.Level : 0,
        },
        _ => Array.Empty<Func<ClassEval, double>>(),
    };

    private static IEnumerable<Func<MissionCandidate, double>> MissionKeys(
        DailiesPerk perk, ClassEval eval, Plan plan) => perk switch
    {
        DailiesPerk.Relic => new Func<MissionCandidate, double>[]
        {
            // Usable research at all (needed, or banked toward the next stage; nothing past Max, nothing past Needed on
            // the final level), then no travel (a nearby mission banking beats a far one giving a little needed
            // research; the far one can wait for another day), then research value in tiers, then exactly.
            x => UsefulAmount(x.m.RelicXpInfo, eval.FinalLevel ? eval.NeedLeft : eval.MaxLeft) > 0 ? 1 : 0,
            x => Location(x.m).Tier,
            Band<MissionCandidate>(x => TimedResearchValue(x.m, x.rec, eval)),
            x => TimedResearchValue(x.m, x.rec, eval),
            x => UsefulAmount(x.m.RelicXpInfo, eval.NeedLeft),
            x => OddsKey(eval.GoldOdds(x.m.Rank)),                 // gold pays more research: tie-break by gold odds
        },
        DailiesPerk.Gold => new Func<MissionCandidate, double>[]
        {
            x => GoldPreference(x.id),
            x => GoldChainOrder(x.m, x.id, plan.Chain, plan.ChainProtected),
        },
        DailiesPerk.Credit => new Func<MissionCandidate, double>[]
        {
            x => CreditPreference(x.m, x.id),
            x => plan.CosmoCapped && plan.MoonCapped ? 0 : OddsKey(eval.GoldOdds(x.m.Rank)), // gold pays more credit: prefer tiers this character golds
            // Same tier of credit counts as equal, then no travel, then the exact amounts
            // (21 vs 22 is the same, 13 vs 22 isn't). Cosmocredit and moon credit scale together; moon credit breaks
            // ties. At a cap, that credit is wasted and counts as 0.
            Band<MissionCandidate>(x => plan.CosmoCapped ? 0 : x.m.CosmoCredit),
            Band<MissionCandidate>(x => plan.MoonCapped ? 0 : x.m.LunarCredit),
            x => Location(x.m).Tier,
            x => plan.CosmoCapped ? 0 : x.m.CosmoCredit,
            x => plan.MoonCapped ? 0 : x.m.LunarCredit,
        },
        // A leveling class: most XP first, in XP tiers (2.3m and 3m+ differ; 3.0m and 3.2m don't), so the perks below
        // choose among missions worth about the same XP. Compares across ranks too (on Sinus a C can equal a B).
        // Level-100 classes: no say.
        DailiesPerk.Leveling => new Func<MissionCandidate, double>[]
        {
            Band<MissionCandidate>(x => eval.IsLeveling ? XpWeight(x.m, eval.Level) : 0, XpTierFraction, 0),
        },
        DailiesPerk.Tokens => new Func<MissionCandidate, double>[]
        {
            x => x.m.TokenItemId != 0 ? x.m.TokenItemAmount : 0,      // exact: tokens build toward booklets
            x => Location(x.m).Tier,
        },
        DailiesPerk.Dronebits => new Func<MissionCandidate, double>[]
        {
            x => CreditPreference(x.m, x.id),            // bits only come at 1+ golds: keep the chain
            Band<MissionCandidate>(x => plan.DronebitsCapped ? 0 : x.m.DronebitReward), // at the cap, more bits are wasted
            x => Location(x.m).Tier,
            x => plan.DronebitsCapped ? 0 : x.m.DronebitReward,
        },
        _ => Array.Empty<Func<MissionCandidate, double>>(),
    };

    // ---------- location ("here") ----------

    /// <summary>
    /// Travel tiers by straight-line distance to the edge of the mission's circle on the map (what the player sees;
    /// the nearest route node / fishing spot when there's no circle): here = the same spot or right by it (a MIN
    /// circle next to the FSH one just done), up to ~250 yalms; area = the same part of the moon
    /// (a quadrant, a plain bounded by Cosmoliner lines, an enclosed area like The Gleamslope), up to ~400; far = the
    /// rest. Missions in the same tier count as equally close, so between two missions in the same area the better
    /// rewards win, even if one is a bit further. Far is worth it only when the reward is real (ungolded, the only
    /// needed research, keeping the chain), which the perk rules above the travel key decide. Straight lines can't
    /// see tunnels or land bridges, so the tiers are approximate; they're measured again from where the player stands
    /// at every pick. From the hub, every DoL mission counts as area: the hub aetheryte gets anywhere on the moon, so
    /// travel only matters once out in the field.
    /// </summary>
    public const float VicinityRadius = 250f, AreaRadius = 400f, HubRadius = 75f;

    public static int TierFor(float? distance)
        => distance == null ? 0 : distance.Value <= VicinityRadius ? 2 : distance.Value <= AreaRadius ? 1 : 0;

    private static readonly Dictionary<uint, (int Tier, bool NearDoL)> _locationCache = new();
    private static bool _atHub;              // set once per plan, so every mission is judged from the same spot

    public static string TierName(int tier) => tier switch { 2 => "here", 1 => "area", _ => "far" };

    private static bool IsDoL(CosmicHelper.CosmicInfo m) => m.IsGatherMission || m.IsFishMission;

    /// <summary>
    /// "Here": a DoL mission whose map circle is in the vicinity of where the player stands needs no travel. DoH
    /// missions never need travel. Without a map circle, the route nodes / fishing spots ICE paths with are used; a
    /// DoL mission with neither counts as far.
    /// </summary>
    private static (int Tier, bool NearDoL) Location(CosmicHelper.CosmicInfo m)
    {
        if (_locationCache.TryGetValue(m.MissionId, out var cached))
            return cached;

        (int, bool) result;
        if (IsDoL(m))
        {
            var tier = TierFor(MapDistance(m) ?? DoLDistance(m));
            result = (_atHub ? 1 : tier, tier == 2);
        }
        else
            result = (2, false);

        _locationCache[m.MissionId] = result;
        return result;
    }

    /// <summary>At the moon's hub: within <see cref="HubRadius"/> of one of its NPCs (NpcData).</summary>
    public static bool AtHub()
        => NpcData.MoonNpcs.TryGetValue(Player.Territory.RowId, out var npcs)
            && npcs.Values.Any(n => Vector3.Distance(Player.Position, n.Location_Npc) <= HubRadius);

    /// <summary>
    /// Distance (yalms, straight line) from the player to the nearest gathering node of a DoL mission's route, or to
    /// its nearest fishing spot (personal spot included); null for DoH or when there's no location data.
    /// </summary>
    public static float? DoLDistance(CosmicHelper.CosmicInfo m)
    {
        var points = DoLPoints(m);
        if (points.Count == 0)
            return null;
        var me = Player.Position;
        return points.Min(p => Vector3.Distance(me, p));
    }

    /// <summary>
    /// Distance (yalms, straight line on the ground) from the player to the edge of the mission's circle on the map,
    /// 0 inside it; null without a map marker. The marker is in map texture pixels around the centre; world =
    /// pixels / (SizeFactor / 100) - Offset, from the territory's map. Checked in game: 0 inside a mission's circle.
    /// </summary>
    public static float? MapDistance(CosmicHelper.CosmicInfo m)
    {
        if (m.MapPosition == Vector2.Zero && m.Radius == 0)
            return null;
        if (!Svc.Data.GetExcelSheet<Lumina.Excel.Sheets.TerritoryType>().TryGetRow(m.TerritoryId, out var territory))
            return null;
        var map = territory.Map.Value;
        var scale = map.SizeFactor / 100f;
        if (scale <= 0)
            return null;
        var center = new Vector2(m.MapPosition.X / scale - map.OffsetX, m.MapPosition.Y / scale - map.OffsetY);
        var me = new Vector2(Player.Position.X, Player.Position.Z);
        return Math.Max(0, Vector2.Distance(me, center) - m.Radius / scale);
    }

    private static List<Vector3> DoLPoints(CosmicHelper.CosmicInfo m)
    {
        var points = new List<Vector3>();
        if (m.IsGatherMission)
        {
            var route = GatheringRouteLoader.GetRoute(m.Gather_MapKey);
            if (route?.Nodes != null)
                points.AddRange(route.Nodes.Select(n => n.Position));
        }
        if (m.IsFishMission)
        {
            var custom = C.Personal_FishLocation.FirstOrDefault(x => x.MapCoords == m.MapPosition)?.WorldPosition;
            if (custom != null)
                points.Add(custom.Value);
            if (GatheringUtil.MoonFishingLocations.TryGetValue(m.TerritoryId, out var zone) && zone.TryGetValue(m.MapPosition, out var holes))
                points.AddRange(holes.Select(h => h.FishingSpot));
        }
        return points;
    }

    /// <summary>Gold odds as a key: no record yet counts as middling (0.5) rather than best or worst.</summary>
    private static double OddsKey(double odds) => odds < 0 ? 0.5 : odds;

    /// <summary>
    /// Lexicographic order, highest first. A key wrapped in <see cref="Band{T}"/> only splits the items still tied on the
    /// keys before it into "same tier as the best" and the rest, so small differences don't decide.
    /// </summary>
    private static List<T> OrderByKeys<T>(IEnumerable<T> items, List<Func<T, double>> keys)
        => SortFrom(items.ToList(), keys, 0);

    private static List<T> SortFrom<T>(List<T> list, List<Func<T, double>> keys, int i)
    {
        if (i >= keys.Count || list.Count <= 1)
            return list;
        var key = keys[i];
        Func<T, double> value = key;
        if (_banded.TryGetValue(key, out var tier))
        {
            var best = list.Max(key);
            value = x => InTier(key(x), best, tier) ? 1 : 0;
        }
        var result = new List<T>(list.Count);
        foreach (var group in list.GroupBy(value).OrderByDescending(g => g.Key))
            result.AddRange(SortFrom(group.ToList(), keys, i + 1));
        return result;
    }

    // ---------- reward tiers ----------

    /// <summary>Same tier as the best: within 30% of it, or at most 3 below (21/22 same, 10/13 same, 13/22 not).</summary>
    public const double TierFraction = 0.30, TierAbsolute = 3;

    /// <summary>XP tiers are narrower: within 15% (2.3m against 3m+ is a real difference for a leveling class).</summary>
    public const double XpTierFraction = 0.15;

    private static readonly Dictionary<Delegate, (double Fraction, double Absolute)> _banded = new();

    private static bool InTier(double value, double best, (double Fraction, double Absolute) tier)
        => best <= 0 || value >= best * (1 - tier.Fraction) || best - value <= tier.Absolute;

    private static Func<T, double> Band<T>(Func<T, double> key, double fraction = TierFraction, double absolute = TierAbsolute)
    {
        _banded[key] = (fraction, absolute);
        return key;
    }


    /// <summary>
    /// A mission's XP weight for a class at this level: XP = weight × a per-level amount, so within one class the
    /// weight compares missions exactly. The reward sheet has one weight per class-level band (ExpModifier 1–3:
    /// levels 10–49, 50–89, 90+; only D has the first, D and C the second, every rank the third). Checked in game
    /// at level 97 against the XP shown on all four moons (B 10–25, C 4–10, D 2–5).
    /// </summary>
    private static double XpWeight(CosmicHelper.CosmicInfo m, int level)
        => level >= 90 ? m.ExpModifier_3 : level >= 50 ? m.ExpModifier_2 : m.ExpModifier_1;

    // ---------- sequential spawners ----------

    /// <summary>Mission id -> the ungolded sequential mission it unlocks (this moon, allowed by the hard-mission opt-in).</summary>
    private static readonly Dictionary<uint, uint> _spawners = new();

    /// <summary>
    /// Sequential spawners: with Gold on and nothing ungolded to pick, a mission that unlocks an
    /// ungolded sequential is worth doing — but only while a mission is left today to do the sequential in
    /// (at most one mission done today, on the usual three-mission route).
    /// </summary>
    private static void BuildSpawners(Plan plan)
    {
        _spawners.Clear();
        if (!plan.Perks.Contains(DailiesPerk.Gold))
            return;
        if (DailiesDoneTracker.DoneToday((ulong)Player.CID).Count > 1)
            return;
        foreach (var (id, m) in CosmicHelper.SheetMissionDict)
        {
            if (!m.IsSequence || m.PreviousMissionId == 0 || m.TerritoryId != plan.Territory || m.Jobs.Count == 0)
                continue;
            if (CosmicHandler.MissionStatus(id) == CosmicHelper.Status.Gold)
                continue;
            if (m.Jobs.Any(j => Player.GetLevel((Job)j) < MaxClassLevel))
                continue;
            if (!plan.Hard.Allows(m, goldOn: true, golded: false))
                continue;
            _spawners.TryAdd(m.PreviousMissionId, id);
        }
    }

    /// <summary>
    /// Expected seconds to a gold: the last tie-break, the research value's time limit, and the pick note. With ICE
    /// data: average time to gold / gold rate (a miss costs a whole extra mission). Without: a rough estimate by
    /// crafts / gathering amounts, never past the mission's time limit. Travel isn't included (the travel tier covers
    /// it). ICE's times are shared across characters, so they're optimistic for alts.
    /// </summary>
    private static (double Seconds, bool Estimated) ExpectedSeconds(CosmicHelper.CosmicInfo m, (bool Golded, double Rate, double AvgTime) rec)
    {
        if (rec.AvgTime > 0 && rec.Rate > 0)
            return (rec.AvgTime / rec.Rate, false);

        double est;
        if (m.IsCritical)
            est = 90;
        else if (m.Jobs.Any(j => j >= 16)) // MIN, BTN, FSH
            est = m.Fish_AmountRequired > 0
                ? 60 + 30 * m.Fish_AmountRequired
                : 60 + 15 * m.Gathering_Min.Values.Sum();
        else
        {
            var crafts = m.Crafts_Main.Values.Sum(c => c.RequiredAmount * (c.ExpertCraft ? 2 : 1))
                       + m.Crafts_Pre.Values.Sum(c => c.RequiredAmount);
            est = 30 + 25 * Math.Max(1, crafts);
        }
        if (m.Rank >= 5)
            est *= 1.5; // EX / EX+
        // Never longer than the mission's time limit: the mission ends there either way.
        var limit = TimeLimit(m);
        if (limit > 0)
            est = Math.Min(est, limit);
        return (est, true);
    }

    /// <summary>The mission's time limit in seconds (WKSMissionUnit.MissionTime); 0 when it has none.</summary>
    private static double TimeLimit(CosmicHelper.CosmicInfo m)
        => Svc.Data.GetExcelSheet<Lumina.Excel.Sheets.WKSMissionUnit>().TryGetRow(m.MissionId, out var row) ? row.MissionTime : 0;

    /// <summary>
    /// Chain perks (Credit, Dronebits): keep the chain going, and at 0 golds get a new one started as soon
    /// as possible. Same ranking at any chain count:
    /// 3 = safe regular A (golded before, or never attempted: if one A can be golded, all can) — builds/extends it;
    /// 2 = critical — never breaks it, but doesn't build it either;
    /// 1 = risky: EX/EX+, or a mission completed but never golded — a miss breaks it / delays the start;
    /// 0 = D/C/B — always breaks it (and never starts one).
    /// </summary>
    private static int CreditPreference(CosmicHelper.CosmicInfo m, uint id)
    {
        if (m.IsCritical)
            return 2;
        if (m.Rank <= 3)
            return 0;
        var status = CosmicHandler.MissionStatus(id);
        if (status == CosmicHelper.Status.Gold)
            return 3;          // proven, EX/EX+ included (golded EX+ with big rewards are fine)
        if (m.Rank >= 5 || status == CosmicHelper.Status.Completed)
            return 1;          // never-golded EX/EX+, or completed without gold: a miss breaks the chain
        return 3;              // never-attempted regular A: if one A can be golded, all can
    }

    /// <summary>
    /// An ungolded critical mission that's up, with Gold enabled, that also serves every perk ranked above Gold:
    /// Relic → gives research the class can use; Leveling → the class is below 100 (crits give class XP);
    /// Credit / Tokens → always (chain-neutral, and the scarce gold is the point).
    /// </summary>
    private static bool PreferredCritical(CosmicHelper.CosmicInfo m, uint id, ClassEval eval, List<DailiesPerk> perks)
    {
        if (!m.IsCritical || CosmicHandler.MissionStatus(id) == CosmicHelper.Status.Gold)
            return false;
        var gold = perks.IndexOf(DailiesPerk.Gold);
        if (gold < 0)
            return false;
        for (var i = 0; i < gold; i++)
        {
            var ok = perks[i] switch
            {
                DailiesPerk.Relic => m.RelicXpInfo.Keys.Any(k => eval.MaxLeft.ContainsKey(k)),
                DailiesPerk.Leveling => eval.IsLeveling,
                _ => true,
            };
            if (!ok)
                return false;
        }
        return true;
    }

    /// <summary>
    /// Gold's own order among equally ungolded missions. Opted-in hard missions only appear
    /// if the player allowed them.
    /// Chain protected (Credit/Dronebits enabled): critical = provisional A (rare, near-certain) > regular A (keeps the
    /// chain) > EX / EX+ (a miss breaks it) > D/C/B (always breaks it).
    /// No chain perk: critical = provisional A > provisional EX > EX+ (only on the classes the player picked) >
    /// regulars — running chain: A > EX > D/C/B; at 0 golds: D/C/B first ("as many non-A as possible before
    /// starting a chain"), then A / EX.
    /// </summary>
    private static int GoldChainOrder(CosmicHelper.CosmicInfo m, uint id, int chain, bool chainProtected)
    {
        // Gold only has an opinion about ungolded missions. Among missions already golded it stays neutral, so the
        // next perk (Tokens, Credit, ...) decides between them.
        if (CosmicHandler.MissionStatus(id) == CosmicHelper.Status.Gold)
            return 0;
        var provA = m.IsProvisional && m.Rank == 4;
        // Sequential missions pop up after golding another mission: take an ungolded one while
        // it's up, if the player's opt-in allows it.
        var seq = m.IsSequence;
        if (chainProtected)
        {
            if (m.IsCritical || provA) return 4;
            if (m.Rank == 4 || seq) return 3;   // a sequential EX/EX+ ranks with regular A, above other EX
            if (m.Rank >= 5) return 2;
            return 1;
        }
        if (m.IsCritical || provA || seq) return 10;
        if (m.IsProvisional && m.Rank == 5) return 8;
        if (m.Rank == 6) return 7;
        if (chain > 0)
            return m.Rank == 4 ? 6 : m.Rank == 5 ? 5 : 4;
        return m.Rank <= 3 ? 6 : 5;
    }

    /// <summary>Gold completion: 2 = not golded yet (never attempted or completed below gold), 1 = golded before.
    /// Completed-below-gold counts as ungolded even while a chain runs;
    /// GoldChainOrder decides which ungolded ranks are safe for the chain.</summary>
    private static double GoldPreference(uint id)
        => CosmicHandler.MissionStatus(id) switch
        {
            // Golded, but unlocks an ungolded sequential that can still be done today: between the two.
            CosmicHelper.Status.Gold => _spawners.ContainsKey(id) ? 1.5 : 1,
            _ => 2,
        };

    /// <summary>Research from a mission that still counts, per type capped at what's left.</summary>
    private static int UsefulAmount(Dictionary<int, int> xp, Dictionary<int, int> left)
        => xp.Sum(kv => left.TryGetValue(kv.Key, out var l) ? Math.Min(kv.Value, l) : 0);

    /// <summary>"I +40/120 (20% done), V +10/15 (90% done)": gives / still needed, and how far along that type is.</summary>
    private static string ResearchText(Dictionary<int, int> xp, ClassEval eval)
        => string.Join(", ", xp.Where(kv => eval.NeedLeft.ContainsKey(kv.Key)).OrderBy(kv => kv.Key)
            .Select(kv =>
            {
                var left = eval.NeedLeft[kv.Key];
                var total = eval.NeedTotal.TryGetValue(kv.Key, out var t) && t > 0 ? t : left;
                var done = total > 0 ? 100 * (total - left) / total : 0;
                return $"{Roman(kv.Key)} +{kv.Value}/{left} ({done}% done)";
            }));

    /// <summary>
    /// Research value: each usable point times its type's weight (ResearchWeights). Needed research counts double
    /// (it finishes the stage); banked research counts once. Only what's usable counts (up to Max per type; up to
    /// Needed on the final level).
    /// </summary>
    private static double ResearchValue(Dictionary<int, int> xp, ClassEval eval)
    {
        var usableLeft = eval.FinalLevel ? eval.NeedLeft : eval.MaxLeft;
        return xp.Sum(kv => Weight(eval, kv.Key) * (
            (usableLeft.TryGetValue(kv.Key, out var u) ? Math.Min(kv.Value, u) : 0)
            + (eval.NeedLeft.TryGetValue(kv.Key, out var n) ? Math.Min(kv.Value, n) : 0)));
    }

    /// <summary>
    /// The longest a mission should take in dailies (three missions are ~8–12 minutes; a 5-minute FSH mission is
    /// common): research value only starts to count against time past this. Missions of 5–10 minutes and more are
    /// better done outside dailies.
    /// </summary>
    public const double ResearchTimeBudget = 300;

    /// <summary>
    /// Research value for the time it takes: up to <see cref="ResearchTimeBudget"/> the full value; past it, value per
    /// budget (a 10-minute mission counts half, a 15-minute one a third). Only with ICE's recorded times: the rough
    /// estimates for never-done missions run long (988 estimated ~570s, golds in ~180s) and would sink good missions.
    /// </summary>
    private static double TimedResearchValue(CosmicHelper.CosmicInfo m, (bool Golded, double Rate, double AvgTime) rec, ClassEval eval)
    {
        var value = ResearchValue(m.RelicXpInfo, eval);
        var (seconds, estimated) = ExpectedSeconds(m, rec);
        return estimated || seconds <= ResearchTimeBudget ? value : value * ResearchTimeBudget / seconds;
    }

    private static double Weight(ClassEval eval, int type)
        => eval.ResearchWeights.TryGetValue(type, out var w) ? w : type;

    /// <summary>
    /// How scarce each research type is for this class: how much more of it the tool can take right now (up to its
    /// Max, the game's storage cap for the current stage), divided by how much of it the class's missions on every
    /// moon give in total: regular A, plus EX / EX+ and provisionals where the hard-mission opt-in allows them (what
    /// the class can pick from any day). D/C/B are left out: they're only allowed at 0 golds, and each moon keeps its
    /// own chain, so counting them would make the weights depend on the current moon's chain. That's roughly how many missions it takes
    /// to fill that type anywhere, so a type that's only rare on this moon isn't overvalued here; the picks still
    /// compare this moon's missions. Types the next stages ask much more of (usually the higher ones) have the most
    /// room, so they weigh the most. Scaled so the average type is 3 (the middle of I = 1 … V = 5, the fallback when
    /// there's no data). Every moon counts the same, and how often a mission shows up on the board isn't known, so
    /// every counted mission counts the same.
    /// </summary>
    private static (Dictionary<int, double> Weights, Dictionary<int, int> Supply, List<uint> Missions) ResearchWeights(
        ClassEval eval, CosmicHelper.ClassInfo ci, Plan plan)
    {
        var job = eval.Job;
        var goldOn = plan.Perks.Contains(DailiesPerk.Gold);
        var supply = new Dictionary<int, int>();
        var missions = new List<uint>();
        foreach (var (id, m) in CosmicHelper.SheetMissionDict)
        {
            if (!CosmicMoonRegistry.TryGetMoon(m.TerritoryId, out _) || m.Jobs.Count != 1 || !m.Jobs.Contains(job) || m.IsCritical || m.IsMaster)
                continue;
            bool HardAllowed() => plan.Hard.Allows(m, goldOn, CosmicHandler.MissionStatus(id) == CosmicHelper.Status.Gold);
            var counts = IsStandard(m) ? m.Rank == 4 || (m.Rank is 5 or 6 && HardAllowed()) : m.IsProvisional && HardAllowed();
            if (!counts)
                continue;
            missions.Add(id);
            foreach (var (type, amount) in m.RelicXpInfo)
                supply[type] = supply.GetValueOrDefault(type) + amount;
        }

        var raw = ci.CurrentExp
            .Where(e => e.Value.Max > e.Value.Current && supply.GetValueOrDefault(e.Key) > 0)
            .ToDictionary(e => e.Key, e => (double)(e.Value.Max - e.Value.Current) / supply[e.Key]);
        if (raw.Count == 0)
            return (new(), supply, missions);
        var mean = raw.Values.Average();
        return (raw.ToDictionary(kv => kv.Key, kv => 3 * kv.Value / mean), supply, missions);
    }

    /// <summary>
    /// "I 1.2 (6/14, 310) …": each type's weight and, in brackets, how many of the counted missions give it, out of
    /// how many, and the total they give; "I–V = 1–5" without data.
    /// </summary>
    public static string WeightsText(ClassEval eval)
        => eval.ResearchWeights.Count == 0 ? "I–V = 1–5"
            : string.Join("  ", eval.ResearchWeights.OrderBy(kv => kv.Key).Select(kv =>
                $"{Roman(kv.Key)} {kv.Value:0.0} ({eval.SupplyMissions.Count(id => CosmicHelper.SheetMissionDict[id].RelicXpInfo.ContainsKey(kv.Key))}"
                + $"/{eval.SupplyMissions.Count}, {eval.ResearchSupply.GetValueOrDefault(kv.Key)})"));

    /// <summary>"III +14, IV +14, V +10": what a mission gives, all types.</summary>
    public static string GivesText(CosmicHelper.CosmicInfo m)
        => m.RelicXpInfo.Count == 0 ? "-" : string.Join(", ", m.RelicXpInfo.OrderBy(kv => kv.Key).Select(kv => $"{Roman(kv.Key)} +{kv.Value}"));

    /// <summary>"III +8 (need), IV +5": every research type a mission gives, marking the ones the next level needs.</summary>
    private static string PoolResearchText(Dictionary<int, int> xp, ClassEval eval)
        => xp.Count == 0 ? "-" : string.Join(", ", xp.OrderBy(kv => kv.Key)
            .Select(kv => $"{Roman(kv.Key)} +{kv.Value}{(eval.NeedLeft.ContainsKey(kv.Key) ? " (need)" : "")}"));

    private static string Roman(int t) => t switch { 1 => "I", 2 => "II", 3 => "III", 4 => "IV", 5 => "V", 6 => "VI", 7 => "VII", _ => t.ToString() };

    /// <summary>
    /// Gold record for a mission. Golded is this character's game flag. Rate and AvgTime come from
    /// ICE's per-mission stats, which live in the shared config (all characters together).
    /// </summary>
    public static (bool Golded, double Rate, double AvgTime) GoldRecord(uint missionId)
    {
        var golded = CosmicHandler.MissionStatus(missionId) == CosmicHelper.Status.Gold;
        if (!C.MissionConfig.TryGetValue(missionId, out var cfg) || cfg.TotalAttempts <= 0)
            return (golded, -1, 0);
        var rate = (double)cfg.GoldCompletions / cfg.TotalAttempts;
        return (golded, rate, cfg.AverageGoalTime(TurninState.Gold));
    }

    public static string RankName(uint rank) => rank switch
    {
        1 => "D",
        2 => "C",
        3 => "B",
        4 => "A",
        5 => "EX",
        6 => "EX+",
        _ => "-",
    };
}
