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
    private static bool routeChangesZones;
    private static bool routeFinished; // the last route made it to its end
    private static int routeFailures; // in a row
    private static long giveUpUntil;

    /// <summary>True when MappingTheRealm does our moving, false for vnavmesh.</summary>
    public static bool UsesMappingTheRealm => Environment.TickCount64 >= giveUpUntil && P.MappingTheRealm.IsAvailable;

    /// <summary>True when there's anything that can move us.</summary>
    public static bool Installed => UsesMappingTheRealm || P.Navmesh.Installed;

    public static bool IsReady() => UsesMappingTheRealm ? P.MappingTheRealm.IsReady() : P.Navmesh.Installed && P.Navmesh.IsReady();

    /// <summary>True when we can go to other zones, only MappingTheRealm can do that. Failing local routes has nothing to do with it</summary>
    public static bool CanChangeZones => P.MappingTheRealm.IsAvailable;

    /// <summary>True while a MappingTheRealm route of ours is going</summary>
    public static bool HasRoute
    {
        get
        {
            UpdateRoute();
            return route != null;
        }
    }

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
    /// Starts walking to a spot. False when it couldn't start yet, so try again on a later tick.<br></br>
    /// Nothing here gets you on or off a mount, use <see cref="StartWalk"/> for that.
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
    /// Like <see cref="Start"/>, but MappingTheRealm gets on the mount by itself, with our mount settings. No aethernet or teleports.<br></br>
    /// Getting off the mount again is up to whoever calls this.
    /// </summary>
    public static bool StartWalk(Vector3 pos, float tolerance = 0.25f)
    {
        if (!UsesMappingTheRealm)
            return Start(pos, tolerance);

        UpdateRoute();
        var territory = Player.Territory.RowId;
        var options = TravelOptions() with
        {
            // No point in mounting for something that's close enough to get off the mount again
            MinMountDistance = (uint)Math.Max(0, Math.Max(C.MountRadius, C.DismountRadius)),
            UseAetherytes = false,
            UseAethernet = false,
            UseWarps = false,
            UseChocoboPorter = false,
        };
        return StartRoute(pos, token => P.MappingTheRealm.PathToAsync(territory, pos, token, options));
    }

    /// <summary>
    /// Goes to a spot in this zone with whatever MappingTheRealm thinks is the fastest, aethernet and all. vnavmesh just walks there.
    /// </summary>
    public static bool StartTravel(Vector3 pos)
    {
        if (!UsesMappingTheRealm)
            return Start(pos);

        UpdateRoute();
        var territory = Player.Territory.RowId;
        var options = TravelOptions();
        return StartRoute(pos, token => P.MappingTheRealm.PathToAsync(territory, pos, token, options));
    }

    /// <summary>
    /// MappingTheRealm only: walks to wherever it can stand within range of a spot, for when the exact spot left us just short.
    /// </summary>
    public static bool StartNear(Vector3 pos, float range)
    {
        UpdateRoute();

        // We're basically there already, so only the walking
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
    /// MappingTheRealm only: goes to another zone, with whatever it needs to get there. False when it couldn't start yet, so try again on a later tick.<br></br>
    /// <see cref="HasRoute"/> turns false when it ends, so check the zone to know if it worked.
    /// </summary>
    public static bool StartToZone(uint territory)
    {
        UpdateRoute();

        var options = TravelOptions();

        // The zone we're leaving might not have a mesh, and a teleport doesn't need one
        return StartRoute(Vector3.Zero, token => P.MappingTheRealm.PathToTerritoryAsync(territory, token, options), changesZones: true);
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

    /// <summary>If we're allowed to use a mount right now</summary>
    public static bool UseMount => CosmicHelper.CurrentLunarMission != 0 ? C.UseMountInMission : C.UseMountOutsideMission;

    // Our own settings where we have them, everything else is up to what's set in MappingTheRealm
    private static MovementOptions TravelOptions() => new()
    {
        UseMount = UseMount,
        UseMountRoulette = Char_Info.MountId == 0,
        MountId = Char_Info.MountId == 0 ? null : Char_Info.MountId,
        MinMountDistance = (uint)Math.Max(0, C.MountRadius),
        UseAethernet = C.UseAethernet ? null : false,
    };

    private static bool StartRoute(Vector3 target, Func<CancellationToken, Task> start, bool changesZones = false)
    {
        if (route != null)
            return false;

        if (!changesZones && !P.MappingTheRealm.IsReady())
            return false;

        // A route that was just cancelled takes a moment to wind down, and a new one is refused until then
        if (P.MappingTheRealm.IsPathing())
        {
            if (IceThrottler.Throttle("Waiting on the previous MTR route", 1000))
                IceLogging.Debug("Waiting for the previous route to end", tag);

            return false;
        }

        IceLogging.Debug(changesZones ? "Starting route to another zone" : $"Starting route to {target:N2}", tag);
        routeTarget = target;
        routeChangesZones = changesZones;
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
            routeFinished = !routeChangesZones;
            routeFailures = 0;
            return;
        }

        var reason = finished.Exception?.GetBaseException().Message ?? "cancelled";

        // Says nothing about walking around here, so it shouldn't count towards swapping to vnavmesh
        if (routeChangesZones)
        {
            IceLogging.Warning($"Route to another zone ended early: {reason}", tag);
            return;
        }

        routeFailures++;
        IceLogging.Warning($"Route to {routeTarget:N2} ended early (attempt {routeFailures}): {reason}", tag);

        if (routeFailures >= MaxRouteFailures && P.Navmesh.Installed)
        {
            IceLogging.Error($"MappingTheRealm failed {routeFailures} times in a row, using vnavmesh for the next minute", tag);
            routeFailures = 0;
            giveUpUntil = Environment.TickCount64 + GiveUpMs;
        }
    }
}
