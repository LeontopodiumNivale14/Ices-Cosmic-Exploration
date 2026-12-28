using ChillCore.IPC;
using ChillCore.Reflection;
using System.Threading.Tasks;

namespace ICE.IPC
{
    public class AutoHookIPC
    {
        public const string Name = "AutoHook";
        public const string Repo = "https://github.com/PunishXIV/AutoHook";
        public AutoHookIPC() => IceIPC.Init(this, Name, SafeWrapper.AnyException);
        public bool Installed => Utils.HasPlugin(Name);
        public bool UpdatedPlugin()
        {
            // Really only need this for users, should probably add a way for dev plugin versions (ah) but :shrug:

            /*
            if (DalamudReflector.TryGetDalamudPlugin(Name, out var plogon, false, true))
            {
                if (plogon.GetType().Assembly.GetName().Version < new Version(6, 0, 0, 27))
                    return false;

                return true;
            }

            return false;
            */
            return true;
        }

        [IceIPC] private readonly Func<bool> GetPluginState = null!;
        [IceIPC] private Action<bool> SetPluginState = null!;

        [IceIPC] public Action<bool> SetAutoGigState;
        [IceIPC] public Action<string> SetPreset;
        [IceIPC] public Action<string> SetPresetAutogig;
        [IceIPC] public Action<string> CreateAndSelectAnonymousPreset;
        [IceIPC] public Action<string> CreateAndSelectAnonymousFolder;
        [IceIPC] public Action<string> ImportAndSelectPreset;
        [IceIPC] public Action DeleteSelectedPreset;
        [IceIPC] public Action DeleteAllAnonymousPresets;
        [IceIPC] public Func<uint, Task<bool>> SwapBaitById;

        public void Ah_State(bool state)
        {
            bool stateEnabled = GetPluginState();

            if (IceThrottler.Throttle("Applying autohook states"))
            {
                if (state)
                {
                    if (!stateEnabled)
                        SetPluginState(true);
                }

                if (!state)
                {
                    if (stateEnabled)
                        SetPluginState(false);
                }
            }
        }
    }
}
