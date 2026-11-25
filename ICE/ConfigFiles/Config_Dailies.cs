using System.Collections.Generic;

namespace ICE.ConfigFiles;

public partial class Config
{
    /// <summary>
    /// Dailies mode: level DoL relics on the max research bonus. A gatherer only works toward a tier
    /// once its bonus is 150% (5 other classes at that tier), so the slower DoL missions never take a
    /// tier's 0/50/100% slots. Off: gatherers are ordered like any other class.
    /// </summary>
    public bool Dailies_DoLAtMaxBonus { get; set; } = true;

    /// <summary>
    /// Dailies mode: perk priorities, highest first; "-" marks a disabled perk.
    /// Global default; per character via CharacterOverride.Dailies_Perks (read through Char_Info).
    /// See Utilities/Dailies/DailiesPerks.cs.
    /// </summary>
    public string Dailies_Perks { get; set; } = global::ICE.Utilities.Dailies.DailiesPerks.Default;

    /// <summary>Dailies: opt-in for provisional / EX / EX+ missions (see DailiesHardMissions). Empty = off. Per character via override.</summary>
    public string Dailies_HardMissions { get; set; } = "";

    /// <summary>
    /// Dailies: what each character has done since the daily reset (see DailiesDoneTracker), kept here so a plugin
    /// reload doesn't forget it. An entry from an earlier day counts as empty.
    /// </summary>
    public Dictionary<ulong, DailiesDay> Dailies_Today { get; set; } = new();

    public class DailiesDay
    {
        /// <summary>UTC date of the daily reset this entry belongs to.</summary>
        public DateTime Day { get; set; }
        /// <summary>Missions started (and ended) since that reset.</summary>
        public HashSet<uint> Missions { get; set; } = new();
        /// <summary>A mission ended at gold since that reset.</summary>
        public bool Gold { get; set; }
    }
}
