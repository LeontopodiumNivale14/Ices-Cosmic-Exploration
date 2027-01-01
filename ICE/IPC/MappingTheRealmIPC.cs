using Dalamud.Plugin.Ipc.Exceptions;
using ChillCore.IPC;
using System.Threading;
using System.Threading.Tasks;

namespace ICE.IPC;

/// <summary>
/// Per-request travel settings. Anything left null uses whatever is set in MappingTheRealm.
/// </summary>
/// <remarks>
/// Dalamud copies this across to MappingTheRealm by property name, so the names and types have to match theirs.
/// </remarks>
public sealed record MovementOptions
{
    public bool? UseMount { get; init; }
    public bool? UseMountRoulette { get; init; }
    public uint? MountId { get; init; }
    public uint? MinMountDistance { get; init; }
    public bool? UseFlight { get; init; }
    public bool? UseAetherytes { get; init; }
    public bool? UseAethernet { get; init; }
    public bool? UseWarps { get; init; }
    public bool? UseChocoboPorter { get; init; }
}

public sealed class MappingTheRealmIPC
{
    public const string Name = "MappingTheRealm";
    public const string Repo = "https://puni.sh/api/repository/knightmore";
    public MappingTheRealmIPC() => IceIPC.Init(this, Name);

    // No SafeWrapper on purpose: it would turn a failed call into a null Task, and awaiting that hides the real error.
#pragma warning disable CS0649 // IceIPC assigns these
    [IceIPC] public readonly Func<int> ApiVersion;
    [IceIPC] public readonly Func<bool> IsReady;
    [IceIPC] public readonly Func<bool> IsPathing;
    [IceIPC] public readonly Func<string> GetNavigationStatus;
    [IceIPC] public readonly Func<(uint TerritoryId, bool GroundReady, bool FlightReady, bool JumpsReady, bool IsBuilding, float Progress)> GetMeshStatus;

    [IceIPC("Stop")] private readonly Action StopIpc;
    [IceIPC("GetFloor")] private readonly Func<Vector3, bool, float, Vector3?> FloorIpc;
    [IceIPC("GetWalkableGrid")] private readonly Func<Vector3, float, float, float, CancellationToken, Task<(Vector2 Origin, int Size, float[] Heights)?>> WalkableGridIpc;
    [IceIPC] private readonly Func<Vector3, Vector3, bool, CancellationToken, Task<Vector3[]>> CalculatePath;
    [IceIPC] private readonly Func<Vector3, bool, Task> MoveTo;
    [IceIPC] private readonly Func<uint, Vector3, float, bool, MovementOptions?, Task> PathToArea;
    [IceIPC] private readonly Func<uint, MovementOptions?, Task> PathToTerritory;
    [IceIPC] private readonly Func<uint, Vector3, MovementOptions?, Task> PathTo;
#pragma warning restore CS0649

    /// <summary>True when MappingTheRealm is loaded and has the calls we need. Older versions don't have IsReady.</summary>
    public bool IsAvailable
    {
        get
        {
            try
            {
                if (ApiVersion() < 1)
                    return false;

                _ = IsReady();
                return true;
            }
            catch (IpcNotReadyError)
            {
                return false;
            }
        }
    }

    /// <summary>Highest ground at or under a point that you can get to, null if there's none</summary>
    public Vector3? GetFloor(Vector3 point, float radius) => FloorIpc(point, false, radius);

    /// <summary>
    /// Ground heights around a point, row by row (z * Size + x), measured in the middle of each cell. NaN where there's no ground.<br></br>
    /// With several floors it's the one closest to the center's height. Doesn't care whether you can get there. Null when the mesh isn't ready.
    /// </summary>
    public Task<(Vector2 Origin, int Size, float[] Heights)?> GetWalkableGridAsync(Vector3 center, float radius, float cellSize, CancellationToken token) =>
        // The 0 is how far the grid is rotated (new in 2.0.0.7), so ours stays lined up with the world
        WalkableGridIpc(center, radius, cellSize, 0f, token);

    public Task<Vector3[]> CalculatePathAsync(Vector3 from, Vector3 to, CancellationToken token = default) =>
        CalculatePath(from, to, false, token);

    /// <summary>Walks to a point in the current zone. Finishes when the route does.</summary>
    public Task MoveToAsync(Vector3 point, CancellationToken token) =>
        RunRouteAsync(() => MoveTo(point, false), token);

    /// <summary>Goes to somewhere reachable within the radius of a point.</summary>
    public Task PathToAreaAsync(uint territory, Vector3 center, float radius, CancellationToken token, MovementOptions? options = null) =>
        RunRouteAsync(() => PathToArea(territory, center, radius, true, options), token);

    /// <summary>Goes to a spot with the best route it can find, not just by walking.</summary>
    public Task PathToAsync(uint territory, Vector3 position, CancellationToken token, MovementOptions? options = null) =>
        RunRouteAsync(() => PathTo(territory, position, options), token);

    /// <summary>Goes to another zone, and finishes once we're in it.</summary>
    public Task PathToTerritoryAsync(uint territory, CancellationToken token, MovementOptions? options = null) =>
        RunRouteAsync(() => PathToTerritory(territory, options), token);

    public void Stop()
    {
        try { StopIpc(); }
        catch (IpcNotReadyError) { }
    }

    // Finishes when the route does. Cancelling the token also stops the character.
    private async Task RunRouteAsync(Func<Task> start, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var wait = start().WaitAsync(token);
        // Has to come after WaitAsync. The other way around, cancelling ends the await first and Stop never runs.
        using var cancellation = token.Register(Stop);
        await wait;
    }
}
