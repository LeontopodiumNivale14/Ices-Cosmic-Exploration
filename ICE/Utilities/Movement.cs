using ECommons.GameHelpers;
using ICE.IPC;
using ICE.Utilities.Cosmic_Helper;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace ICE.Utilities;

/// <summary>
/// Everything that moves the character goes through here. MappingTheRealm does the moving when it's loaded, vnavmesh when it isn't.
/// </summary>
/// <remarks>
/// vnavmesh is told to go and then asked every tick if it's still running. MappingTheRealm hands back a Task that ends with the route.
/// This keeps hold of that Task, so the rest of the plugin can treat both the same way. Only call it from the game thread.
/// </remarks>
public static class Movement
{
    private const string tag = "Movement: MappingTheRealm";

    // After this many failed routes in a row, vnavmesh gets a go for a while (if it's installed)
    private const int MaxRouteFailures = 5;
    private const int GiveUpMs = 60_000;

    private static Task? route;
    private static CancellationTokenSource? routeCancel;
    private static Vector3 routeTarget;
    private static bool routeFinished; // the last route made it to its end
    private static int routeFailures; // in a row
    private static long giveUpUntil;

    /// <summary>True when MappingTheRealm does our moving, false for vnavmesh.</summary>
    public static bool UsesMappingTheRealm => Environment.TickCount64 >= giveUpUntil && P.MappingTheRealm.IsAvailable;

    /// <summary>True when there's anything that can move us.</summary>
    public static bool Installed => UsesMappingTheRealm || P.Navmesh.Installed;

    public static bool IsReady() => UsesMappingTheRealm ? P.MappingTheRealm.IsReady() : P.Navmesh.Installed && P.Navmesh.IsReady();

    /// <summary>What we're waiting on while <see cref="IsReady"/> is false. For the logs.</summary>
    public static string ReadyStatus()
    {
        if (UsesMappingTheRealm)
            return $"MappingTheRealm: {P.MappingTheRealm.GetNavigationStatus()}";

        return P.Navmesh.Installed ? $"vnavmesh, currently at: {P.Navmesh.BuildProgress():N2}" : "neither MappingTheRealm or vnavmesh is installed";
    }

    public static bool IsRunning()
    {
        UpdateRoute();
        return route != null || (P.Navmesh.Installed && P.Navmesh.IsRunning());
    }

    /// <summary>
    /// Starts walking to a spot. False when it couldn't start yet, so try again on a later tick.
    /// </summary>
    public static bool Start(Vector3 pos, float tolerance = 0.25f)
    {
        UpdateRoute();

        if (UsesMappingTheRealm)
            return StartRoute(pos, token => P.MappingTheRealm.MoveToAsync(pos, token));

        if (!P.Navmesh.Installed || !P.Navmesh.IsReady())
            return false;

        P.Navmesh.SetTolerance(tolerance);
        P.Navmesh.PathfindAndMoveTo(pos, false);
        return true;
    }

    /// <summary>
    /// MappingTheRealm only: walks to wherever it can stand within range of a spot, for when the exact spot left us just short.
    /// </summary>
    public static bool StartNear(Vector3 pos, float range)
    {
        UpdateRoute();

        // Only the walking. Aethernet, Stellar Return and the red alert npc are picked by Task_NavmeshMove
        var options = new MovementOptions
        {
            UseMount = false,
            UseFlight = false,
            UseAetherytes = false,
            UseAethernet = false,
            UseWarps = false,
            UseChocoboPorter = false,
        };
        var territory = Player.Territory.RowId;

        // A bit inside of the range, so stopping right on the edge still counts
        return StartRoute(pos, token => P.MappingTheRealm.PathToAreaAsync(territory, pos, range * 0.85f, token, options));
    }

    /// <summary>
    /// True when MappingTheRealm says it finished the route to this spot, and we're still standing there.<br></br>
    /// It's happy with being up to 1.5 away, so checking the distance alone could have us restarting a route that's already done.
    /// </summary>
    public static bool FinishedAt(Vector3 pos)
    {
        UpdateRoute();
        return route == null && routeFinished
            && Vector3.Distance(routeTarget, pos) < 2f
            && Player.DistanceTo(routeTarget) < 2f;
    }

    /// <summary>Stops whatever is moving us. Safe to call when either plugin isn't loaded.</summary>
    public static void Stop()
    {
        StopRoute();

        if (P.Navmesh.Installed && P.Navmesh.IsRunning())
            P.Navmesh.Stop();
    }

    /// <summary>Cancels our MappingTheRealm route, and does nothing if we don't have one.</summary>
    public static void StopRoute()
    {
        var cancel = routeCancel;
        route = null;
        routeCancel = null;
        routeFinished = false;
        cancel?.Cancel();
    }

    /// <summary>
    /// The path between two spots, without moving. Null when there isn't one. Fine to call from a background thread.
    /// </summary>
    public static async Task<List<Vector3>?> FindPath(Vector3 from, Vector3 to)
    {
        // IPC calls belong on the game thread, the pathfinding itself still runs in the background
        var path = await Svc.Framework.Run<List<Vector3>?>(async () =>
        {
            try
            {
                if (UsesMappingTheRealm)
                {
                    var points = await P.MappingTheRealm.CalculatePathAsync(from, to);
                    return points is { Length: > 0 } ? points.ToList() : null;
                }

                return P.Navmesh.Installed ? await P.Navmesh.Pathfind(from, to, false) : null;
            }
            catch (Exception ex)
            {
                IceLogging.Debug($"No path from {from:N2} to {to:N2}: {ex.Message}", "Movement: Find Path");
                return null;
            }
        });

        return path;
    }

    private static bool StartRoute(Vector3 target, Func<CancellationToken, Task> start)
    {
        if (route != null)
            return false;

        if (!P.MappingTheRealm.IsReady())
            return false;

        // A route that was just cancelled takes a moment to wind down, and a new one is refused until then
        if (P.MappingTheRealm.IsPathing())
        {
            if (EzThrottler.Throttle("Waiting on the previous MTR route", 1000))
                IceLogging.Debug("Waiting for the previous route to end", tag);

            return false;
        }

        IceLogging.Debug($"Starting route to {target:N2}", tag);
        routeTarget = target;
        routeFinished = false;
        routeCancel = new();
        route = start(routeCancel.Token);
        return true;
    }

    // Lets go of the route once it has ended, and keeps track of how it went
    private static void UpdateRoute()
    {
        if (route == null)
            return;

        if (!route.IsCompleted)
        {
            // Unloaded while we were on our way, so that route is never going to end
            if (!P.MappingTheRealm.IsAvailable)
                StopRoute();

            return;
        }

        var finished = route;
        route = null;
        routeCancel = null;

        if (finished.IsCompletedSuccessfully)
        {
            routeFinished = true;
            routeFailures = 0;
            return;
        }

        routeFailures++;
        IceLogging.Warning($"Route to {routeTarget:N2} ended early (attempt {routeFailures}): {finished.Exception?.GetBaseException().Message ?? "cancelled"}", tag);

        if (routeFailures >= MaxRouteFailures && P.Navmesh.Installed)
        {
            IceLogging.Error($"MappingTheRealm failed {routeFailures} times in a row, using vnavmesh for the next minute", tag);
            routeFailures = 0;
            giveUpUntil = Environment.TickCount64 + GiveUpMs;
        }
    }
}
