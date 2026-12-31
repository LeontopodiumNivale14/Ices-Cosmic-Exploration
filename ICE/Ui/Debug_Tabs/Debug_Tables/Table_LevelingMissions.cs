using Dalamud.Interface.Utility.Raii;
using ICE.Utilities.Cosmic_Helper;
using ICE.Utility_Ex;
using System.Collections.Generic;
using System.Reflection;

namespace ICE.Ui.Debug_Tabs.Debug_Tables
{
    internal class Table_LevelingMissions
    {
        private static uint playerLevel = 90;

        public static void Draw()
        {
            // Turns every other mission off, so not something you want to hit by accident
            using (ImRaii.Disabled(!ImGui.IsKeyDown(ImGuiKey.LeftShift)))
            {
                if (ImGui.Button("Set all leveling missions"))
                {
                    foreach (var mission in C.MissionConfig)
                        mission.Value.Enabled = CosmicHelper.QuickLevelList.Contains(mission.Key);
                    C.SaveDebounced();
                }
            }
            if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
                ImGui.SetTooltip("Hold Shift. Enables all of the ones in here, and turns off every other mission");

            ImGui.SetNextItemWidth(200);
            ImGui.SliderUInt("Player Level", ref playerLevel, 10, 100);
            var tier = playerLevel >= 90 ? 90 : playerLevel >= 50 ? 50 : 10;
            var fitting = CosmicHelper.QuickLevelList.Where(x => CosmicInfo.Missions.TryGetValue(x, out var info) && info.Level == tier);
            ImGui.TextWrapped($"Missions for that level: {string.Join(", ", fitting)}");

            if (ImGui.BeginTable("Leveling Table", 13, ImGuiTableFlags.Borders | ImGuiTableFlags.RowBg | ImGuiTableFlags.SizingStretchSame))
            {
                ImGui.TableSetupColumn("Planet");
                ImGui.TableSetupColumn("Lv");
                for (int i = 1; i < 12; i++)
                {
                    ImGui.TableSetupColumn($"##icon_{i}", ImGuiTableColumnFlags.WidthStretch);
                }

                ImGui.TableNextRow(ImGuiTableRowFlags.Headers);

                // Column 0 — "Planet" with proper header styling
                ImGui.TableSetColumnIndex(0);
                ImGui.TableHeader("Planet");

                // Column 1 — "Lv"
                ImGui.TableNextColumn();
                ImGui.TableHeader("Lv");

                // Icon columns
                for (uint i = 8; i < 19; i++)
                {
                    ImGui.TableNextColumn();
                    ImGui.TableHeader("##icon_header_" + i);
                    ImGui.SameLine(0, 0);

                    float colWidth = ImGui.GetColumnWidth();
                    float cellHeight = ImGui.GetFrameHeight();
                    float imgSize = 20f;

                    ImGui.SetCursorPosX(ImGui.GetCursorPosX() + (colWidth - imgSize) * 0.5f);
                    ImGui.SetCursorPosY(ImGui.GetCursorPosY() + (cellHeight - imgSize) * 0.5f);

                    var image = CosmicHelper.ClassInfoDict[i];
                    ImGui.Image(image.JobIcon.GetWrapOrEmpty().Handle, new Vector2(imgSize));
                }

                List<uint> levels = new() { 10, 50, 90 };

                // One row block per hub — Auxesia included when QuickLevelList has entries for territory 1319
                foreach (var moon in MoonRegistery.All)
                {
                    var levelingMissions = CosmicHelper.QuickLevelList
                        .Where(x => CosmicInfo.Missions[x].MapInfo.TerritoryId == moon.TerritoryId)
                        .ToList();

                    DrawPlanetLevelRows(moon.IconResource, levelingMissions, levels);
                }

                ImGui.EndTable();
            }
        }

        private static void DrawPlanetLevelRows(string assetPath, List<uint> missionIds, List<uint> levels)
        {
            var texture = Svc.Texture.GetFromManifestResource(Assembly.GetExecutingAssembly(), assetPath).GetWrapOrEmpty();

            foreach (var lv in levels)
            {
                ImGui.TableNextRow();
                ImGui.TableSetColumnIndex(0);
                ImGui.Image(texture.Handle, new Vector2(24));

                ImGui.TableNextColumn();
                ImGui.Text($"{lv}");

                for (uint i = 8; i < 19; i++)
                {
                    var mission = missionIds
                        .Select(id => (id, CosmicInfo.Missions[id]))
                        .Where(x => x.Item2.Level == lv && x.Item2.Jobs.Contains(i))
                        .FirstOrDefault();

                    ImGui.TableNextColumn();
                    if (mission.id != 0)
                        ImGui.Text($"{mission.id}");
                    else
                        ImGui.TextDisabled("-");
                }
            }
        }
    }
}
