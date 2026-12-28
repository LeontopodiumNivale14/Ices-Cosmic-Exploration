using Dalamud.Interface;
using ICE.Utilities.Cosmic_Helper;
using Lumina.Excel.Sheets;

namespace ICE.Ui.Debug_Tabs.Debug_Tables
{
    internal class Table_FishInfo
    {
        public static void Draw()
        {
            var fishMissions = CosmicInfo.Missions.Where(x => x.Value.Jobs.Contains(18))
                .OrderBy(x => x.Key)
                .ToDictionary();

            if (ImGui.BeginTable("Fishing Info", 6, ImGuiTableFlags.RowBg | ImGuiTableFlags.SizingFixedFit | ImGuiTableFlags.Borders))
            {
                ImGui.TableSetupColumn("MissionID");
                ImGui.TableSetupColumn("Mission Name");
                ImGui.TableSetupColumn("Attribute");
                ImGui.TableSetupColumn("Specific");
                ImGui.TableSetupColumn("Total Req");
                ImGui.TableSetupColumn("Variety Req", ImGuiTableColumnFlags.WidthStretch);

                ImGui.TableHeadersRow();

                foreach (var mission in fishMissions)
                {
                    ImGui.TableNextRow();
                    ImGui.TableSetColumnIndex(0);
                    ImGui.Text($"{mission.Key}");

                    ImGui.TableNextColumn();
                    ImGui.Text($"{mission.Value.Name}");

                    ImGui.TableNextColumn();
                    ImGui.Text($"{mission.Value.Attributes}");

                    ImGui.TableNextColumn();
                    if (mission.Value.GatherItems.Count > 0)
                    {
                        IceGui.Icon(FontAwesomeIcon.Fish);
                        if (ImGui.IsItemHovered())
                        {
                            ImGui.BeginTooltip();

                            if (ImGui.BeginTable("Fish Item Info", 3, ImGuiTableFlags.SizingFixedFit | ImGuiTableFlags.RowBg | ImGuiTableFlags.Borders))
                            {
                                foreach (var fishItem in mission.Value.GatherItems)
                                {
                                    ImGui.TableNextRow();
                                    ImGui.TableSetColumnIndex(0);
                                    if (Svc.Data.GetExcelSheet<Item>().TryGetRow(fishItem.Key, out var fishInfo))
                                    {
                                        ImGui.Text($"{fishInfo.Name.ToString()}");
                                    }

                                    ImGui.TableNextColumn();
                                    ImGui.Text($"{fishItem.Value}");

                                    ImGui.TableNextColumn();
                                    ImGui.Text($"{fishItem.Key}");
                                }

                                ImGui.EndTable();
                            };

                            ImGui.EndTooltip();
                        }
                    }
                    else
                    {
                        ImGui.Text("-");
                    }

                    ImGui.TableNextColumn();
                    ImGui.Text($"{mission.Value.FishInfo?.AmountRequired ?? 0}");

                    ImGui.TableNextColumn();
                    ImGui.Text($"{mission.Value.FishInfo?.VarietyAmount ?? 0}");
                }

                ImGui.EndTable();
            }
        }
    }
}
