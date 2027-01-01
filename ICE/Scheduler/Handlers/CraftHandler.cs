using ICE.Utilities.Cosmic_Helper;
using static ICE.ConfigFiles.Config.MissionSettings;

namespace ICE.Scheduler.Handlers
{
    /// <summary>The parts of crafting that don't care about which plugin is doing it</summary>
    internal static class CraftHandler
    {
        // What the current run is using, null when nothing is running
        private static CraftingPlugin? runningWith;

        /// <summary>
        /// Which one is actually being used. If the one that you picked isn't installed but the other one is, then it's that one, <br></br>
        /// and what you picked stays saved so it goes right back to it once it's installed again
        /// </summary>
        public static CraftingPlugin InUse => runningWith ?? Pick();
        public static bool UsingCraftPivot => InUse == CraftingPlugin.CraftPivot;

        private static CraftingPlugin Pick()
            => P.CraftPivot.Installed && (C.CraftingPlugin == CraftingPlugin.CraftPivot || !PluginList.Installed("Artisan")) ? CraftingPlugin.CraftPivot : CraftingPlugin.Artisan;

        /// <summary>It stays on the same one for the entire run, swapping in the middle of a craft would just break things</summary>
        public static void Tick()
        {
            if (SchedulerMain.State == IceState.Idle)
                runningWith = null;
            else
                runningWith ??= Pick();
        }

        public static bool IsBusy() => UsingCraftPivot ? CraftPivotHandler.IsBusy() : P.Artisan.IsBusy();

        /// <summary>The settings that a recipe should be using, so either its own or the global ones (+ the character's version of those). Always a copy</summary>
        public static ArtisanSettings GetSettings(uint missionId, uint recipeId, bool isExpert)
        {
            if (C.MissionConfig.TryGetValue(missionId, out var mission)
                && mission.CraftSettings.TryGetValue(recipeId, out var recipe)
                && !recipe.UseGlobal)
                return new()
                {
                    UseGlobal = false,
                    FoodId = recipe.FoodId,
                    FoodHQ = recipe.FoodHQ,
                    PotionId = recipe.PotionId,
                    PotionHQ = recipe.PotionHQ,
                    ManualId = recipe.ManualId,
                    SquadronManualId = recipe.SquadronManualId,
                    ArtisanSolverType = recipe.ArtisanSolverType,
                    MacroName = recipe.MacroName,
                    SkillUsageAmount = recipe.SkillUsageAmount,
                    MinStepsForMiracle = recipe.MinStepsForMiracle,
                    ExpertProfileId = recipe.ExpertProfileId,
                };

            var global = isExpert ? Char_Info.Artisan_GlobalExpert : Char_Info.Artisan_GlobalStandard;
            return new()
            {
                FoodId = global.FoodId,
                FoodHQ = global.FoodHQ,
                PotionId = global.PotionId,
                PotionHQ = global.PotionHQ,
                ManualId = global.ManualId,
                SquadronManualId = global.SquadronManual,
                ArtisanSolverType = global.SolverType,
                // Macro, skill usage, etc. aren't in the global ones, so they're just getting defaulted
            };
        }

        /// <summary>The score is on this window, so it needs to stay open while crafting</summary>
        public static void KeepMissionInfoOpen()
        {
            if (AddonHelper.IsAddonActive("WKSMissionInfomation"))
                return;

            if (GenericHelpers.TryGetAddonMaster<AddonMaster.WKSHud>("WKSHud", out var moonHud) && IceThrottler.Throttle("Opening mission scoring info"))
                moonHud.Mission();
        }
    }
}
