using ChillCore.IPC;

namespace ICE.IPC;

#nullable disable
public class GatherChillIPC
{
    public const string Name = "GatherChill";

    public GatherChillIPC() => IceIPC.Init(this, Name, SafeWrapper.AnyException);
    public bool Installed => Utils.HasPlugin(Name);

    // Both take the name of the plugin doing the pausing. Gather & Chill keeps one entry per name,
    // so pausing twice is harmless and we can only ever lift our own pause.
    [IceIPC] public readonly Action<string> PausePassiveAssist;
    [IceIPC] public readonly Action<string> ResumePassiveAssist;
}
