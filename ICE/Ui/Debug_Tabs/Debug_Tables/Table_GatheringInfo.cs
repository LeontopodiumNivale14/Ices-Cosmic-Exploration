using Dalamud.Interface;
using ICE.Utilities.Cosmic_Helper;
using ICE.Utilities.GatheringHelper;
using Lumina.Excel.Sheets;
using static Dalamud.Interface.Utility.Raii.ImRaii;

namespace ICE.Ui.Debug_Tabs.Debug_Tables
{
    internal class Table_GatheringInfo
    {
        private static string MissionSearchText = "";

        public static unsafe void Draw()
        {
            ImGui.SetNextItemWidth(250);
            ImGui.InputText("Search by Name", ref MissionSearchText, 100);

            ImGuiTableFlags tableFlags = ImGuiTableFlags.RowBg |
                            ImGuiTableFlags.Borders |
                            ImGuiTableFlags.SizingFixedFit |
                            ImGuiTableFlags.Resizable |           // Allow column resizing
                            ImGuiTableFlags.Reorderable |         // Allow column reordering
                            ImGuiTableFlags.Hideable;             // Allow hiding columns via right-click

            if (ImGui.BeginTable("Mission_GatheringInfo", 10, tableFlags))
            {
                ImGui.TableSetupColumn("Key");
                ImGui.TableSetupColumn("Mission Name");
                for (int i = 1; i < 4; i++)
                {
                    ImGui.TableSetupColumn($"Gather Item [{i}]");
                    ImGui.TableSetupColumn($"Amount [{i}]");
                }
                ImGui.TableSetupColumn("Mission Radius");
                ImGui.TableSetupColumn("Critical Location");
                ImGui.TableHeadersRow();

                foreach (var entry in CosmicInfo.Missions.Where(x => x.Value.Jobs.Intersect(CosmicHelper.GatheringJobList).Any()))
                {
                    if (!string.IsNullOrEmpty(MissionSearchText) && !entry.Value.Name.Replace(" ", "").Contains(MissionSearchText.Replace(" ", ""), StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }
                    ImGui.TableNextRow();

                    ImGui.TableSetColumnIndex(0);
                    ImGui.Text($"[{entry.Key}]");

                    ImGui.TableNextColumn();
                    ImGui.Text($"{entry.Value.Name}");

                    foreach (var item in entry.Value.GatherItems)
                    {
                        ImGui.TableNextColumn();
                        var itemName = Svc.Data.GetExcelSheet<Item>().GetRow(item.Key).Name;
                        ImGui.Text($"{itemName}");
                        if (ImGui.IsItemHovered())
                        {
                            ImGui.BeginTooltip();
                            ImGui.Text($"Id: {item.Key}");
                            ImGui.EndTooltip();
                        }

                        ImGui.TableNextColumn();
                        ImGui.Text($"{item.Value}");
                    }

                    ImGui.TableSetColumnIndex(8);
                    if (entry.Value.MapInfo.MarkerId != 0)
                    {
                        ImGui.PushFont(UiBuilder.IconFont);
                        ImGui.Text(FontAwesomeIcon.Flag.ToIconString());
                        ImGui.PopFont();
                        if (ImGui.IsItemClicked())
                        {
                            var missionInfo = entry.Value;
                            Utils.SetGatheringRing(missionInfo.MapInfo.TerritoryId, (int)missionInfo.MapInfo.MapPosition.X, (int)missionInfo.MapInfo.MapPosition.Y, missionInfo.MapInfo.Radius, missionInfo.Name);
                        }
                    }

                    ImGui.TableNextColumn();
                    if (GatheringUtil.CriticalSpots.TryGetValue(entry.Value.MapInfo.CriticalKey, out var criticalInfo))
                    {
                        IceGui.Icon(FontAwesomeIcon.FlagCheckered);
                        if (ImGui.IsItemHovered())
                        {
                            ImGui.BeginTooltip();
                            ImGui.Text($"World Cords: {criticalInfo.WorldCords.X:N2}, {criticalInfo.WorldCords.Y:N2}, {criticalInfo.WorldCords.Z:N2}");
                            ImGui.EndTooltip();
                        }
                        if (ImGui.IsItemClicked())
                        {
                            if (Movement.Installed)
                            {
                                if (Movement.IsReady())
                                {
                                    var missionInfo = entry.Value;
                                    IceLogging.DestinationLogs.Log(criticalInfo.WorldCords);
                                    P.TaskManager.Enqueue(() => Movement.Start(criticalInfo.WorldCords));
                                }
                                else
                                {
                                    Utils.VnavBuildInfo();
                                }
                            }
                        }
                    }
                }

                ImGui.EndTable();
            }
        }
    }
}
