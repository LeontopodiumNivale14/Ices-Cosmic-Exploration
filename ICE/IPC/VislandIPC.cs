using ChillCore.IPC;

namespace ICE.IPC;

#nullable disable
public class VislandIPC
{
    public const string Name = "visland";
    public VislandIPC() => IceIPC.Init(this, Name, SafeWrapper.AnyException);
    public static bool Installed => Utils.HasPlugin(Name);

    [IceIPC] public Func<bool> IsRouteRunning; // Checks to see if visland is running
    [IceIPC] public Func<bool> IsRoutePaused; // Checks to see if route is paused
    [IceIPC] public Action<bool> SetRoutePaused; // Bool to set visland route paused/not
    [IceIPC] public Action StopRoute; // Run this to stop a route from continuing
    [IceIPC] public Action<string, bool> StartRoute; // string = base64 import | bool is if you only want to run it once
    [IceIPC] public Action<string[], bool> VIsMoveTo;
}
