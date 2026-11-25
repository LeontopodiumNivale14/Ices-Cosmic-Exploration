using System.Collections.Generic;

namespace ICE.Utilities.Dailies;

/// <summary>
/// The side benefits Dailies works toward while doing its three missions. The player orders them
/// (per character); the top perk decides, each one below only breaks ties. Disabled perks are ignored.
/// </summary>
public enum DailiesPerk
{
    Relic,    // class by relic bonus, mission by usable research
    Gold,     // ungolded missions first (gold completion); EX/EX+/provisional only if opted in
    Credit,   // keep the gold chain (Super Star bonus), then most Cosmocredit / moon credit
    Tokens,   // most Exploration Tokens
    Leveling, // classes below 100 (D/C/B); above Credit/Dronebits: may break the chain, below: only at 0 golds
    Dronebits, // keep the chain (bits only come at 1+ golds), then most Dronebits; ignored at the cap
}

public record DailiesPerkEntry(DailiesPerk Perk, bool Enabled);

/// <summary>
/// Stored as one string so it survives config round-trips without list-merge surprises:
/// "Relic,Gold,Credit,Tokens,-Leveling" (order = priority, "-" = disabled).
/// </summary>
public static class DailiesPerks
{
    public const string Default = "Relic,Credit,Gold,Tokens,-Leveling";

    public static List<DailiesPerkEntry> Parse(string? text)
    {
        var list = new List<DailiesPerkEntry>();
        foreach (var raw in (text ?? Default).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var enabled = !raw.StartsWith('-');
            var name = raw.TrimStart('-');
            if (Enum.TryParse<DailiesPerk>(name, true, out var perk) && list.All(e => e.Perk != perk))
                list.Add(new DailiesPerkEntry(perk, enabled));
        }
        // Any perk missing from the stored text (e.g. added in a later version) goes at the end, disabled.
        foreach (var perk in Enum.GetValues<DailiesPerk>())
            if (list.All(e => e.Perk != perk))
                list.Add(new DailiesPerkEntry(perk, false));
        return list;
    }

    public static string Format(IEnumerable<DailiesPerkEntry> entries)
        => string.Join(",", entries.Select(e => (e.Enabled ? "" : "-") + e.Perk));

    /// <summary>Enabled perks, highest priority first.</summary>
    public static List<DailiesPerk> Active(IEnumerable<DailiesPerkEntry> entries)
        => entries.Where(e => e.Enabled).Select(e => e.Perk).ToList();

    /// <summary>The current character's enabled perks (per-character setting, else the global default).</summary>
    public static List<DailiesPerk> Current() => Active(Parse(Char_Info.Dailies_Perks));

    /// <summary>Perks that value an unbroken gold chain: Credit (chain bonus) and Dronebits (only paid at 1+ golds).</summary>
    public static readonly DailiesPerk[] ChainPerks = { DailiesPerk.Credit, DailiesPerk.Dronebits };

    /// <summary>True when <paramref name="a"/> is enabled and ranks above every enabled chain perk.</summary>
    public static bool AboveChainPerks(List<DailiesPerk> active, DailiesPerk a)
        => active.Contains(a) && ChainPerks.All(p => Above(active, a, p));

    /// <summary>The highest-ranked enabled chain perk, if any (for notes).</summary>
    public static DailiesPerk? TopChainPerk(List<DailiesPerk> active)
        => active.Where(p => ChainPerks.Contains(p)).Cast<DailiesPerk?>().FirstOrDefault();

    /// <summary>True when <paramref name="a"/> is enabled and ranks above <paramref name="b"/> (or b is disabled).</summary>
    public static bool Above(List<DailiesPerk> active, DailiesPerk a, DailiesPerk b)
    {
        var ia = active.IndexOf(a);
        if (ia < 0) return false;
        var ib = active.IndexOf(b);
        return ib < 0 || ia < ib;
    }
}
