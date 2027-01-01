using Dalamud.Interface;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using ICE.Ui.MainUi.HelpFolder;
using ICE.Ui.MainUi.MissionPages;

namespace ICE.Ui.MainUi
{
    /// <summary>First tab of the main window, and the one that's open the first time you use ICE</summary>
    internal static class Welcome_Page
    {
        public static void Draw()
        {
            using (ImRaii.PushColor(ImGuiCol.Text, Theme_Colors.Accent))
                ImGui.TextWrapped("Welcome to Ice's Cosmic Exploration");

            var notReady = helpSelect_Required.NotReady;
            using (ImRaii.PushColor(ImGuiCol.Text, notReady == "" ? MissionUi.Green : MissionUi.Orange))
                ImGui.TextWrapped(notReady == "" ? "Everything you need is ready" : $"Still needs a plugin: {notReady}");

            Header("Plugins to use");
            helpSelect_Required.Draw();

            Header("What do you want to do?");
            DrawGoals();
        }

        private static void Header(string title)
        {
            ImGui.Dummy(new Vector2(0, 6) * ImGuiHelpers.GlobalScale);
            ImGui.TextUnformatted(title);
            ImGui.Separator();
        }

        private static void DrawGoals()
        {
            var columns = ImGui.GetContentRegionAvail().X < 620f * ImGuiHelpers.GlobalScale ? 2 : 4;
            using var table = ImRaii.Table("##WelcomeGoals", columns, ImGuiTableFlags.SizingStretchSame);
            if (!table)
                return;

            Goal(ModeSelect.RelicMode, WindowSelection.MyMissions, "Finish my relic tool", "ICE picks the missions with the tool XP that you need");
            Goal(ModeSelect.LevelMode, WindowSelection.MyMissions, "Level a class", "ICE picks the best missions for your level");
            Goal(ModeSelect.Standard, WindowSelection.AllMissions, "Pick missions myself", "Add the ones that you want to run");
            Goal(ModeSelect.AgendaMode, WindowSelection.CosmicAgenda, "Work through goals", "Tool levels, class levels, score or credits, in your order");
        }

        private static void Goal(ModeSelect mode, WindowSelection page, string name, string info)
        {
            ImGui.TableNextColumn();

            // The run goes by the mode, so it can't change in the middle of one
            var running = SchedulerMain.State != IceState.Idle;
            using (ImRaii.Disabled(running))
            {
                if (ImGui.Button(name, new Vector2(ImGui.GetContentRegionAvail().X, ImGui.GetFrameHeight() * 1.4f)))
                {
                    C.SelectedMode = mode;
                    GoalView.SetDirty(); // My Missions goes by the mode too, and this does both
                    P.mainWindow.OpenTab(page);
                }
            }
            if (running && ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
                ImGui.SetTooltip("Stop ICE first, this changes the mode");

            using (ImRaii.PushColor(ImGuiCol.Text, ImGui.GetColorU32(ImGuiCol.TextDisabled)))
                ImGui.TextWrapped(info);
        }
    }
}
