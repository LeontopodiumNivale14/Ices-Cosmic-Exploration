using ChillCore.Gui.Settings;
using Dalamud.Interface.Utility.Raii;

namespace ICE.Ui.MainUi.Settings.Settings_Misc;

public static partial class SettingsUi
{
    private static SettingsPage StopWhen() => new(Running, StopWhenPage,
        new("This run",
            SettingEntry.Toggle("Stop after the current mission", () => Mission_Settings.StopAfterCurrent, v => Mission_Settings.StopAfterCurrent = v)),
        new("Credits and score",
            SettingEntry.ToggleWith("Cosmocredits", () => C.StopOnceHitCosmoCredits, v =>
                {
                    C.StopOnceHitCosmoCredits = v;
                    if (v)
                        C.BuyItems = false; // Those two would fight each other, turning on the shopping list does the same thing to this one
                    C.Save();
                },
                AmountSlider(() => C.CosmoCreditsCap, v => C.CosmoCreditsCap = v, 0, 30_000),
                "Turning this on turns off buying your cosmocredit list", "stop at", "cosmic credits"),
            SettingEntry.ToggleWith("Planet credits", () => C.StopOnceHitLunarCredits, v => { C.StopOnceHitLunarCredits = v; C.Save(); },
                AmountSlider(() => C.LunarCreditsCap, v => C.LunarCreditsCap = v, 0, 10_000), "", "stop at", "lunar", "planetary"),
            SettingEntry.ToggleWith("Cosmic score", () => C.StopOnceHitCosmicScore, v => { C.StopOnceHitCosmicScore = v; C.Save(); },
                () =>
                {
                    var score = C.CosmicScoreCap;
                    if (ImGui.InputInt("##amount", ref score, 10_000, 500_000))
                    {
                        C.CosmicScoreCap = Math.Max(score, 0);
                        C.SaveDebounced();
                    }
                }, "", "stop at")),
        new("Class and tool",
            SettingEntry.ToggleWith("Class level", () => C.StopWhenLevel, v => { C.StopWhenLevel = v; C.Save(); },
                AmountSlider(() => C.TargetLevel, v => C.TargetLevel = v, 10, 100), "", "stop at"),
            Toggle("Relic is complete", () => C.StopOnceRelicFinished, v => C.StopOnceRelicFinished = v, "", "stop at", "tool"),
            SettingEntry.ToggleWith("Relic level", () => C.StopAtRelicLv, v => { C.StopAtRelicLv = v; C.Save(); },
                AmountSlider(() => C.RelicLv, v => C.RelicLv = v, 1, 20), "", "stop at", "tool stage"),
            SettingEntry.ToggleWith("Mastery score", () => C.StopWhenMasteryComplete, v => { C.StopWhenMasteryComplete = v; C.Save(); },
                AmountSlider(() => C.MasteryCap, v => C.MasteryCap = v, 0, 500_000), "", "stop at", "complete")),
        new("Missions",
            Toggle("All standard missions are gold", () => C.StopOnceStandardMissionsGolded, v => C.StopOnceStandardMissionsGolded = v,
                "For your selected job on the planet you're on. Timed, weather, sequence and red alert missions don't count", "stop when", "golded")))
    {
        Top = () =>
        {
            using var wrap = ImRaii.TextWrapPos(0f);
            ImGui.TextDisabled("Cosmic Agenda stops by itself once your goals are done, so only \"Stop after the current mission\" counts for that mode.");
        },
    };

    private static Action AmountSlider(Func<int> get, Action<int> set, int min, int max) => () =>
    {
        var value = get();
        if (!ImGui.SliderInt("##amount", ref value, min, max))
            return;

        set(Math.Clamp(value, min, max));
        C.SaveDebounced();
    };
}
