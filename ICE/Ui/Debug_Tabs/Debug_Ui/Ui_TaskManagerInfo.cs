using Dalamud.Interface.Utility.Raii;
using ICE.Utilities.Cosmic_Helper;

namespace ICE.Ui.Debug_Tabs.Debug_Ui
{
    /// <summary>What ICE is doing right now. The buttons that start something are in Ui_TestButtons</summary>
    internal class Ui_TaskManagerInfo
    {
        public static void Draw()
        {
            var missionId = CosmicHelper.CurrentLunarMission;
            var mission = missionId == 0 ? "None"
                : CosmicInfo.Missions.TryGetValue(missionId, out var info) ? $"[{missionId}] {info.Name}"
                : $"[{missionId}]";

            using (var table = ImRaii.Table("Status", 2, ImGuiTableFlags.SizingFixedFit | ImGuiTableFlags.RowBg | ImGuiTableFlags.Borders))
            {
                if (table.Success)
                {
                    Row("State", $"{SchedulerMain.State}");
                    Row("Current task", P.TaskManager.CurrentTask?.Name ?? "-");
                    Row("Tasks waiting", $"{P.TaskManager.NumQueuedTasks}");
                    Row("Travel", $"{Task_Travel.Status}");
                    Row("Travel task", P.NavTask.CurrentTask?.Name ?? "-");
                    Row("Current mission", mission);
                    Row("Busy (our own check)", $"{PlayerHelper.CustomIsBusy}");
                }
            }

            if (ImGui.Button("Stop all tasks"))
                StopTasks();
            ImGui.SameLine();
            if (ImGui.Button("Set state to Idle"))
                SchedulerMain.State = IceState.Idle;
            ImGui.SameLine();
            if (ImGui.Button("Both"))
            {
                StopTasks();
                SchedulerMain.State = IceState.Idle;
            }

            if (P.TaskManager.Tasks.Count == 0)
                return;
            ImGui.Separator();
            ImGui.TextDisabled("Up next");
            foreach (var task in P.TaskManager.Tasks.ToList())
                ImGui.TextUnformatted(task.Name);
        }

        public static void StopTasks()
        {
            P.TaskManager.Tasks.Clear();
            P.TaskManager.Abort();
            Task_Travel.Stop();
        }

        private static void Row(string name, string value)
        {
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            ImGui.TextUnformatted(name);
            ImGui.TableNextColumn();
            ImGui.TextUnformatted(value);
        }
    }
}
