using Dalamud.Plugin.Ipc.Exceptions;
using ICE.Utilities.GatheringHelper.RouteLoader;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace ICE.Utilities.GatheringHelper.FanGenerator;

/// <summary>
/// Feeds the fan rules in <see cref="FanFinder"/> from MappingTheRealm's mesh, or from vnavmesh when that isn't there.
/// </summary>
public static class FanSource
{
    private static readonly TimeSpan PathTimeout = TimeSpan.FromSeconds(3);
    private const float PathEndSlack = 1f;
    private const float GridRadius = 12f;
    private const float GridCell = 0.2f;
    private static readonly float[] GridHeights = [0f, -1f, -2f, 1f, 2f];

    /// <summary>
    /// New fan for this node, the node itself isn't changed. Null when there's nowhere to stand.<br></br>
    /// Throws an <see cref="InvalidOperationException"/> with a readable message when it can't be done right now.
    /// </summary>
    public static Task<FanResult?> GenerateAsync(NodeInfo node) => Svc.Framework.RunOnTick(() => StartAsync(node.Position));

    // Has to start on the game thread, the searching itself happens in the background
    private static async Task<FanResult?> StartAsync(Vector3 position)
    {
        var options = new FanOptions(C.FanGen_Side, FanFinder.AngleTo(position, Player.Position), C.FanGen_ClosestMaxArc, C.FanGen_StayLevel, C.FanGen_WallBuffer);

        if (LoadGround(position) is { } loading)
        {
            var reach = FromPlayer();
            var ground = await loading;
            return await Task.Run(() => FanFinder.FindGatheringFan(position, options, ground.Floor, ClearOnGameThread, reach));
        }

        if (!P.Navmesh.Installed)
            throw new InvalidOperationException("Needs an up to date MappingTheRealm, or vnavmesh");
        if (!P.Navmesh.IsReady())
            throw new InvalidOperationException("vnavmesh isn't ready");

        RequireCollision(position, VnavFloor);
        return await Task.Run(() => FanFinder.FindGatheringFan(position, options, VnavFloor, ClearOnGameThread));
    }

    /// <summary>The ground at or under a point that you can walk to, from whichever plugin moves us. Null when there's none, or no mesh to ask.</summary>
    public static Vector3? GroundUnder(Vector3 point)
    {
        if (Movement.UsesMappingTheRealm)
        {
            try { return MtrFloor(point, 0.2f); }
            catch (IpcNotReadyError) { } // Too old to have that one
        }

        return P.Navmesh.Installed && P.Navmesh.IsReady() ? VnavFloor(point, 0.2f) : null;
    }

    // The mesh lookups run in the background, but collision can't, so hop over for just that part
    private static bool[] ClearOnGameThread(IReadOnlyList<(Vector3 From, Vector3 To)> lines) =>
        Svc.Framework.RunOnFrameworkThread(() => FanFinder.CheckClear(lines)).GetAwaiter().GetResult();

    private static Vector3? MtrFloor(Vector3 point, float range) => P.MappingTheRealm.GetFloor(point, range);

    // The floor itself can be on top of a rock, so it also has to be somewhere you can get to
    private static Vector3? VnavFloor(Vector3 point, float range) =>
        P.Navmesh.PointOnFloor(point, false, range) is { } floor && P.Navmesh.NearestPointReachable(floor, 0.5f, 0.5f) != null ? floor : null;

    /// <summary>
    /// All the ground around the node from MappingTheRealm's walkable grid, minus the parts inside rocks.<br></br>
    /// Null when MappingTheRealm isn't there, or is too old to have that grid (needs 2.0.0.7).
    /// </summary>
    private static Task<WalkableArea>? LoadGround(Vector3 position)
    {
        if (!P.MappingTheRealm.IsAvailable)
            return null;

        var timeout = new CancellationTokenSource(PathTimeout);
        List<Task<(Vector2 Origin, int Size, float[] Heights)?>> requests;
        try
        {
            var mesh = P.MappingTheRealm.GetMeshStatus();
            if (!mesh.GroundReady || mesh.TerritoryId != Svc.ClientState.TerritoryType)
                throw new InvalidOperationException("MTR's ground mesh isn't ready");

            RequireCollision(position, MtrFloor);
            // A grid only has one floor per cell, the one closest to the height asked for. A few heights also get the ones under a branch or ledge.
            requests = GridHeights.Select(height =>
                P.MappingTheRealm.GetWalkableGridAsync(position + new Vector3(0, height, 0), GridRadius, GridCell, timeout.Token)).ToList();
        }
        catch (Exception ex) when (ex is IpcNotReadyError or IpcLengthMismatchError) // Before 2.0.0.7 the grid took one value less
        {
            timeout.Dispose();
            return null;
        }

        return BuildGround(position, requests, C.FanGen_GridReach, timeout);
    }

    private static async Task<WalkableArea> BuildGround(Vector3 position, List<Task<(Vector2 Origin, int Size, float[] Heights)?>> requests, float edgeReach, CancellationTokenSource timeout)
    {
        using var _ = timeout;
        var grids = (await Task.WhenAll(requests).WaitAsync(timeout.Token)).OfType<(Vector2 Origin, int Size, float[] Heights)>().ToList();
        if (grids.Count < requests.Count)
            throw new InvalidOperationException("MTR's ground mesh isn't ready");

        return await Task.Run(() =>
        {
            var ground = new WalkableArea(grids[0].Origin, grids[0].Size, GridCell, grids.Select(g => g.Heights).ToList(), position, edgeReach, ClearOnGameThread);
            IceLogging.Info($"Ground around {position:N2}: {ground.Summary}", "Fan Generator");
            return ground;
        });
    }

    // Can we walk to the fan from where we are?
    private static FanFinder.ReachCheck? FromPlayer()
    {
        if (!C.FanGen_CheckReach)
            return null;

        var player = Player.Position;
        // Paths have to start on the ground, and we may be jumping or on a mount
        var ground = MtrFloor(player + new Vector3(0, 0.5f, 0), 1f) ?? player;

        // Picking a fan can take a few tries that mostly ask about the same spots
        var known = new Dictionary<(int, int, int), Task<bool>>();
        return spots => Task.WhenAll(spots.Select(spot =>
        {
            var key = ((int)MathF.Round(spot.X * 4), (int)MathF.Round(spot.Y * 4), (int)MathF.Round(spot.Z * 4));
            return known.TryGetValue(key, out var answer) ? answer : known[key] = HasPathAsync(ground, spot);
        })).GetAwaiter().GetResult();
    }

    private static async Task<bool> HasPathAsync(Vector3 from, Vector3 to)
    {
        using var timeout = new CancellationTokenSource(PathTimeout);
        try
        {
            var path = await Svc.Framework.RunOnTick(() => P.MappingTheRealm.CalculatePathAsync(from, to, timeout.Token))
                .WaitAsync(timeout.Token).ConfigureAwait(false);
            // A path that stops short didn't make it
            return path.Length > 0 && Vector3.Distance(path[^1], to) <= PathEndSlack;
        }
        catch (Exception ex)
        {
            IceLogging.Debug($"No path from {from:N2} to {to:N2}: {ex.Message}", "Fan Generator");
            return false;
        }
    }

    // The mesh has the ground of the whole zone, but the game only has the collision of what's around the player.
    // Without it every rock and wall check comes back clear.
    private static void RequireCollision(Vector3 nodePos, FanFinder.FloorLookup floor)
    {
        var lines = new List<(Vector3 From, Vector3 To)>();
        for (int angle = 0; angle < 360; angle += 30)
        {
            if (floor(FanFinder.PointOnFan(nodePos, angle, 1.5f) + new Vector3(0, 0.5f, 0), 0.5f) is { } ground)
                lines.Add((ground + new Vector3(0, 1f, 0), ground - new Vector3(0, 1f, 0)));
        }

        if (lines.Count > 0 && FanFinder.CheckClear(lines).All(clear => clear))
            throw new InvalidOperationException("Too far from the node to see rocks and walls, move closer");
    }
}
