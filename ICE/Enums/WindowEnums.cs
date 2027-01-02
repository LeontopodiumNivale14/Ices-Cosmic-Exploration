using System;
using System.Collections.Generic;
using System.Text;

namespace ICE.Enums
{
    public enum WindowSelection
    {
        MissionSetup, // Not a page anymore, but the selected tab is saved as a number so this needs to stay
        CosmicAgenda, // Same for this one, it's the Goals tab on My Missions now
        ExpeditionLogs,

        StopWhen, // Part of the settings now, same for travel and character settings
        GatheringProfiles,
        MissionPriority, // And this one, the orders are all on My Missions
        CharacterSettings,
        MiscSettings,
        TravelSettings,

        // These are all tabs on the Spending page now, opening one of them still gets you to the right tab
        CreditShopping,
        GambaShopping,
        DroneShopping,

        Plugin_Install, // Part of the Welcome page now
        Plugin_Logs,
        Plugin_Tips,

        MountShopping, // Same for this one

        // New ones go at the end, the selected tab is saved as a number
        AllMissions,
        MyMissions,
        Spending,
        Welcome,
    }

    /// <summary>In the same order as they show up on the page</summary>
    public enum SpendingTab { Cosmocredits, Gamble, Dronebits, MountTokens }
}
