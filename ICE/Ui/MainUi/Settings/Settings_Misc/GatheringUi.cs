using ChillCore.Gui.Settings;
using Dalamud.Interface.Utility.Raii;
using ICE.Utilities.GatheringHelper;

namespace ICE.Ui.MainUi.Settings.Settings_Misc;

public static partial class SettingsUi
{
    private static readonly string[] RankLabels = ["All Missions", "D and above", "C and above", "B and above", "A and above", "EX and above", "EX+ only"];

    private static SettingsPage Gathering() => new(Classes, "Gathering",
        new("Nodes",
            Toggle("Closest node first", () => C.ClosestNodeSelection, v => C.ClosestNodeSelection = v,
                "Instead of following the order of the route. Useful for timed EX+ missions where speed matters", "prioritize", "pathfinding"),
            Slider("How much of the fan to use", () => C.GatherFanSectionSize, v => C.GatherFanSectionSize = v, 0, 360, "%d",
                "Picks a random spot from this much of the fan, from its center. 360 = the whole fan", "gathering fan selection", "randomize"),
            Toggle("Don't walk between the nodes", () => C.Gather_NoNav, v => C.Gather_NoNav = v,
                "VERY testing beta. You do the walking during the mission, and it still does the skills + everything between missions. If you enable this and then ask \"Why it don't work\", you'll be banned by the shadow realm",
                "disable pathfinding"),
            SettingEntry.Button("GP buffs", "Open Gathering Profile", () => P.mainWindow.OpenTab(WindowSelection.GatheringProfiles), "Which buffs to use are part of the profiles", "yield", "tidings", "gift")),
        new("Cordials",
            Toggle("Use cordials", () => C.AutoCordial, v => C.AutoCordial = v,
                "Only while using ICE, and not in manual mode. Also pauses Pandora's cordials while you're on a planet", "auto", "gp"),
            Combo("For missions", () => C.CordialMinRank, v => C.CordialMinRank = v, RankLabels, "", "minimum rank").Under(() => C.AutoCordial),
            Slider("When you're below", () => C.CordialMinGp, v => C.CordialMinGp = v, 0, 1200, "%d GP", "At 0 it never uses one (because... you'll never have less than 0 GP)", "minimum").Under(() => C.AutoCordial),
            Toggle("Weakest ones first", () => C.inverseCordialPrio, v => C.inverseCordialPrio = v, "Watered -> Regular -> Hi", "inverse priority").Under(() => C.AutoCordial),
            Toggle("Don't go over your max GP", () => C.PreventOvercap, v => C.PreventOvercap = v, "", "prevent overcap").Under(() => C.AutoCordial)),
        new("Food",
            Toggle("Use food on gathering missions", () => C.UseGatheringFood, v => C.UseGatheringFood = v, "", "consumable"),
            ItemPicker("Which one", "No food selected", () => ConsumableInfo.GatherFood, () => C.GatheringFood, (id, _) => C.GatheringFood = id).Under(() => C.UseGatheringFood),
            Combo("For missions", () => C.FoodMinRank, v => C.FoodMinRank = v, RankLabels, "", "minimum rank").Under(() => C.UseGatheringFood)));

    private static SettingsPage Fishing() => new(Classes, FishingPage,
        // Nothing to pick from without it. Unless you picked it and then got rid of it, then you need to be able to go back
        new("Plugin",
            SettingEntry.Custom("Fish with", FishingPluginPicker, "", "autohook", "wahtools").ShownIf(() => P.WahTools.Installed || C.FishingPlugin == FishingPlugin.WahTools)),
        new("AutoHook presets",
            Toggle("Keep the built in ones up to date", () => C.AutoUpdateFishingPresets, v => C.AutoUpdateFishingPresets = v,
                "Checks GitHub for newer ones when the plugin loads, and every few hours after that. Presets that you set up yourself in AutoHook don't get touched", "fishing", "update"),
            SettingEntry.Custom("Update now", () =>
            {
                using (ImRaii.Disabled(FishingPresets.IsChecking))
                {
                    if (ImGui.Button("Update now"))
                        FishingPresets.CheckNow();
                }
                ImGui.SameLine();
                ImGui.TextDisabled(FishingPresets.IsChecking ? "Checking..." : FishingPresets.Status);
            }, "", "github"),
            SettingEntry.Custom("Reset fishing presets", () =>
            {
                using (ImRaii.Disabled(!ImGui.IsKeyDown(ImGuiKey.LeftShift)))
                {
                    if (ImGui.Button("Reset fishing presets"))
                        GatherSettings.ResetAllFisherProfiles();
                }
            }, "Puts every mission back on the built in preset. Hold Left Shift to allow it")));

    private static void FishingPluginPicker()
    {
        ImGui.AlignTextToFramePadding();
        ImGui.Text("Fish with");

        // Both of them would be fishing if you swap in the middle of it
        using (ImRaii.Disabled(SchedulerMain.State != IceState.Idle))
        {
            Option(FishingPlugin.AutoHook, "Uses the fishing preset that's set on each mission");
            Option(FishingPlugin.WahTools, "Knows all of the missions already, so there's no presets to set up.\nIt turns AutoHook off while it's fishing, and back on after");
        }

        void Option(FishingPlugin plugin, string tooltip)
        {
            ImGui.SameLine();
            if (ImGui.RadioButton(plugin.ToString(), FishingHandler.InUse == plugin))
            {
                C.FishingPlugin = plugin;
                C.Save();
            }
            if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
                ImGui.SetTooltip(SchedulerMain.State != IceState.Idle ? "Stop ICE first to swap this" : tooltip);
        }

        if (!FishingHandler.Available)
        {
            using var wrap = ImRaii.TextWrapPos(0f);
            ImGui.TextColored(new Vector4(1f, 0.6f, 0.2f, 1f), $"You're using {FishingHandler.PluginName}, and {FishingHandler.WhatsWrong}");
        }
    }
}
