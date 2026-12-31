#if DEBUG
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using ICE.Utilities.GatheringHelper.RouteLoader;
using ICE.Utility_Ex;
using ICE.Utility_Ex.Sheets;
using Lumina.Data.Files;
using Lumina.Data.Parsing.Layer;
using Lumina.Excel.Sheets;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace ICE.Utilities;

/// <summary>
/// Remembers every spot that a drone has shown up at, for each planet. Debug build only. <br></br>
/// Has its own file (DroneLocations.json in the config folder), so it's easy to copy somewhere else
/// </summary>
internal static class DroneLocations
{
    public const uint MarkerIcon = 63989;
    public const uint ArtifactId = 2015138;

    public sealed class Spot
    {
        public float X { get; set; }
        public float Y { get; set; }
        public float Z { get; set; }
        /// <summary>How many times one showed up here</summary>
        public int Seen { get; set; }
        /// <summary>In UTC</summary>
        public DateTime LastSeen { get; set; }
        /// <summary>True = from the artifact itself. False = we've only seen the map marker so far</summary>
        public bool Exact { get; set; }

        public Vector3 Position() => new(X, Y, Z);
    }

    // The marker and the artifact aren't always at the exact same spot
    private const float SameSpot = 5f;
    // It's still the same drone if you just walked away from it for a bit
    private static readonly TimeSpan SameDrone = TimeSpan.FromMinutes(2);

    private static Dictionary<uint, List<Spot>> spots = new();
    private static string? file;
    private static bool loaded;

    public static IReadOnlyList<Spot> Get(uint territory)
    {
        if (!loaded)
            Load(); // You can open the window without being on a planet
        return spots.GetValueOrDefault(territory) ?? [];
    }

    public static void Remove(uint territory, Spot spot)
    {
        if (spots.TryGetValue(territory, out var list) && list.Remove(spot))
            Save();
    }

    /// <summary>Every tick while you're on a planet. Works for the ones ICE does, and for the ones that you do yourself</summary>
    public static unsafe void Tick()
    {
        if (!loaded)
            Load();
        if (!IceThrottler.Throttle("Drone locations", 500) || !PlayerHelper.IsScreenReady())
            return;

        var territory = Player.Territory.RowId;
        if (!MoonRegistery.TryGetMoon(territory, out var moon) || !moon.HasCosmodrome)
            return;

        var map = AgentMap.Instance();
        if (map != null)
        {
            foreach (var marker in map->EventMarkers)
            {
                // It can still have the ones from the last planet in there
                if (marker.IconId == MarkerIcon && (marker.TerritoryTypeId == territory || GetMaps(territory).Any(x => x.RowId == marker.MapId)))
                    Add(territory, marker.Position, false);
            }
        }

        foreach (var artifact in Svc.Objects.Where(x => x.BaseId == ArtifactId))
            Add(territory, artifact.Position, true);
    }

    private static readonly Dictionary<uint, List<Map>> maps = new();

    /// <summary>Every version of the planet's map, from the empty planet to when it's all built up. All of them have the same scale, so the spots fit on any of them</summary>
    public static List<Map> GetMaps(uint territory)
    {
        if (!maps.TryGetValue(territory, out var list))
            maps[territory] = list = Svc.Data.GetExcelSheet<Map>().Where(x => x.TerritoryType.RowId == territory).OrderBy(x => x.RowId).ToList();
        return list;
    }

    private static void Add(uint territory, Vector3 position, bool exact)
    {
        if (!spots.TryGetValue(territory, out var list))
            spots[territory] = list = new();

        var now = DateTime.UtcNow;
        var spot = list.Where(x => Distance(x.Position(), position) <= SameSpot).MinBy(x => Distance(x.Position(), position));
        var changed = false;
        if (spot == null)
        {
            list.Add(spot = new() { X = position.X, Y = position.Y, Z = position.Z, Seen = 1, Exact = exact });
            IceLogging.Info($"New drone location: {position:N2} ({list.Count} on this planet now)", "Drone Locations");
            changed = true;
        }
        else if (now - spot.LastSeen > SameDrone)
        {
            spot.Seen++;
            changed = true;
        }

        if (exact && !spot.Exact)
        {
            (spot.X, spot.Y, spot.Z) = (position.X, position.Y, position.Z);
            spot.Exact = true;
            changed = true;
        }

        spot.LastSeen = now;
        if (changed)
            Save();
    }

    // Markers don't always have the right height, so that one doesn't count
    private static float Distance(Vector3 a, Vector3 b) => Vector2.Distance(new(a.X, a.Z), new(b.X, b.Z));

    /// <param name="Area">Name of the layer that it's in, ex: "UKISHIMA" or "NW"</param>
    public sealed record PossibleSpot(string Area, Vector3 Position);

    private const string TreasureLayer = "WKS_TREASURE_";
    private static readonly Dictionary<uint, List<PossibleSpot>> possible = new();

    /// <summary>
    /// Every spot that a drone can show up at, straight from the planet's layout files. <br></br>
    /// All of the ones we've seen on Oizys were right on one of the things in the WKS_TREASURE layers. Empty = that planet doesn't have those layers
    /// </summary>
    public static IReadOnlyList<PossibleSpot> GetPossible(uint territory)
    {
        if (possible.TryGetValue(territory, out var list))
            return list;

        possible[territory] = list = new();
        foreach (var (_, layer) in GetLayers(territory, out var _))
        {
            if (!layer.Name.StartsWith(TreasureLayer, StringComparison.OrdinalIgnoreCase))
                continue;

            foreach (var placed in layer.InstanceObjects.Where(x => x.AssetType == LayerEntryType.SharedGroup))
                list.Add(new(layer.Name[TreasureLayer.Length..], Position(placed)));
        }
        return list;
    }

    /// <summary>The spot that we've seen at one of the possible ones. Null = haven't seen one there yet</summary>
    public static Spot? SeenAt(uint territory, Vector3 position)
        => Get(territory).Where(x => Distance(x.Position(), position) <= SameSpot).MinBy(x => Distance(x.Position(), position));

    private static Vector3 Position(LayerCommon.InstanceObject placed)
        => new(placed.Transform.Translation.X, placed.Transform.Translation.Y, placed.Transform.Translation.Z);

    /// <summary>Everything that's placed in the zone</summary>
    private static List<(string File, LayerCommon.Layer Layer)> GetLayers(uint territory, out int files)
    {
        files = 0;
        var layers = new List<(string, LayerCommon.Layer)>();
        var bg = Svc.Data.GetExcelSheet<TerritoryType>().GetRow(territory).Bg.ToString();
        var level = bg.LastIndexOf("/level/", StringComparison.Ordinal);
        if (level < 0)
            return layers;

        foreach (var name in new[] { "planevent", "planlive", "planmap", "planner", "bg" })
        {
            var path = $"bg/{bg[..level]}/level/{name}.lgb";
            try
            {
                if (!Svc.Data.FileExists(path) || Svc.Data.GetFile<LgbFile>(path) is not { } lgb)
                    continue;

                files++;
                layers.AddRange(lgb.Layers.Select(x => (name, x)));
            }
            catch (Exception e)
            {
                IceLogging.Error($"Couldn't read {path}: {e.Message}", "Drone Locations");
            }
        }
        return layers;
    }

    /// <summary>Things of the same type, in the same layer of a layout file</summary>
    /// <param name="Hits">How many of your spots have one of these right on them</param>
    /// <param name="Used">The other way around: how many of these are on one of your spots. A lot of them = that's most likely what it's for</param>
    public sealed record FileGroup(string File, string Layer, string Type, List<Vector3> Spots, int Hits, int Used);

    // The server's spot and the one in the files should be the same if they belong together, so this can be pretty strict
    private const float RightOnIt = 1.5f;
    // There's a lot more nodes than drones, so with more room than this it finds rocks and trees that just happen to be close
    private const float RightOnNode = 0.5f;

    /// <summary>All of the nodes that are saved in the gathering routes of this planet, every node only once</summary>
    public static List<NodeInfo> GetNodes(uint territory)
        => GatheringRouteLoader.GetRoutesForTerritory(territory).SelectMany(x => x.Nodes ?? []).DistinctBy(x => x.NodeId).ToList();

    /// <summary>
    /// Shows what the layout files have at the spots that we've seen. <br></br>
    /// That's how the treasure layers got found, so it's still here in case a new planet does it differently
    /// </summary>
    public static List<FileGroup> SearchGameFiles(uint territory, out string result)
        => Compare(territory, Get(territory).Select(x => x.Position()).ToList(), RightOnIt, "drone spots", out result);

    /// <summary>Same thing, but for the gathering nodes</summary>
    public static List<FileGroup> SearchNodes(uint territory, out string result)
    {
        var nodes = GetNodes(territory);
        var groups = Compare(territory, nodes.Select(x => x.Position).ToList(), RightOnNode, "nodes", out result);

        // The files have their own type for these, so check if the game even uses it here
        var gathering = GetLayers(territory, out _).SelectMany(x => x.Layer.InstanceObjects).Where(x => x.AssetType == LayerEntryType.Gathering).ToList();
        result += $"\nReal gathering nodes in the files: {gathering.Count}";
        return groups;
    }

    private static List<FileGroup> Compare(uint territory, List<Vector3> seen, float range, string name, out string result)
    {
        var groups = new List<FileGroup>();
        var layers = GetLayers(territory, out var files);
        var everything = layers.SelectMany(x => x.Layer.InstanceObjects.Select(y => (x.File, Layer: x.Layer.Name, Object: y))).ToList();

        // By layer, and also by which model it is, since the same one can be spread out over a lot of layers
        foreach (var group in everything.GroupBy(x => (x.File, x.Layer, x.Object.AssetType)))
            Check(group.Key.File, group.Key.Layer, group.Key.AssetType.ToString(), group.Select(x => Position(x.Object)).ToList());
        foreach (var group in everything.GroupBy(x => Asset(x.Object)).Where(x => x.Key != string.Empty))
            Check("(all)", "(all)", Path.GetFileName(group.Key), group.Select(x => Position(x.Object)).ToList());

        result = $"Compared your {seen.Count} {name} with {everything.Count:N0} things in {files} files: {(groups.Count == 0 ? "nothing is on them" : $"{groups.Count} groups have something there")}";
        // The most of your spots first, and then the smallest group. Ground pieces are everywhere, so those can end up on a spot by accident
        return groups.OrderByDescending(x => x.Hits).ThenBy(x => x.Spots.Count).Take(100).ToList();

        void Check(string file, string layer, string type, List<Vector3> spots)
        {
            var hits = seen.Count(x => spots.Any(y => Distance(x, y) <= range));
            if (hits > 0)
                groups.Add(new(file, layer, type, spots, hits, spots.Count(x => seen.Any(y => Distance(x, y) <= range))));
        }

        static string Asset(LayerCommon.InstanceObject placed) => placed.Object switch
        {
            LayerCommon.SharedGroupInstanceObject shared => shared.AssetPath,
            LayerCommon.BGInstanceObject model => model.AssetPath,
            _ => string.Empty,
        };
    }

    #region File

    private static void Load()
    {
        loaded = true;
        var path = Path.Combine(Svc.PluginInterface.GetPluginConfigDirectory(), "DroneLocations.json");
        try
        {
            if (File.Exists(path))
                spots = JsonSerializer.Deserialize<Dictionary<uint, List<Spot>>>(File.ReadAllText(path)) ?? new();
            file = path;
        }
        catch (Exception e)
        {
            // No file = it doesn't save, so whatever is in there doesn't get overwritten
            IceLogging.Error($"Couldn't read {path}, so new drone locations don't get saved: {e.Message}", "Drone Locations");
        }
    }

    private static void Save()
    {
        if (file == null)
            return;

        try
        {
            File.WriteAllText($"{file}.new", JsonSerializer.Serialize(spots, new JsonSerializerOptions { WriteIndented = true }));
            File.Move($"{file}.new", file, true);
        }
        catch (Exception e)
        {
            IceLogging.Error($"Couldn't save the drone locations: {e.Message}", "Drone Locations");
        }
    }

    #endregion
}
#endif
