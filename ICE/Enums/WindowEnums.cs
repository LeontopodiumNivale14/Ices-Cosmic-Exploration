using System;
using System.Collections.Generic;
using System.Text;

namespace ICE.Enums
{
    public enum WindowSelection
    {
        MissionSetup, // Not a page anymore, but the selected tab is saved as a number so this needs to stay
        CosmicAgenda,
        ExpeditionLogs,

        StopWhen,
        GatheringProfiles,
        MissionPriority,
        CharacterSettings,
        MiscSettings,
        TravelSettings,

        CreditShopping,
        GambaShopping,
        DroneShopping,

        Plugin_Install,
        Plugin_Logs,
        Plugin_Tips,

        MountShopping,

        // New ones go at the end, the selected tab is saved as a number
        AllMissions,
        MyMissions,
    }
}
