using ICE.Utilities.Cosmic_Helper;
using ICE.Utility_Ex;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text.Json;

namespace ICE.Utilities.GatheringHelper.RouteLoader;

public static class GatheringRouteLoader
{
    private static readonly JsonSerializerOptions ReadOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        Converters = { new Vector3Converter() }
    };

    private static readonly JsonSerializerOptions WriteOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new Vector3Converter() }
    };

    public static Dictionary<uint, GatheringRoute> LoadedRoutes = new();

    /// <summary>Every node of a planet, by territory. The routes point to the same nodes, so editing one there changes it here too</summary>
    public static Dictionary<uint, TerritoryNodes> LoadedNodes = new();


    // ── Loading ──────────────────────────────────────────────────────────────

    public static void LoadAllRoutes() => LoadAllRoutes(GetBasePath());

    /// <summary>
    /// Loads the embedded routes and nodes, plus any on disk under <paramref name="basePath"/>.<br></br>
    /// Safe to call off the game thread: it doesn't read the config (resolve the path on the game thread first)
    /// and it only swaps in <see cref="LoadedRoutes"/> once everything is done, so readers never see a half-built dictionary.
    /// </summary>
    public static void LoadAllRoutes(string basePath)
    {
        var routes = new Dictionary<uint, GatheringRoute>();
        var nodes = new Dictionary<uint, TerritoryNodes>();

        LoadEmbedded(routes, nodes);
        LoadDisk(routes, nodes, basePath);

        foreach (var route in routes.Values)
            FillNodes(route, nodes);

        IceLog.Information($"Loaded {routes.Count} gathering routes, {nodes.Values.Sum(x => x.Nodes.Count)} nodes");
        LoadedNodes = nodes;
        LoadedRoutes = routes;
    }

    private static void LoadEmbedded(Dictionary<uint, GatheringRoute> routes, Dictionary<uint, TerritoryNodes> nodes)
    {
        var assembly = Assembly.GetExecutingAssembly();

        foreach (var resourceName in assembly.GetManifestResourceNames().Where(r => r.EndsWith(".json")))
        {
            bool isRoute = resourceName.Contains(".GatherRoutes.Routes.");
            bool isNodes = resourceName.Contains(".GatherRoutes.Nodes.");
            if (!isRoute && !isNodes)
                continue;

            try
            {
                using var stream = assembly.GetManifestResourceStream(resourceName)!;
                using var reader = new StreamReader(stream);
                var json = reader.ReadToEnd();

                if (isNodes)
                {
                    if (JsonSerializer.Deserialize<TerritoryNodes>(json, ReadOptions) is { } territory)
                        MergeNodes(nodes, territory);
                    continue;
                }

                var route = JsonSerializer.Deserialize<GatheringRoute>(json, ReadOptions);
                if (route == null) continue;

                if (!routes.TryAdd(route.RouteId, route))
                    IceLog.Warning($"Duplicate routeId {route.RouteId} in {resourceName}, skipping");
            }
            catch (Exception ex)
            {
                IceLog.Error($"Failed to load embedded {resourceName}: {ex.Message}");
            }
        }
    }

    private static void LoadDisk(Dictionary<uint, GatheringRoute> routes, Dictionary<uint, TerritoryNodes> nodes, string basePath)
    {
        if (!Directory.Exists(basePath))
            return;

        var newRoutes = new List<GatheringRoute>();
        var newNodes = new List<TerritoryNodes>();
        int loaded = 0, overridden = 0, old = 0;

        void AddRoute(GatheringRoute route)
        {
            if (routes.ContainsKey(route.RouteId)) overridden++;
            else loaded++;

            routes[route.RouteId] = route;
        }

        foreach (var file in Directory.GetFiles(basePath, "*.json", SearchOption.AllDirectories))
        {
            try
            {
                var json = File.ReadAllText(file);

                // Goes by what's inside of the file, so it doesn't matter which folder it's in
                switch (GetFileType(json))
                {
                    case FileType.OldRoute:
                        var oldRoute = JsonSerializer.Deserialize<OldRouteFile>(json, ReadOptions)!;
                        // An empty one was only waiting for nodes to be added, so it shouldn't replace a real route
                        if (oldRoute.Nodes is not { Count: > 0 } && routes.ContainsKey(oldRoute.RouteId))
                            break;

                        MergeNodes(nodes, oldRoute.ToNodes());
                        AddRoute(oldRoute.ToRoute());
                        old++;
                        break;

                    case FileType.Route:
                        newRoutes.Add(JsonSerializer.Deserialize<GatheringRoute>(json, ReadOptions)!);
                        break;

                    case FileType.Nodes:
                        newNodes.Add(JsonSerializer.Deserialize<TerritoryNodes>(json, ReadOptions)!);
                        break;
                }
            }
            catch (Exception ex)
            {
                IceLog.Error($"Failed to load {file}: {ex.Message}");
            }
        }

        // These go last, so they win from an old file that's still sitting there
        foreach (var territory in newNodes)
            MergeNodes(nodes, territory);
        foreach (var route in newRoutes)
            AddRoute(route);

        IceLog.Information($"Loaded {loaded} disk routes, {overridden} overrides ({old} in the old format) from {basePath}");
    }

    private enum FileType { Unknown, OldRoute, Route, Nodes }

    private static FileType GetFileType(string json)
    {
        using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        var root = doc.RootElement;

        if (root.ValueKind != JsonValueKind.Object) return FileType.Unknown;
        if (root.TryGetProperty("route_id", out _)) return FileType.OldRoute;
        if (root.TryGetProperty("routeId", out _)) return FileType.Route;
        if (root.TryGetProperty("nodes", out _)) return FileType.Nodes;
        return FileType.Unknown;
    }

    /// <summary>Goes node by node instead of replacing the whole planet, so a file you've saved can't hide nodes that got added to the plugin later</summary>
    private static void MergeNodes(Dictionary<uint, TerritoryNodes> target, TerritoryNodes source)
    {
        if (!target.TryGetValue(source.TerritoryId, out var territory))
        {
            target[source.TerritoryId] = source;
            return;
        }

        foreach (var node in source.Nodes)
            SetNode(territory, node);
    }

    private static void SetNode(TerritoryNodes territory, NodeInfo node)
    {
        var index = territory.Nodes.FindIndex(x => x.NodeId == node.NodeId);
        if (index >= 0)
            territory.Nodes[index] = node;
        else
            territory.Nodes.Add(node);
    }

    private static void FillNodes(GatheringRoute route, Dictionary<uint, TerritoryNodes> nodes)
    {
        nodes.TryGetValue(route.TerritoryId, out var territory);
        route.Nodes = new();

        foreach (var id in route.NodeIds)
        {
            var node = territory?.Nodes.FirstOrDefault(x => x.NodeId == id);
            if (node is { Locations.Count: > 0 })
                route.Nodes.Add(node);
            else
                IceLog.Warning($"Route {route.RouteId}: no data for node {id}, skipping it");
        }
    }

    // ── Saving ───────────────────────────────────────────────────────────────

    /// <summary>
    /// Saves these routes, and the file with all of the planet's nodes that goes with them.<br></br>
    /// Doesn't reload anything, so changes you haven't saved yet on other planets stay
    /// </summary>
    public static void SaveRoutes(uint territoryId, params IReadOnlyCollection<GatheringRoute> routes)
    {
        if (!MoonRegistery.TryGetMoon(territoryId, out var moon))
        {
            IceLog.Error($"SaveRoutes: unknown territory {territoryId}");
            return;
        }

        var planet = $"{moon.TerritoryId} - {moon.DisplayName}";
        var routeDir = Path.Combine(GetBasePath(), "Routes", planet);
        var nodeDir = Path.Combine(GetBasePath(), "Nodes");
        Directory.CreateDirectory(routeDir);
        Directory.CreateDirectory(nodeDir);

        // Nodes first, a route without its nodes is no use
        if (routes.Any(x => x.Nodes.Count > 0))
        {
            if (!LoadedNodes.TryGetValue(territoryId, out var territory))
                LoadedNodes[territoryId] = territory = new() { TerritoryId = territoryId };

            territory.ZoneName = moon.DisplayName;
            foreach (var node in routes.SelectMany(x => x.Nodes))
                SetNode(territory, node);
            territory.Nodes = territory.Nodes.OrderBy(x => x.NodeId).ToList();

            File.WriteAllText(Path.Combine(nodeDir, $"{planet}.json"), JsonSerializer.Serialize(territory, WriteOptions));
        }

        foreach (var route in routes)
        {
            route.ZoneName = moon.DisplayName;
            route.NodeIds = route.Nodes.Select(x => x.NodeId).ToList();
            route.LastUpdated = DateTime.UtcNow.ToString("O");

            var path = Path.Combine(routeDir, $"{route.RouteId}.json");
            File.WriteAllText(path, JsonSerializer.Serialize(route, WriteOptions));
            LoadedRoutes[route.RouteId] = route;
            IceLog.Verbose($"Saved route {route.RouteId} -> {path}");
        }
    }

    // ── Stubs ────────────────────────────────────────────────────────────────

    /// <summary>
    /// Creates stub route files for any gathering missions in CosmicInfo.Missions
    /// that don't already have a route file. It has no nodes until they're captured in-mission.
    /// </summary>
    public static HashSet<uint> CreateMissingStubs(bool dryRun = false)
    {
        var routes = LoadedRoutes;
        var created = new HashSet<uint>();

        foreach (var (missionId, info) in CosmicInfo.Missions)
        {
            if (!info.Jobs.Contains(16) && !info.Jobs.Contains(17))
                continue;

            if (routes.ContainsKey(info.MapInfo.GatherKey))
                continue;

            uint jobId = info.Jobs.Contains(17) ? 17u : 16u;

            IceLogging.Info($"Missing stub: route {info.MapInfo.GatherKey}, territory {info.MapInfo.TerritoryId}, job {jobId}");

            var stub = new GatheringRoute
            {
                RouteId = info.MapInfo.GatherKey,
                TerritoryId = info.MapInfo.TerritoryId,
                GatheringJobId = jobId,
                Author = string.IsNullOrWhiteSpace(C.AuthorName) ? "Ice" : C.AuthorName
            };

            if (!dryRun)
                SaveRoutes(stub.TerritoryId, stub);
            created.Add(info.MapInfo.GatherKey);
        }

        IceLogging.Info(dryRun
            ? $"Dry run: {created.Count} stubs would be created"
            : $"Created {created.Count} stub routes");

        return created;
    }

    // ── Queries ──────────────────────────────────────────────────────────────

    public static GatheringRoute? GetRoute(uint routeId)
    {
        var routes = LoadedRoutes;
        return routes.TryGetValue(routeId, out var route) ? route : null;
    }

    public static bool HasNode(uint routeId) => GetRoute(routeId)?.Nodes.Count > 0;

    public static List<GatheringRoute> GetRoutesForTerritory(uint territoryId) =>
        LoadedRoutes.Values.Where(r => r.TerritoryId == territoryId).ToList();

    public static List<GatheringRoute> GetRoutesForJob(uint jobId) =>
        LoadedRoutes.Values.Where(r => r.GatheringJobId == jobId).ToList();

    public static List<GatheringRoute> GetIncompleteRoutes() =>
        LoadedRoutes.Values.Where(r => r.Nodes.Count == 0).ToList();

    public static List<uint> AddedNodes() =>
        LoadedRoutes.Values.SelectMany(r => r.Nodes).Select(n => n.NodeId).Distinct().ToList();

    // ── Internals ────────────────────────────────────────────────────────────

    internal static string GetBasePath() =>
        !string.IsNullOrEmpty(C.CustomRoutePath)
            ? C.CustomRoutePath
            : Path.Combine(Svc.PluginInterface.ConfigDirectory.FullName, "GatheringRoutes");
}
