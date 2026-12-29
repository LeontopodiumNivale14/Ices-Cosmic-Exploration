using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using ICE.Utilities.Cosmic_Helper;
using Lumina.Excel.Sheets;
using System;
using System.Collections.Generic;
using System.Text;

namespace ICE.Ui.Debug_Tabs.Debug_Ui
{
    internal class Ui_Aethernet
    {
        private static unsafe void TeleportList()
        {
            var sheet = Svc.Data.GetExcelSheet<Aetheryte>()!;

            var teleportAgent = Telepo.Instance();
            if (teleportAgent != null)
            {
                foreach (var info in teleportAgent->TeleportList)
                {
                    var row = sheet.GetRow(info.AetheryteId);
                    var territory = row.Territory.Value.PlaceName.Value.Name.ToString() ?? "unknown";
                    var name = row.PlaceName.Value.Name.ToString() ?? "unknown";
                    IceLogging.Info($"ID: {info.AetheryteId}, Name: {name}, Territory: {territory}, IsAetheryte: {row.IsAetheryte}", "[Aethernet Debug]");
                }
            }

            var uiState = UIState.Instance();
            if (uiState != null)
            {
                var aethernetSheet = Svc.Data.GetExcelSheet<Aetheryte>()!;
                foreach (var row in aethernetSheet)
                {
                    if (row.IsAetheryte) continue; // skip main aetherytes
                    if (uiState->IsAetheryteUnlocked(row.RowId))
                    {
                        IceLogging.Info($"ID: {row.RowId}, Name: {row.PlaceName.Value.Name}, Territory: {row.Territory.Value.PlaceName.Value.Name}", "[Aethernet Debug]");
                    }
                }
            }
        }

        public static void Draw()
        {
            if (ImGui.Button("Get Active List"))
            {
                TeleportList();
            }
        }
    }
}
