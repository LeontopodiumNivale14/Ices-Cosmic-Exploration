using Dalamud.Interface.Utility.Raii;
using FFXIVClientStructs.FFXIV.Client.Game.Event;

namespace ICE.Ui.Debug_Tabs.Debug_Hud
{
    internal class Hud_Shop
    {
        public static unsafe void Draw()
        {
            var proxy = ShopEventHandler.AgentProxy.Instance();
            if (proxy == null || proxy->Handler == null || !AddonHelper.IsAddonActive("Shop"))
            {
                ImGui.Text("Waiting for \"Shop\" to be visible");
                return;
            }

            using var table = ImRaii.Table("Gil Shop", 5, ImGuiTableFlags.SizingFixedFit | ImGuiTableFlags.RowBg | ImGuiTableFlags.Borders);
            if (!table.Success)
                return;
            ImGui.TableSetupColumn("Slot");
            ImGui.TableSetupColumn("Item");
            ImGui.TableSetupColumn("Price");
            ImGui.TableSetupColumn("Own");
            ImGui.TableSetupColumn("Stack");
            ImGui.TableHeadersRow();

            var handler = proxy->Handler;
            for (int i = 0; i < handler->ItemsCount; i++)
            {
                ref var item = ref handler->Items[i];

                ImGui.TableNextRow();
                ImGui.TableNextColumn();
                ImGui.Text($"{i}");
                ImGui.TableNextColumn();
                ImGui.TextUnformatted($"{item.ItemName}");
                ImGui.TableNextColumn();
                ImGui.Text($"{item.PriceBuy}g");
                ImGui.TableNextColumn();
                ImGui.Text($"{item.NumOwned}");
                ImGui.TableNextColumn();
                ImGui.Text($"{item.StackSize}");
            }
        }
    }
}
