using ICE.Utilities.Cosmic_Helper;
using ICE.Utility_Ex;

namespace ICE.Ui.MainUi;

/// <summary>Keeps the planet + class filter on whatever you're on. Runs from the overlay too, so it still works with the main window closed</summary>
internal static class MissionAutoSelect
{
    /// <summary>When you land on a hub, only keep that planet in the mission filter</summary>
    public static void AutoSelectMoon(bool autoSelectMoon)
    {
        if (!autoSelectMoon) return;
        if (!MoonRegistery.TryGetMoon(Player.Territory.RowId, out var currentMoon)) return;

        var planetFlags = MoonRegistery.All.Aggregate(ItemFilter.NoItems, (flags, m) => flags | m.PlanetFilter);
        var desired = (C.ItemFilter & ~planetFlags) | currentMoon.PlanetFilter;
        if (C.ItemFilter == desired) return;

        C.ItemFilter = desired;
        C.SaveDebounced();
    }

    /// <summary>Only keep the class that you're currently on in the mission filter</summary>
    public static void AutoSelectClass(bool autoSelectClass)
    {
        if (!autoSelectClass) return;
        if (!CosmicHelper.ClassInfoDict.TryGetValue((uint)Player.Job, out var jobClass)) return;
        if (C.JobFilter == jobClass.JobFlag) return;

        C.JobFilter = jobClass.JobFlag;
        C.Save();
    }
}
