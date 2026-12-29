using ChillCore.Gui;
using Dalamud.Game.ClientState.Conditions;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using FFXIVClientStructs.FFXIV.Component.GUI;
using ICE.IPC;
using Lumina.Excel.Sheets;
using System.Collections.Generic;
using Action = System.Action;
using Callback = ChillCore.Automation.Callback;
using static ICE.ConfigFiles.Config.MissionSettings;

namespace ICE.Scheduler.Handlers
{
    /// <summary>
    /// Everything that Artisan does for us, but Craft Pivot doesn't: food/potions/manuals, and picking the recipe in the crafting log. <br></br>
    /// The solver + how many times to use a skill can't be sent over, so those stay on whatever Craft Pivot is set to
    /// </summary>
    internal static unsafe class CraftPivotHandler
    {
        private const string Tag = "[Craft Pivot]";
        private const string CraftingLog = "WKSRecipeNotebook";

        private const uint WellFed = 48;
        private const uint Medicated = 49;
        private const uint ManualBuff = 45;
        private static readonly uint[] SquadronBuffs = [1082, 1083, 1084, 1085];

        private const int StartTimeout = 60_000;
        private const int ConsumableTimeout = 20_000;
        private const int NoShowTimeout = 10_000;
        private const int IdleTime = 750; // There's a small gap where nothing is going on when it swaps between things

        private static long Now => Environment.TickCount64;

        #region Starting

        private static bool consumablesDone;
        private static long beganAt;
        private static long startedAt;
        private static long? startSequence;
        private static bool sawBusy;
        private static long idleSince;
        private static int noShows;

        /// <summary>Clears out what it remembers from the last run</summary>
        public static void Reset()
        {
            noShows = 0;
            autoAsked = false;
            sawBusy = false;
            lastEaten.Clear();
            leaveAlone.Clear();
            gaveUpOn.Clear();
        }

        /// <summary>Puts "start crafting" + "wait for it to be done" at the front of the queue</summary>
        /// <param name="onDone">In case there's something that needs to be done right after it finishes</param>
        public static void Insert(uint missionId, uint recipeId, int amount, bool isExpert, Action? onDone = null)
        {
            consumablesDone = false;
            beganAt = Now;
            P.TaskManager.InsertMulti(
                new(() => Start(missionId, recipeId, amount, isExpert), "Telling Craft Pivot to craft", Utils.TaskConfig),
                new(() => Wait(onDone), "Waiting for Craft Pivot", Utils.TaskConfig)
            );
        }

        private static bool? Start(uint missionId, uint recipeId, int amount, bool isExpert)
        {
            var delay = C.DelayCraft ? C.DelayCraftIncrease : 25;
            if (Now - beganAt < delay * 2)
                return false;

            var state = P.CraftPivot.GetState();
            if (Now - beganAt > StartTimeout)
            {
                StopRun(state == null
                    ? "Craft Pivot isn't answering. Make sure that it's installed and up to date, or swap back to Artisan."
                    : $"Couldn't get Craft Pivot to start crafting. It says: {state.Message ?? "nothing"}");
                return true;
            }

            if (state == null || IsBusy())
                return false;

            if (!consumablesDone)
            {
                consumablesDone = UseConsumables(CraftHandler.GetSettings(missionId, recipeId, isExpert));
                return false;
            }

            // It only goes by what's selected in the crafting log, so making sure that it sees the same thing we do
            if (!SelectRecipe(recipeId) || state.RecipeId != recipeId)
                return false;

            if (!IceThrottler.Throttle("Craft Pivot: Start", 1000))
                return false;

            startSequence = state.LastResult?.Sequence;
            if (!P.CraftPivot.StartCrafting(recipeId, Math.Clamp(amount, 1, 999)))
            {
                IceLogging.Debug($"It didn't take recipe {recipeId} x{amount}, trying again. Message: {state.Message}", Tag);
                return false;
            }

            IceLogging.Info($"Told Craft Pivot to craft recipe {recipeId} x{amount}", Tag);
            startedAt = Now;
            sawBusy = false;
            idleSince = 0;
            autoAsked = false;
            return true;
        }

        private static bool SelectRecipe(uint recipeId)
        {
            if (!AddonHelper.IsAddonActive(CraftingLog))
            {
                if (IceThrottler.Throttle("Craft Pivot: Open log", 1000))
                    AgentRecipeNote.Instance()->OpenRecipeByRecipeId(recipeId);
                return false;
            }

            if (SelectedRecipe() == recipeId)
                return true;

            if (!IceThrottler.Throttle("Craft Pivot: Select recipe", 500))
                return false;
            if (!GenericHelpers.TryGetAddonByName(CraftingLog, out AtkUnitBase* addon) || RecipeNote.Instance()->RecipeList == null)
                return false;

            // Same way that Artisan does it, just going down the list until it's on the right one
            var count = RecipeNote.Instance()->RecipeList->RecipeCount;
            for (var i = 0; i < count; i++)
            {
                Callback.Fire(addon, false, 0, i);
                if (SelectedRecipe() == recipeId)
                    break;
            }
            return false; // Giving Craft Pivot a moment to catch up
        }

        private static uint SelectedRecipe()
        {
            var list = RecipeNote.Instance()->RecipeList;
            if (list == null || list->Recipes == null)
                return 0;
            var selected = list->SelectedRecipe;
            return selected == null ? 0u : selected->RecipeId;
        }

        #endregion

        #region Waiting

        public static bool IsBusy()
        {
            // In between crafts you have both of these, so just having the first means that you're in the middle of one
            if (Svc.Condition[ConditionFlag.Crafting] && !Svc.Condition[ConditionFlag.PreparingToCraft])
                return true;

            return P.CraftPivot.GetState() is { } state
                && (state.Crafting == true || state.Transitioning == true || state.Waiting == true || state.Batch is { } batch && batch.Done < batch.Total);
        }

        /// <summary>For when you're already in the middle of a craft, and we weren't the one that started it</summary>
        public static bool? WaitForCurrent()
        {
            if (!IsBusy())
                return true;

            KeepGoing();
            return false;
        }

        private static bool? Wait(Action? onDone)
        {
            if (IsBusy())
            {
                sawBusy = true;
                idleSince = 0;
                KeepGoing();
                return false;
            }

            if (idleSince == 0)
                idleSince = Now;

            var finished = sawBusy || P.CraftPivot.GetState()?.LastResult?.Sequence is { } sequence && sequence != startSequence;
            if (finished)
            {
                if (Now - idleSince < IdleTime)
                    return false;
                noShows = 0;
                IceLogging.Info("Craft Pivot is done, continuing the process", Tag);
            }
            else
            {
                if (Now - startedAt < NoShowTimeout)
                    return false;

                // Said that it would, but then never did
                noShows++;
                IceLogging.Error($"Craft Pivot never started crafting ({noShows}/3). Message: {P.CraftPivot.GetState()?.Message}", Tag);
                if (noShows >= 3)
                {
                    StopRun($"Craft Pivot keeps saying that it'll craft, but never starts. It says: {P.CraftPivot.GetState()?.Message ?? "nothing"}");
                    return true;
                }
            }

            onDone?.Invoke();
            return true;
        }

        private static void KeepGoing()
        {
            StartAutoIfNeeded();
            CraftHandler.KeepMissionInfoOpen();
        }

        private static bool autoAsked;

        /// <summary>
        /// If they have Auto turned off in Craft Pivot, then it just sits there after starting the craft. <br></br>
        /// Only asks once per craft, that way you can still stop it yourself without us fighting you on it
        /// </summary>
        private static void StartAutoIfNeeded()
        {
            if (P.CraftPivot.GetState() is not { } state)
                return;

            if (state.Crafting != true)
            {
                autoAsked = false;
                return;
            }

            if (autoAsked || state.Batch?.UseAuto == true || state.Auto == true || state.Solving == true || state.Waiting == true || state.Transitioning == true)
                return;
            if (state is not { RecipeId: > 0, Step: > 0 } || !IceThrottler.Throttle("Craft Pivot: Start auto", 1000))
                return;

            autoAsked = P.CraftPivot.StartAuto(state.RecipeId.Value, state.Step.Value);
            IceLogging.Debug($"Auto was off, so asked for it on recipe {state.RecipeId} step {state.Step}: {autoAsked}", Tag);
        }

        private static void StopRun(string reason)
        {
            IceLogging.Error(reason, Tag);
            ChatPrinter.Red($"[ICE] {reason} Stopping here.");
            SchedulerMain.DisablePlugin();
            RunStatus.Stopped(reason);
        }

        #endregion

        #region Food, potions + manuals

        // Status -> item that we used last. If the buff ends up being something else, then it wasn't us that did it
        private static readonly Dictionary<uint, (uint ItemId, bool Hq)> lastEaten = [];
        private static readonly HashSet<uint> leaveAlone = [];
        private static readonly HashSet<uint> gaveUpOn = []; // Mission is timed, so not waiting on the same item every single craft
        private static long consumableStart;
        private static string consumableName = "";

        /// <summary>True once there's nothing left to use</summary>
        private static bool UseConsumables(ArtisanSettings settings)
        {
            if (NextConsumable(settings) is not { } next)
            {
                consumableName = "";
                return true;
            }

            if (consumableName != next.Name)
            {
                consumableName = next.Name;
                consumableStart = Now;
            }
            else if (Now - consumableStart > ConsumableTimeout)
            {
                IceLogging.Error($"Couldn't use {next.Name}, so going without it for this run", Tag);
                gaveUpOn.Add(next.ItemId);
                consumableName = "";
                return false;
            }

            if (Player.IsCasting || Player.IsAnimationLocked)
                return false;

            // Manuals can't be used while you're kneeling down to craft, food and potions are fine
            if (next.IsManual && Svc.Condition[ConditionFlag.PreparingToCraft])
            {
                if (GenericHelpers.TryGetAddonByName(CraftingLog, out AtkUnitBase* addon) && GenericHelpers.IsAddonReady(addon) && IceThrottler.Throttle("Craft Pivot: Close log", 1000))
                    Callback.Fire(addon, true, -1);
                return false;
            }

            var id = next.ItemId + (next.Hq ? 1_000_000u : 0u);
            var actions = ActionManager.Instance();
            if (actions->GetActionStatus(ActionType.Item, id) != 0 || !IceThrottler.Throttle("Craft Pivot: Use item", 2000))
                return false;

            IceLogging.Info($"Using {next.Name} (HQ: {next.Hq})", Tag);
            if (actions->UseAction(ActionType.Item, id, extraParam: 65535) && !next.IsManual)
                lastEaten[next.StatusId] = (next.ItemId, next.Hq);
            return false;
        }

        private sealed record Consumable(uint ItemId, bool Hq, uint StatusId, bool IsManual)
        {
            public string Name { get; } = Svc.Data.GetExcelSheet<Item>().GetRowOrDefault(ItemId)?.Name.ToString() ?? $"Item {ItemId}";
        }

        private static Consumable? NextConsumable(ArtisanSettings settings)
        {
            if (settings.SquadronManualId != 0 && !PlayerHelper.HasStatusId(SquadronBuffs) && Has(settings.SquadronManualId, false))
                return new(settings.SquadronManualId, false, 0, true);
            if (settings.ManualId != 0 && !PlayerHelper.HasStatusId(ManualBuff) && Has(settings.ManualId, false))
                return new(settings.ManualId, false, 0, true);
            if (NeedsBuff(settings.FoodId, settings.FoodHQ, WellFed) && Has(settings.FoodId, settings.FoodHQ))
                return new(settings.FoodId, settings.FoodHQ, WellFed, false);
            if (NeedsBuff(settings.PotionId, settings.PotionHQ, Medicated) && Has(settings.PotionId, settings.PotionHQ))
                return new(settings.PotionId, settings.PotionHQ, Medicated, false);
            return null;
        }

        private static bool Has(uint itemId, bool hq)
        {
            if (gaveUpOn.Contains(itemId))
                return false;
            if (InventoryManager.Instance()->GetInventoryItemCount(itemId, hq) > 0)
                return true;

            if (IceThrottler.Throttle($"Craft Pivot: Out of {itemId}", 60_000))
                IceLogging.Info($"Out of item {itemId} (HQ: {hq}), so crafting without it", Tag);
            return false;
        }

        private static bool NeedsBuff(uint itemId, bool hq, uint statusId)
        {
            if (itemId == 0 || leaveAlone.Contains(statusId))
                return false;

            var buff = Player.Object?.StatusList.FirstOrDefault(x => x.StatusId == statusId && x.RemainingTime > 10f);
            if (buff == null)
                return true;
            if (Matches(buff.Param, itemId, hq))
                return false;

            // Craft Pivot uses its own saved food too. If that's a different one, then the two of us would just be eating over each other every craft
            if (lastEaten.TryGetValue(statusId, out var last) && !Matches(buff.Param, last.ItemId, last.Hq))
            {
                leaveAlone.Add(statusId);
                var kind = statusId == WellFed ? "food" : "medicine";
                IceLogging.Info($"The {kind} buff isn't the one we used, so leaving it alone for this run", Tag);
                ChatPrinter.Orange($"[ICE] Something else changed your {kind}, most likely the {kind} that's set in Craft Pivot. Leaving it alone for this run so we don't waste any. Clear it in Craft Pivot to use the one from ICE.");
                return false;
            }

            return true;
        }

        private static bool Matches(ushort param, uint itemId, bool hq)
        {
            if (Svc.Data.GetExcelSheet<Item>().GetRowOrDefault(itemId) is not { } item)
                return true;

            var action = item.ItemAction.Value;
            return param == action.DataHQ[1] + 10000 || !hq && param == action.Data[1];
        }

        #endregion
    }
}
