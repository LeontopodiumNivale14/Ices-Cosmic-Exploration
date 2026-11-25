using System.Collections.Generic;

namespace ICE.Utilities.Dailies;

/// <summary>
/// Opt-in for missions whose gold depends on gear and setup: provisional missions
/// (weather/timed/sequence; also the only source of Exploration Tokens) and EX / EX+. Off by default; the
/// player judges what their character can do. Per character, stored as one string, e.g.
/// "on;A;DoL;EX;EX+:CRP,WVR" ("on" = allowed at all; then the groups; EX+ lists its classes).
/// </summary>
public class DailiesHardMissions
{
    public bool Allowed;
    public bool ProvisionalA;     // A-rank provisionals (DoH; DoL ones come with DoL)
    public bool DoL;              // DoL provisionals and DoL EX / EX+ on the classes listed (completable with maxed gear)
    public HashSet<uint> DoLJobs = new();
    public bool DoHEx;            // DoH EX, provisional or not
    public bool DoHExPlus;        // DoH EX+ on the classes listed (stands in for soul-crystal detection)
    public HashSet<uint> ExPlusJobs = new();
    /// <summary>Classes whose hard missions are only for gold completion: offered while ungolded (with the Gold perk
    /// enabled), never repeated once golded (e.g. FSH EX+ is long and RNG-heavy to repeat).</summary>
    public HashSet<uint> GoldOnlyJobs = new();

    public static readonly uint[] DoHJobs = { 8, 9, 10, 11, 12, 13, 14, 15 };
    public static readonly uint[] DoLJobsAll = { 16, 17, 18 };

    /// <summary>The current character's setting (per-character override, else the global default).</summary>
    public static DailiesHardMissions Current() => Parse(Char_Info.Dailies_HardMissions);

    public static DailiesHardMissions Parse(string? text)
    {
        var h = new DailiesHardMissions();
        foreach (var raw in (text ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (raw == "on") h.Allowed = true;
            else if (raw == "A") h.ProvisionalA = true;
            else if (raw.StartsWith("DoL"))
            {
                h.DoL = true;
                var idx = raw.IndexOf(':');
                if (idx < 0)
                    h.DoLJobs.UnionWith(DoLJobsAll); // no class list = all three
                else
                    foreach (var name in raw[(idx + 1)..].Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                        if (Enum.TryParse<Job>(name, true, out var job))
                            h.DoLJobs.Add((uint)job);
            }
            else if (raw == "EX") h.DoHEx = true;
            else if (raw.StartsWith("gold:"))
            {
                foreach (var name in raw[5..].Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                    if (Enum.TryParse<Job>(name, true, out var job))
                        h.GoldOnlyJobs.Add((uint)job);
            }
            else if (raw.StartsWith("EX+"))
            {
                h.DoHExPlus = true;
                var idx = raw.IndexOf(':');
                if (idx >= 0)
                    foreach (var name in raw[(idx + 1)..].Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                        if (Enum.TryParse<Job>(name, true, out var job))
                            h.ExPlusJobs.Add((uint)job);
            }
        }
        return h;
    }

    public string Format()
    {
        var parts = new List<string>();
        if (Allowed) parts.Add("on");
        if (ProvisionalA) parts.Add("A");
        if (DoL) parts.Add("DoL:" + string.Join(",", DoLJobs.OrderBy(j => j).Select(j => ((Job)j).ToString())));
        if (DoHEx) parts.Add("EX");
        if (DoHExPlus) parts.Add("EX+:" + string.Join(",", ExPlusJobs.OrderBy(j => j).Select(j => ((Job)j).ToString())));
        if (GoldOnlyJobs.Count > 0) parts.Add("gold:" + string.Join(",", GoldOnlyJobs.OrderBy(j => j).Select(j => ((Job)j).ToString())));
        return string.Join(";", parts);
    }

    /// <summary>
    /// Is this provisional or EX / EX+ mission allowed for the character? <paramref name="goldOn"/>: the Gold perk is
    /// enabled; <paramref name="golded"/>: the character has golded this mission.
    /// </summary>
    public bool Allows(Cosmic_Helper.CosmicHelper.CosmicInfo m, bool goldOn = true, bool golded = false)
    {
        if (!Allowed)
            return false;
        if (m.Jobs.Any(GoldOnlyJobs.Contains) && (!goldOn || golded))
            return false;
        var dol = m.Jobs.Any(j => j >= 16);
        if (dol)
            return DoL && m.Jobs.Where(j => j >= 16).All(DoLJobs.Contains);
        if (m.Rank == 6)
            return DoHExPlus && m.Jobs.Any(ExPlusJobs.Contains);
        if (m.Rank == 5)
            return DoHEx;
        return m.IsProvisional && ProvisionalA; // provisional A (or lower)
    }

    public string Describe()
        => !Allowed ? "off"
            : string.Join(", ", new[]
            {
                ProvisionalA ? "provisional A" : null,
                DoL ? $"DoL provisionals + EX/EX+ ({string.Join("/", DoLJobs.OrderBy(j => j).Select(j => ((Job)j).ToString()))})" : null,
                DoHEx ? "DoH EX" : null,
                DoHExPlus ? $"DoH EX+ ({string.Join("/", ExPlusJobs.OrderBy(j => j).Select(j => ((Job)j).ToString()))})" : null,
                GoldOnlyJobs.Count > 0 ? $"skip if golded: {string.Join("/", GoldOnlyJobs.OrderBy(j => j).Select(j => ((Job)j).ToString()))}" : null,
            }.Where(x => x != null)) is { Length: > 0 } list ? list : "on, but no group ticked";
}
