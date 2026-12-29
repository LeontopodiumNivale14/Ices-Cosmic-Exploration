namespace ICE.Ui.DebugWindowTabs
{
    internal class Ipc_CraftPivot
    {
        public static void Draw()
        {
            ImGui.Text($"Picked in settings: {C.CraftingPlugin} | Using: {CraftHandler.InUse}");
            ImGui.Text($"Available: {P.CraftPivot.Available}");
            ImGui.Text($"Busy: {CraftPivotHandler.IsBusy()}");

            if (ImGui.Button("Stop"))
                P.CraftPivot.Stop();

            ImGui.Separator();
            ImGui.TextWrapped(P.CraftPivot.GetStateJson() ?? "No state");
        }
    }
}
