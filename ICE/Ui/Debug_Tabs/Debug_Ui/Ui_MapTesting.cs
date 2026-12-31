using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using ICE.Utilities.Cosmic_Helper;
using ICE.Utility_Ex;
using ICE.Utility_Ex.Sheets;

namespace ICE.Ui.Debug_Tabs.Debug_Ui
{
    internal class Ui_MapTesting
    {
        private static int TableRow = 1;
        private static int posX = 0;
        private static int posY = 0;
        private static int posRadius = 0;

        public static unsafe void Draw()
        {
            DebugWindow.Header("From the marker sheet");
            ImGui.SetNextItemWidth(125);
            ImGui.InputInt("TableId", ref TableRow);

            var MapInfo = ExcelHelper.MarkerSheet;

            if (ImGui.Button($"Test Radius"))
            {
                var agent = AgentMap.Instance();

                if (!MapInfo.TryGetRow((uint)TableRow, out var marker))
                {
                    IceLogging.Warning($"There's no marker {TableRow} in the sheet");
                    return;
                }

                int _x = marker.X - 1024;
                int _y = marker.Y - 1024;
                int _radius = marker.Radius;
                IceLogging.Debug($"X: {_x} Y: {_y} Radius: {_radius}");

                // In cosmic zone use where you are; otherwise Sinus so debug tools still work out of hub.
                var territoryId = PlayerHelper.IsInCosmicZone()
                    ? Player.Territory.RowId
                    : MoonRegistery.Sinus.TerritoryId;
                Utils.SetGatheringRing(territoryId, _x, _y, _radius);
            }
            DebugWindow.Header("From coords");
            ImGui.SetNextItemWidth(125);
            ImGui.InputInt("Map X (Sheet)", ref posX);
            ImGui.SameLine();
            ImGui.SetNextItemWidth(125);
            ImGui.InputInt("Map Y (Sheet)", ref posY);
            ImGui.SameLine();
            ImGui.SetNextItemWidth(125);
            ImGui.InputInt("Map Radius", ref posRadius);
            // The sheet counts from the corner of the map, everything else from the middle
            if (ImGui.Button("Same, but X/Y are already from the middle"))
                Utils.SetGatheringRing(AgentMap.Instance()->CurrentTerritoryId, posX, posY, posRadius);
            if (ImGui.Button($"Test Map Marker from coords"))
            {
                var agent = AgentMap.Instance();
                int _x = posX - 1024;
                int _y = posY - 1024;
                IceLogging.Debug($"X: {_x} Y: {_y}");

                Utils.SetGatheringRing(agent->CurrentTerritoryId, _x, _y, posRadius);
            }
        }
    }
}
