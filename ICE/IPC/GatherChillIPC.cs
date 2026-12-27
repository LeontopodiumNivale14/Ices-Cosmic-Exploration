using ECommons.EzIpcManager;

namespace ICE.IPC;

#nullable disable
public class GatherChillIPC
{
    public const string Name = "GatherChill";

    public GatherChillIPC() => EzIPC.Init(this, Name, SafeWrapper.AnyException);
    public bool Installed => Utils.HasPlugin(Name);

    // Both take the name of the plugin doing the pausing. Gather & Chill keeps one entry per name,
    // so pausing twice is harmless and we can only ever lift our own pause.
    [EzIPC] public readonly Action<string> PausePassiveAssist;
    [EzIPC] public readonly Action<string> ResumePassiveAssist;
}
