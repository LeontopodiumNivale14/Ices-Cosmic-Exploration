using Dalamud.Interface.Utility.Raii;
using ICE.Utilities.Cosmic_Helper;
using Lumina.Excel.Sheets;
using System.Collections.Generic;

namespace ICE.Ui.DebugWindowTabs
{
    /// <summary>What's in the WKSMissionReward sheet, without ICE changing any of it</summary>
    internal class Sheet_MissionRewards
    {
        private static string search = "1, 22, 566, 625";

        private static readonly string[] Columns =
        [
            "ID", "Mission", "CosmoCredits", "PlanetCredits", "Dronebits",
            "Item", "Item Count",
            "Tool [0]", "Tool [1]", "Tool [2]",
            "Type [0]", "Type [1]", "Type [2]",
            "Research [0]", "Research [1]", "Research [2]",
            "ExpModifier [0]", "ExpModifier [1]", "ExpModifier [2]",
            "Unknown19",
        ];

        public static void Draw()
        {
            ImGui.SetNextItemWidth(250);
            ImGui.InputTextWithHint("##RewardSearch", "Everything", ref search, 500);
            ImGui.SameLine();
            ImGui.TextDisabled("Ids with a comma between them, or a part of the name");

            var flags = ImGuiTableFlags.RowBg | ImGuiTableFlags.Borders | ImGuiTableFlags.Reorderable | ImGuiTableFlags.Hideable
                | ImGuiTableFlags.SizingFixedFit | ImGuiTableFlags.ScrollX | ImGuiTableFlags.ScrollY;
            using var table = ImRaii.Table("Mission Reward Sheet V2", Columns.Length, flags, ImGui.GetContentRegionAvail());
            if (!table.Success)
                return;
            ImGui.TableSetupScrollFreeze(2, 1);
            foreach (var column in Columns)
                ImGui.TableSetupColumn(column);
            ImGui.TableHeadersRow();

            var ids = search.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
                .Select(x => uint.TryParse(x, out var id) ? id : (uint?)null).ToList();
            var byId = ids.Count > 0 && ids.All(x => x != null);

            foreach (var row in Svc.Data.GetExcelSheet<WKSMissionReward>())
            {
                var name = CosmicInfo.Missions.TryGetValue(row.RowId, out var mission) ? mission.Name : string.Empty;
                if (byId ? !ids.Contains(row.RowId) : !name.Contains(search.Trim(), StringComparison.OrdinalIgnoreCase))
                    continue;

                ImGui.TableNextRow();
                Cell($"{row.RowId}");
                Cell(name);
                Cell($"{row.CosmoCredits}");
                Cell($"{row.PlanetCredits}");
                Cell($"{row.BaseDronebits}");
                Cell($"{row.Item.RowId}");
                Cell($"{row.ItemCount}");
                Three(row.Tool.Select(x => x.RowId));
                Three(row.TypeIndex);
                Three(row.ResearchReward);
                Three(row.ExpModifier);
                Cell($"{row.Unknown19}");
            }
        }

        // Always takes up 3 columns, even if the game ends up having less (or more) of them
        private static void Three<T>(IEnumerable<T> values)
        {
            var list = values.Take(3).ToList();
            for (var i = 0; i < 3; i++)
                Cell(i < list.Count ? $"{list[i]}" : "-");
        }

        private static void Cell(string text)
        {
            ImGui.TableNextColumn();
            ImGui.TextUnformatted(text);
        }
    }
}
