using FFXIVClientStructs.FFXIV.Client.Game.WKS;
using ICE.Utilities.Cosmic_Helper;
using System.Collections.Generic;

namespace ICE.Utilities.Dailies;

/// <summary>
/// Reads every class's mission board, plus provisional (EX+) and critical missions and the gold chain count,
/// straight from WKSManager memory: no mission window needed. Layout from FFXIVClientStructs:
///   WKSManager +0x50 = WKSState
///   WKSState +0x18   = WKSJobState[11] (0x148 each, CRP..FSH)
///     +0x00 WKSMissionClassState[4] (0x2C each: 3 x WKSMissionState of 0xC, MissionUnitId ushort at +0)
///     +0xB0 ExtraBasicMission (one extra A-rank entry)
///     +0xC0 / +0xD8 / +0xF0 StdVector&lt;WKSMissionState&gt;: sequential / provisional / critical
///   WKSState +0xE70  = ConsecutiveGoldCount (byte)
/// Raw offsets (like ICE's WKSManagerCustom) so this works whatever ClientStructs version ICE builds against.
/// Checked in game against the mission window and the gold-chain badge.
/// </summary>
public static unsafe class DailiesMissionState
{
    private const int StateOffset = 0x50;
    private const int JobStatesOffset = 0x18;
    private const int JobStateSize = 0x148;
    private const int ClassStateSize = 0x2C;
    private const int MissionStateSize = 0xC;
    private const int ExtraBasicOffset = 0xB0;
    private const int SequentialOffset = 0xC0;
    private const int ProvisionalOffset = 0xD8;
    private const int CriticalOffset = 0xF0;
    private const int GoldCountOffset = 0xE70;
    private const uint FirstJob = 8; // CRP

    public record JobMissions(HashSet<uint> Basic, HashSet<uint> Provisional, HashSet<uint> Critical, HashSet<uint> Sequential);

    private static byte* State()
    {
        var mgr = WKSManager.Instance();
        return mgr == null ? null : (byte*)mgr + StateOffset;
    }

    /// <summary>Missions currently up for each class (job id 8..18).</summary>
    public static bool TryRead(out Dictionary<uint, JobMissions> byJob)
    {
        byJob = new();
        var state = State();
        if (state == null)
            return false;

        for (var i = 0; i < 11; i++)
        {
            var job = state + JobStatesOffset + i * JobStateSize;
            var basic = new HashSet<uint>();
            for (var tier = 0; tier < 4; tier++)
                for (var k = 0; k < 3; k++)
                    Add(basic, *(ushort*)(job + tier * ClassStateSize + k * MissionStateSize));
            Add(basic, *(ushort*)(job + ExtraBasicOffset));

            byJob[FirstJob + (uint)i] = new JobMissions(basic,
                ReadVector(job + ProvisionalOffset),
                ReadVector(job + CriticalOffset),
                ReadVector(job + SequentialOffset));
        }
        return byJob.Values.Any(j => j.Basic.Count > 0);
    }

    /// <summary>
    /// True once the moon's research data has loaded. Right after login or zoning it hasn't, and ICE's
    /// Cosmic_ClassInfo() logs "Research Module has returned null" as an error (Dalamud then warns about ICE).
    /// </summary>
    public static bool ResearchReady()
    {
        var mgr = WKSManager.Instance();
        return mgr != null && mgr->ResearchModule != null && mgr->ResearchModule->IsLoaded;
    }

    /// <summary>Gold chain on the current moon, from memory (compare with the "X Golds!" badge).</summary>
    public static int? GoldChain()
    {
        var state = State();
        return state == null ? null : *(state + GoldCountOffset);
    }

    private static HashSet<uint> ReadVector(byte* vec)
    {
        var set = new HashSet<uint>();
        var first = *(byte**)vec;
        var last = *(byte**)(vec + 8);
        if (first == null || last == null || last < first)
            return set;
        var count = (last - first) / MissionStateSize;
        if (count > 64) // sanity: a bad offset would show up as garbage here
            return set;
        for (var i = 0; i < count; i++)
            Add(set, *(ushort*)(first + i * MissionStateSize));
        return set;
    }

    private static void Add(HashSet<uint> set, ushort id)
    {
        if (id != 0 && CosmicHelper.SheetMissionDict.ContainsKey(id))
            set.Add(id);
    }
}
