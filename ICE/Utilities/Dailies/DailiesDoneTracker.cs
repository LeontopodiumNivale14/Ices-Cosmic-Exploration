using ECommons.GameHelpers;
using FFXIVClientStructs.FFXIV.Client.Game.WKS;
using ICE.ConfigFiles;
using ICE.Utilities.Cosmic_Helper;
using System.Collections.Generic;

namespace ICE.Utilities.Dailies;

/// <summary>
/// Remembers which stellar missions each character has started since the daily reset (09:00 UTC),
/// so Dailies doesn't pick a mission already done today (a repeat wouldn't count toward "three types of
/// stellar missions"); a started (or failed) mission is skipped for the rest of the day. Also notes whether
/// the character has a gold today. Fed from ICE's framework tick; saved in the config (Dailies_Today) so a plugin
/// reload doesn't forget it.
/// </summary>
public static unsafe class DailiesDoneTracker
{
    private static uint _active;
    private static ulong _activeCid;
    private static WKSManagerCustom.MissionRank _activeRank;

    public static IReadOnlySet<uint> DoneToday(ulong cid)
        => Today(cid)?.Missions ?? new HashSet<uint>();

    public static uint ActiveMission => _active;

    /// <summary>Missions that have ended since the plugin loaded, repeats included (a repeat earns points too).</summary>
    public static int EndedCount { get; private set; }

    /// <summary>When the last mission ended; MinValue when none since the plugin loaded.</summary>
    public static DateTime LastEnded { get; private set; } = DateTime.MinValue;

    /// <summary>When the current mission started (seen by the tick); MinValue when none.</summary>
    public static DateTime ActiveSince { get; private set; } = DateTime.MinValue;

    /// <summary>True once this character ended a mission at gold since the reset (seen while ICE was loaded).</summary>
    public static bool GoldToday(ulong cid) => Today(cid)?.Gold ?? false;

    /// <summary>Daily reset is 09:00 UTC; the "day" is the UTC date of the last reset.</summary>
    private static DateTime CurrentDay() => DateTime.UtcNow.AddHours(-9).Date;

    /// <summary>This character's entry for today; null when there's none or it's from an earlier day.</summary>
    private static Config.DailiesDay? Today(ulong cid)
        => C.Dailies_Today.TryGetValue(cid, out var d) && d.Day == CurrentDay() ? d : null;

    /// <summary>
    /// Called from ICE's framework update in every mode, so missions done by hand or in another mode still count
    /// when Dailies starts later. Never throws: an error is logged (at most once a minute) and the frame goes on.
    /// </summary>
    public static void Tick()
    {
        try
        {
            TickInner();
        }
        catch (Exception ex)
        {
            if (EzThrottler.Throttle("Dailies: done tracker error", 60_000))
                IceLogging.Error($"[Dailies] done tracker: {ex.Message}");
        }
    }

    private static void TickInner()
    {
        var cid = (ulong)Player.CID;
        if (cid == 0)
            return;

        var mgr = WKSManager.Instance();
        if (mgr == null)
            return;

        var custom = (WKSManagerCustom*)mgr;
        uint current = custom->CurrentMissionId;
        if (current != 0 && current == _active)
            _activeRank = custom->CurrentRank;
        if (current == _active && cid == _activeCid)
            return;

        // A mission that was active is now over (turned in, failed or abandoned): it counts as done today.
        if (_active != 0 && _activeCid != 0)
        {
            var today = Today(_activeCid);
            if (today == null)
                C.Dailies_Today[_activeCid] = today = new Config.DailiesDay { Day = CurrentDay() };
            today.Missions.Add(_active);
            if (_activeRank == WKSManagerCustom.MissionRank.Gold)
                today.Gold = true;
            C.SaveDebounced();
            EndedCount++;
            LastEnded = DateTime.Now;
        }

        _active = current;
        _activeCid = cid;
        _activeRank = WKSManagerCustom.MissionRank.None;
        ActiveSince = current != 0 ? DateTime.Now : DateTime.MinValue;
    }
}
