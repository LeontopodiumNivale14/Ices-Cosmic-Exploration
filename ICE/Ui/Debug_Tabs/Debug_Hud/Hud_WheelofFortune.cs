
namespace ICE.Ui.Debug_Tabs.Debug_Hud
{
    internal class Hud_WheelofFortune
    {
        public static void Draw()
        {
            if (ImGui.Button($"Auto Gamba"))
            {
                Task_Gamba.Enqueue();
            }

            if (GenericHelpers.TryGetAddonMaster<AddonMaster.WKSLottery>("WKSLottery", out var lotto) && lotto.IsAddonReady)
            {
                ImGui.Text($"Lottery addon is visible!");

                if (ImGui.Button($"Left wheel select"))
                {
                    Task_Gamba.SelectWheelLeft(lotto);
                }
                ImGui.SameLine();

                if (ImGui.Button($"Right wheel select"))
                {
                    Task_Gamba.SelectWheelRight(lotto);
                }

                ImGui.SameLine();
                if (ImGui.Button($"Confirm"))
                {
                    lotto.ConfirmButton();
                }

                if (ImGui.Button($"Auto Gamba"))
                {
                    Task_Gamba.Enqueue();
                }

                ImGui.Text($"Items in left wheel");
                foreach (var l in lotto.LeftWheelItems)
                {
                    ImGui.Text($"Name: {l.itemName} | Id: {l.itemId} | Amount: {l.itemAmount}");
                }

                ImGui.Spacing();
                foreach (var m in lotto.RightWheelItems)
                {
                    ImGui.Text($"Name: {m.itemName} | Id: {m.itemId} | Amount: {m.itemAmount}");
                }
            }
            else
            {
                ImGui.Text("Waiting for \"WKSLottery\" to be visible");
            }
        }
    }
}
