using ChillCore.Gui.Settings;

namespace ICE.Ui.MainUi.Settings.Settings_Misc;

public static partial class SettingsUi
{
    private static SettingsPage Delays() => new(Running, "Delays",
        new("Menus",
            Toggle("Delay the mission menu", () => C.DelayGrabMission, v => C.DelayGrabMission = v,
                "This is here for safety! Around 250 is safe, go higher if you're having animation locks. Or lower if you're feeling daredevil, I'm not your dad (will tell dad jokes though)",
                "safety", "grab", "ms"),
            Slider("How long", () => C.DelayIncrease, v => C.DelayIncrease = v, 0, 1000, "%d ms", "", "mission menu").Under(() => C.DelayGrabMission),
            Toggle("Delay the crafting menu", () => C.DelayCraft, v => C.DelayCraft = v,
                "Same thing, but before the turnin. Around 2500 is safe", "safety", "turnin", "animation lock", "ms"),
            Slider("How long", () => C.DelayCraftIncrease, v => C.DelayCraftIncrease = v, 500, 5000, "%d ms", "", "crafting menu").Under(() => C.DelayCraft),
            Slider("Delay after a relic turnin", () => C.DelayPostRelic, v => C.DelayPostRelic = v, 0, 5000, "%d ms", "", "safety", "post")),
        new("Out on the planet",
            Toggle("Delay before gathering", () => C.Delay_Gather, v => C.Delay_Gather = v, "", "safety"),
            Toggle("Delay before the red alert NPC", () => C.Delay_Aethernet, v => C.Delay_Aethernet = v,
                "Random. Before talking to them, and a little in between their menus", "aethernet", "travel")));
}
