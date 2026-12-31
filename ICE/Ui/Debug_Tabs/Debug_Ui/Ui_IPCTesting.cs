using ICE.Ui.DebugWindowTabs;
using ICE.Utilities.Cosmic_Helper;
using System.Collections.Generic;

namespace ICE.Ui.Debug_Tabs.Debug_Ui
{
    internal class Ui_IPCTesting
    {
        #region Artisan

        private const string ProgressSolver = "Progress Only Solver";
        private const string RaphaelSolver = "Raphael Recipe Solver";

        private static uint MMSAmount = 20;
        private static uint MMMaxUse = 1;
        private static bool tempMM = true;

        public static void DrawArtisan()
        {
            ImGui.Text($"Busy: {P.Artisan.IsBusy()} | Endurance: {P.Artisan.GetEnduranceStatus()}");
            ImGui.Text($"Until the next main craft: {IceThrottler.GetRemainingTime("[Main Item(s)] Starting Main Craft")}");
            if (ImGui.Button("Disable Endurance"))
                P.Artisan.SetEnduranceStatus(false);

            // Same recipe as on the Artisan tab
            DebugWindow.Header("One recipe");
            ImGui.SetNextItemWidth(150);
            ImGui.InputUInt("Recipe Id", ref Ipc_Artisan.RecipeId);
            if (ImGui.Button("Craft 1"))
                P.Artisan.CraftItem((ushort)Ipc_Artisan.RecipeId, 1);
            ImGui.SameLine();
            if (ImGui.Button("Use Progress Only"))
                P.Artisan.ChangeSolver(Ipc_Artisan.RecipeId, ProgressSolver, true);
            ImGui.SameLine();
            if (ImGui.Button("Use Raphael"))
                P.Artisan.ChangeSolver(Ipc_Artisan.RecipeId, RaphaelSolver, true);
            ImGui.SameLine();
            if (ImGui.Button("Back to normal##Recipe"))
                P.Artisan.SetTempSolverBackToNormal(Ipc_Artisan.RecipeId);

            DebugWindow.Header("Everything in the current mission");
            var recipes = MissionRecipes();
            if (recipes.Count == 0)
                ImGui.TextDisabled("You're not on a mission with crafts right now");
            else
                ImGui.TextDisabled($"Recipes: {string.Join(", ", recipes)}");
            if (ImGui.Button("Set current mission to Raphael"))
                recipes.ForEach(x => P.Artisan.ChangeSolver(x, RaphaelSolver, true));
            ImGui.SameLine();
            if (ImGui.Button("Set current mission to Progress"))
                recipes.ForEach(x => P.Artisan.ChangeSolver(x, ProgressSolver, true));
            ImGui.SameLine();
            if (ImGui.Button("Back to normal##Mission"))
                recipes.ForEach(x => P.Artisan.SetTempSolverBackToNormal(x));

            DebugWindow.Header("Material Miracle");
            ImGui.SetNextItemWidth(150);
            ImGui.DragUInt("MM Step Use", ref MMSAmount, 1, 0, 20);
            ImGui.SetNextItemWidth(150);
            ImGui.DragUInt("MM Recipe Usage", ref MMMaxUse, 1, 0, 3);
            ImGui.Checkbox("Set MM Temp", ref tempMM);
            if (ImGui.Button("Set Miracle Solver"))
            {
                P.Artisan.ChangeStandardMinimumStepsBeforeMiracle(MMSAmount, tempMM);
                P.Artisan.ChangeStandardMaxMaterialMiracleUses(MMMaxUse, tempMM);
            }
            ImGui.SameLine();
            if (ImGui.Button("Restore Temp MM"))
            {
                P.Artisan.SetTempStandardMinimumStepsBeforeMiracleBackToNormal();
                P.Artisan.SetTempStandardMaxMaterialMiracleUsesBackToNormal();
            }
        }

        private static List<uint> MissionRecipes()
        {
            if (!CosmicInfo.Missions.TryGetValue(CosmicHelper.CurrentLunarMission, out var mission))
                return [];
            return [.. mission.MainCrafts.Values.Concat(mission.PreCrafts.Values).Select(x => (uint)x.RecipeId)];
        }

        #endregion

        #region AutoHook

        private static string importString = string.Empty;
        private static string swapToPreset = string.Empty;
        private static uint baitId = 0;
        private static string baitResult = string.Empty;

        public static void DrawAutoHook()
        {
            if (ImGui.Button("Enable AutoHook"))
                P.AutoHook.Ah_State(true);
            ImGui.SameLine();
            if (ImGui.Button("Disable AutoHook"))
                P.AutoHook.Ah_State(false);

            DebugWindow.Header("Presets");
            ImGui.SetNextItemWidth(250);
            ImGui.InputText("Preset String", ref importString, 4096);
            if (ImGui.Button("Import"))
            {
                P.AutoHook.ImportAndSelectPreset(importString);
                importString = string.Empty;
            }
            ImGui.SameLine();
            if (ImGui.Button("Apply Temp"))
                P.AutoHook.CreateAndSelectAnonymousPreset(importString);

            ImGui.SetNextItemWidth(250);
            ImGui.InputText("Swap to preset", ref swapToPreset, 200);
            ImGui.SameLine();
            if (ImGui.Button("Swap"))
                P.AutoHook.SetPreset(swapToPreset);

            DebugWindow.Header("Bait");
            var current = CosmicHelper.CurrentBait();
            ImGui.Text($"Current bait: {(current == 0 ? "None" : current)}");
            ImGui.SetNextItemWidth(150);
            ImGui.InputUInt("Bait ID", ref baitId);
            if (ImGui.Button("Swap to bait"))
                SwapBait(baitId);
            if (baitResult != string.Empty)
            {
                ImGui.SameLine();
                ImGui.Text(baitResult);
            }
        }

        private static async void SwapBait(uint bait)
        {
            baitResult = "Swapping...";
            try
            {
                baitResult = await P.AutoHook.SwapBaitById(bait) ? $"Swapped to {bait}" : $"AutoHook said no to {bait}";
            }
            catch (Exception ex)
            {
                baitResult = ex.Message;
            }
        }

        #endregion

        #region ICE

        // These are all of the ones that ChangeSetting knows
        private static readonly string[] Settings = ["OnlyGrabMission", "StopAfterCurrent", "StopOnceHitCosmoCredits", "StopOnceHitLunarCredits", "XPRelicGrind"];
        private static int settingIndex = 0;
        private static bool settingState = false;
        private static string missionIds = "1, 3, 4, 7, 9, 11";

        public static void DrawIce()
        {
            ImGui.Text($"Is ICE Running? | {P.IceIpc.IsRunning()}");
            if (ImGui.Button("Change to gamba"))
                SchedulerMain.State = IceState.Gambling;

            DebugWindow.Header("OnlyMissions");
            ImGui.SetNextItemWidth(250);
            ImGui.InputText("Mission ids", ref missionIds, 500);
            if (ImGui.Button("Only Missions Via IPC"))
            {
                var ids = missionIds.Split(',', StringSplitOptions.TrimEntries).Select(x => uint.TryParse(x, out var id) ? id : 0).Where(x => x != 0);
                P.IceIpc.OnlyMissions(ids.ToHashSet());
            }
            if (ImGui.IsItemHovered())
                ImGui.SetTooltip("Careful, this turns off every other mission that you have enabled");

            DebugWindow.Header("ChangeSetting");
            ImGui.SetNextItemWidth(250);
            ImGui.Combo("Setting Name", ref settingIndex, Settings, Settings.Length);
            ImGui.Checkbox("Setting Bool", ref settingState);
            if (ImGui.Button("Toggle Setting"))
                P.IceIpc.ChangeSetting(Settings[settingIndex], settingState);
        }

        #endregion

        #region The rest

        private static string pandoraFeature = string.Empty;
        private static int pandoraTime = 1000;

        public static void DrawOthers()
        {
            DebugWindow.Header("Pandora");
            ImGui.SetNextItemWidth(250);
            ImGui.InputText("Pandora Feature", ref pandoraFeature, 200);
            ImGui.SetNextItemWidth(150);
            ImGui.InputInt("How long (ms)", ref pandoraTime);
            if (ImGui.Button("Pause Feature"))
                P.Pandora.PauseFeature(pandoraFeature, pandoraTime);

            DebugWindow.Header("Glamourer");
            if (ImGui.Button("Test Glamour"))
                P.GlamourIpc.SetClownHead();
            ImGui.SameLine();
            if (ImGui.Button("Test Hat"))
                P.GlamourIpc.SetHat();
            ImGui.SameLine();
            if (ImGui.Button("Test Visor"))
                P.GlamourIpc.SetVisor();
        }

        #endregion
    }
}
