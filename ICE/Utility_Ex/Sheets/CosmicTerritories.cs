using ICE.Utilities.Cosmic_Helper;
using ICE.Utility_Ex;
using ICE.Utility_Ex.Sheets;
using Lumina.Excel.Sheets;
using System;
using System.Collections.Generic;
using System.Text;

namespace ICE.Utilities.Sheets;

public static partial class CosmicInfo
{
    // PlaceName -> TerritoryType. 0 means several moons share the name.
    private static readonly Lazy<Dictionary<uint, uint>> Territories = new(BuildLookup);

    /// <summary>Returns the mission's TerritoryType ID, or 0 if it can't be placed.</summary>
    public static uint Resolve(WKSMissionUnit mission)
    {
        if (Territories.Value.TryGetValue(mission.PlaceName.RowId, out var territoryId) && territoryId != 0)
            return territoryId;

        var fallback = MoonRegistery.ResolveTerritoryFromMissionRowId(mission.RowId);
        if (fallback == 0)
            IceLogging.Warning($"[CosmicTerritoryResolver] No territory for mission {mission.RowId}");
        else
            IceLogging.Debug($"[CosmicTerritoryResolver] Mission {mission.RowId} used the row ID fallback -> {fallback}");

        return fallback;
    }

    private static Dictionary<uint, uint> BuildLookup()
    {
        var lookup = new Dictionary<uint, uint>();
        var wksTerritorySheet = Svc.Data.GetExcelSheet<WKSTerritoryInfo>();

        var ids = MoonRegistery.TerritoryIds
            .Concat(wksTerritorySheet.Select(x => x.TerritoryType.RowId))
            .Where(id => id != 0)
            .Distinct();

        foreach (var id in ids)
        {
            if (ExcelHelper.TerritorySheet.GetRowOrDefault(id) is not { } territory)
                continue;

            Add(territory.PlaceName.RowId, id);
            if (territory.Map.ValueNullable is { } map)
                Add(map.PlaceName.RowId, id);
        }

        return lookup;

        void Add(uint placeName, uint id)
        {
            if (placeName == 0) return;
            var shared = lookup.TryGetValue(placeName, out var existing) && existing != id;
            lookup[placeName] = shared ? 0 : id;
        }
    }
}
