using ChillCore.IPC;
using SharpDX.Direct3D11;
using System.Collections.Generic;
using System.Threading.Tasks;

#nullable disable
namespace ICE.IPC;

public class NavmeshIPC
{
    public const string Name = "vnavmesh";
    public const string Repo = "https://puni.sh/api/repository/veyn";
    public NavmeshIPC() => IceIPC.Init(this, Name);
    public bool Installed => Utils.HasPlugin(Name);

    [IceIPC("Nav.%m")] public readonly Func<bool> IsReady;
    [IceIPC("Nav.%m")] public readonly Func<float> BuildProgress;
    [IceIPC("Nav.%m")] public readonly Func<bool> Reload;
    [IceIPC("Nav.%m")] public readonly Func<bool> Rebuild;
    [IceIPC("Nav.%m")] public readonly Func<Vector3, Vector3, bool, Task<List<Vector3>>> Pathfind;

    [IceIPC("SimpleMove.%m")] public readonly Func<Vector3, bool, bool> PathfindAndMoveTo;
    [IceIPC("SimpleMove.%m")] public readonly Func<bool> PathfindInProgress;

    [IceIPC("Path.%m")] public readonly Action<List<Vector3>, bool> MoveTo;
    [IceIPC("Path.%m")] public readonly Action Stop;
    [IceIPC("Path.%m")] public readonly Action<bool> SetAlignCamera;
    [IceIPC("Path.%m")] public readonly Func<bool> IsRunning;
    [IceIPC("Path.%m")] public readonly Action<float> SetTolerance;

    [IceIPC("Query.Mesh.%m")] public readonly Func<Vector3, float, float, Vector3?> NearestPoint;
    [IceIPC("Query.Mesh.%m")] public readonly Func<Vector3, bool, float, Vector3?> PointOnFloor;
    [IceIPC("Query.Mesh.%m")] public readonly Func<Vector3, float, float, Vector3?> NearestPointReachable;
}