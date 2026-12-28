namespace ICE.Utilities;

internal class Throttles
{
    internal static bool GenericThrottle => IceFrameThrottler.Throttle("ICEGenericThrottle", 10);
    internal static bool OneSecondThrottle => IceThrottler.Throttle("TurnInThrottle", 1000);
}
