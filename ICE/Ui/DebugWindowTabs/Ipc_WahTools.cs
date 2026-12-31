namespace ICE.Ui.DebugWindowTabs
{
    internal class Ipc_WahTools
    {
        private static int score = 0;
        private static string result = string.Empty;

        public static void Draw()
        {
            ImGui.Text($"Picked in settings: {C.FishingPlugin?.ToString() ?? "Nothing yet"} | Using: {FishingHandler.InUse}");
            ImGui.Text($"Installed: {P.WahTools.Installed} | Enabled: {P.WahTools.Enabled} | Ready: {P.WahTools.Ready}");
            ImGui.Text($"Busy: {P.WahTools.IsBusy()} | Fishing for ICE: {WahToolsHandler.Active}");
            ImGui.TextWrapped($"Status: {P.WahTools.MissionStatus() ?? "Nothing answers"}");

            // Straight to WahTools, so ICE doesn't know about these
            DebugWindow.Header("Current mission");
            ImGui.SetNextItemWidth(150);
            ImGui.InputInt("Score (0 = gold)", ref score);
            if (ImGui.Button("Start"))
                result = $"Start: {P.WahTools.StartMission(Math.Max(0, score))}";
            ImGui.SameLine();
            if (ImGui.Button("Stop"))
                result = $"Stop: {P.WahTools.StopMission()}";
            if (result != string.Empty)
            {
                ImGui.SameLine();
                ImGui.Text(result);
            }
        }
    }
}
