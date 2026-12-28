using ChillCore.Automation;
using FFXIVClientStructs.FFXIV.Component.GUI;

namespace ICE.Scheduler.Handlers
{
    internal class GenericHandlers
    {
        internal static bool? Throttle(string name, int ms)
        {
            return IceThrottler.Throttle(name, ms);
        }

        internal static bool? WaitFor(string name)
        {
            return IceThrottler.Check(name);
        }

        internal static unsafe bool? FireCallback(string AddonName, bool visibilty, params int[] callback_fires)
        {
            if (GenericHelpers.TryGetAddonByName<AtkUnitBase>(AddonName, out var addon) && GenericHelpers.IsAddonReady(addon))
            {
                ChillCore.Automation.Callback.Fire(addon, visibilty, callback_fires.Cast<object>().ToArray());
                return true;
            }
            return false;
        }
    }
}

