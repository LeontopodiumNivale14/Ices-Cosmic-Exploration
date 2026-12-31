using System.Collections.Generic;

namespace ICE.Utilities.GatheringHelper.RouteLoader;

/// <summary>
/// Knows which routes were changed since they were loaded or saved. Editing changes the loaded routes directly,
/// so this compares them with how they were instead of having every button report it.
/// </summary>
public static class RouteEdits
{
    private static readonly Dictionary<uint, int> saved = new();
    private static Dictionary<uint, GatheringRoute>? loaded;

    private static readonly HashSet<uint> changed = [];
    private static int checkedFrame = -1;

    /// <summary>Routes with changes that aren't in a file yet, by id</summary>
    public static IReadOnlySet<uint> Changed
    {
        get
        {
            // Asked for a lot while drawing the lists, once a frame is plenty
            if (checkedFrame != ImGui.GetFrameCount())
                Check();
            return changed;
        }
    }

    public static bool HasChanges(uint territoryId) => Changed.Any(id => GatheringRouteLoader.GetRoute(id)?.TerritoryId == territoryId);

    /// <summary>Saves everything that was changed on this planet</summary>
    public static void Save(uint territoryId)
    {
        Check();
        var routes = GatheringRouteLoader.GetRoutesForTerritory(territoryId).Where(x => changed.Contains(x.RouteId)).ToList();
        if (routes.Count == 0)
            return;

        GatheringRouteLoader.SaveRoutes(territoryId, routes);
        foreach (var route in routes)
            saved[route.RouteId] = StateOf(route);
        Check();
    }

    /// <summary>Goes back to what's in the files, for all of the planets</summary>
    public static void Discard()
    {
        GatheringRouteLoader.LoadAllRoutes();
        Check();
    }

    private static void Check()
    {
        checkedFrame = ImGui.GetFrameCount();

        var routes = GatheringRouteLoader.LoadedRoutes;
        if (!ReferenceEquals(loaded, routes))
        {
            loaded = routes;
            saved.Clear();
        }

        changed.Clear();
        foreach (var (id, route) in routes)
        {
            int state = StateOf(route);
            // Not seen before means that it just got loaded or created
            if (!saved.TryAdd(id, state) && saved[id] != state)
                changed.Add(id);
        }
    }

    private static int StateOf(GatheringRoute route)
    {
        var hash = new HashCode();
        foreach (var node in route.Nodes)
        {
            hash.Add(node.NodeId);
            hash.Add(node.Position);
            hash.Add(node.Fan.Fan_StartAngle);
            hash.Add(node.Fan.Fan_EndAngle);
            hash.Add(node.Fan.Fan_DistanceMin);
            hash.Add(node.Fan.Fan_DistanceMax);
            hash.Add(node.Fan.Fan_Height);
        }
        return hash.ToHashCode();
    }
}
