using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using System.Collections.Generic;

namespace ICE.Ui.Debug_Tabs.Debug_Ui
{
    /// <summary>Buttons that just run one part of ICE, without having to start all of it</summary>
    internal class Ui_TestButtons
    {
        #region Tasks

        public static void DrawTasks()
        {
            ImGui.Text($"Running: {P.TaskManager.CurrentTask?.Name ?? P.NavTask.CurrentTask?.Name ?? "Nothing"}");
            ImGui.SameLine();
            if (ImGui.Button("Stop"))
                Ui_TaskManagerInfo.StopTasks();

            DebugWindow.Header("Mission");
            if (ImGui.Button("Test Crafting"))
                Task_Craft.Enqueue();
            ImGui.SameLine();
            if (ImGui.Button("Test Gather Targeting"))
                Task_Gather.Enqueue();
            ImGui.SameLine();
            if (ImGui.Button("Abandon Mission"))
                Task_AbandonMission.Enqueue();

            DebugWindow.Header("At the hub");
            if (ImGui.Button("Relic Turnin"))
                Task_RelicTurnin.Enqueue();
            ImGui.SameLine();
            if (ImGui.Button("Buy Items from shop"))
                Task_BuyCosmoItems.Enqueue();

            DebugWindow.Header("Repair");
            if (ImGui.Button("Path to repair NPC"))
                P.TaskManager.Enqueue(() => Task_NavmeshMove.Task_NavToNpc(NpcData.NpcType.Repair), "Pathing to repair NPC");
            ImGui.SameLine();
            if (ImGui.Button("Test Repair Function"))
                Task_Repair.Enqueue();

            DebugWindow.Header("You");
            if (ImGui.Button("Switch class to CRP"))
                GearsetHandler.TaskClassChange(Job.CRP);
            ImGui.SameLine();
            if (ImGui.Button("Switch class to MIN"))
                GearsetHandler.TaskClassChange(Job.MIN);
            ImGui.SameLine();
            if (ImGui.Button("Open crafting log (RecipeNote)"))
                AddonHelper.OpenRecipeNote();
        }

        #endregion

        #region Drones

        private const uint DroneItemId = 50414;

        public static void DrawDrones()
        {
            ImGui.Text($"Drone Ready: {DroneReady()}");

            if (ImGui.Button("Use Drone"))
                UseDrone();
            ImGui.SameLine();
            if (ImGui.Button("Test Drone Buy"))
                Task_ArtifactSearch.EnqueueBuy();
            ImGui.SameLine();
            if (ImGui.Button("Test Drone Pathing"))
                P.TaskManager.Enqueue(() => Task_ArtifactSearch.CheckBoxStatus());
        }

        // 0 = ready to use. Anything else is that it's on cooldown, you can't use it here, etc.
        private static unsafe bool DroneReady()
            => Player.Available
            && (ActionManager.Instance()->GetActionStatus(ActionType.Item, DroneItemId) == 0 || Task_ArtifactSearch.IsTreasureDetected());

        private static unsafe void UseDrone()
        {
            foreach (var invType in Bags)
            {
                var container = InventoryManager.Instance()->GetInventoryContainer(invType);
                if (container == null) continue;

                for (int i = 0; i < container->Size; i++)
                {
                    var item = container->GetInventorySlot(i);
                    if (item != null && item->ItemId == DroneItemId)
                    {
                        // Use the item from inventory
                        AgentInventoryContext.Instance()->UseItem(item->ItemId, invType, (uint)i, 0);
                        return;
                    }
                }
            }

            // If we get here, item wasn't found
            IceLogging.Warning($"Item {DroneItemId} not found in any inventory container");
        }

        #endregion

        #region Items

        private static readonly InventoryType[] Bags =
        [
            InventoryType.Inventory1,
            InventoryType.Inventory2,
            InventoryType.Inventory3,
            InventoryType.Inventory4,
        ];

        private static string cordialResult = string.Empty;

        public static void DrawItems()
        {
            DebugWindow.Header("Gathering food on you");
            var hasFood = false;
            foreach (var item in ConsumableInfo.GatherFood)
            {
                if (!PlayerHelper.GetItemCount(item.Id, out var count) || count <= 0)
                    continue;
                hasFood = true;
                ImGui.Text($"{item.Name} | {item.Id} | x{count}");
            }
            if (!hasFood)
                ImGui.TextDisabled("None");
            if (ImGui.Button("Use Gathering Food"))
                P.TaskManager.Enqueue(() => Task_Gather.UseFood());

            DebugWindow.Header("Cordials");
            ImGui.Text($"GP: {PlayerHelper.GetGp()} | Uses one at or below: {C.CordialMinGp}");
            if (ImGui.Button("Which cordial would it use?"))
                cordialResult = FindCordial();
            if (ImGui.IsItemHovered())
                ImGui.SetTooltip("Only checks, it doesn't use it");
            if (cordialResult != string.Empty)
            {
                ImGui.SameLine();
                ImGui.Text(cordialResult);
            }

            DebugWindow.Header("Bags");
            if (ImGui.Button("Move Item (bag 4, slot 1 -> slot 2)"))
                MoveItem();
        }

        private static readonly Dictionary<uint, string> Cordials = new()
        {
            [12669] = "Hi-Cordial",
            [1006141] = "HQ Regular Cordial",
            [6141] = "NQ Regular Cordial",
            [1016911] = "HQ Watered Cordial",
            [16911] = "NQ Watered Cordial",
        };

        private static unsafe string FindCordial()
        {
            if (PlayerHelper.CustomIsBusy)
                return "You're busy, so it wouldn't check right now";

            foreach (var (id, name) in C.inverseCordialPrio ? Cordials.Reverse() : Cordials)
            {
                bool hq = id >= 1_000_000;
                uint baseId = hq ? id - 1_000_000 : id;
                if (!PlayerHelper.GetItemCount(id, out var amount, hq, !hq) || amount <= 0)
                    continue;

                // Find the actual inventory slot
                foreach (var invType in Bags)
                {
                    var container = InventoryManager.Instance()->GetInventoryContainer(invType);
                    if (container == null) continue;

                    for (int i = 0; i < container->Size; i++)
                    {
                        var item = container->GetInventorySlot(i);
                        if (item != null && item->ItemId == baseId && (!hq || item->Flags.HasFlag(InventoryItem.ItemFlags.HighQuality)))
                            return $"{name} x{amount} ({invType}, slot {i + 1})";
                    }
                }
            }

            return "You don't have any";
        }

        private static unsafe void MoveItem()
        {
            InventoryManager.Instance()->MoveItemSlot(InventoryType.Inventory4, 0, InventoryType.Inventory4, 1, false);
        }

        #endregion
    }
}
