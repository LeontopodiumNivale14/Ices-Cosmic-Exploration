using ChillCore.Gui.Settings;
using Dalamud.Game.Text;
using Dalamud.Interface.Utility.Raii;
using ICE.Utility_Ex;
using System.Collections.Generic;

namespace ICE.Ui.MainUi.Settings.Settings_Misc;

public static partial class SettingsUi
{
    private static SettingsPage DebugOptions() => new(Other, "Debug",
        new("Weather",
            SettingEntry.Custom("Weather forecast", () =>
            {
                if (ImGui.Button("Get current hub forecast"))
                    PrintHubForecast();

                ImGui.SameLine();
                using (ImRaii.Disabled(!PlayerHelper.IsInCosmicZone()))
                {
                    if (ImGui.Button("Refresh forecast"))
                        WeatherForecastHandler.GetForecast();
                }
            }, "", "hub", "echo", "chat")),
        new("Missions",
            Toggle("Only grab the mission", () => C.OnlyGrabMission_Debug, v => C.OnlyGrabMission_Debug = v),
            Toggle("Highlight visible missions", () => C.HighlightVisibleMissions, v => C.HighlightVisibleMissions = v, "", "table"),
            Toggle("Show gather debug info", () => C.ShowDebugGatherInfo, v => C.ShowDebugGatherInfo = v)));

    private static void PrintHubForecast()
    {
        var territoryId = PlayerHelper.IsInCosmicZone()
            ? Player.Territory.RowId
            : MoonRegistery.Sinus.TerritoryId;

        List<WeatherForecast> forecast = WeatherForecastHandler.GetTerritoryForecast((ushort)territoryId);
        if (forecast.Count == 0)
            return;

        var hubName = MoonRegistery.GetDisplayName(territoryId);
        Echo($"{hubName} Weather - {forecast[0].Name}");

        // i < forecast.Count: keep looping while i is still smaller than Count.
        // Starts at 1 because index 0 was the header line above.
        for (var i = 1; i < forecast.Count; i++)
        {
            var time = WeatherForecastHandler.FormatForecastTime(forecast[i].Time);
            Echo($"{forecast[i].Name} In {time}");
        }
    }

    private static void Echo(string message)
    {
        Svc.Chat.Print(new XivChatEntry
        {
            Message = message,
            Type = XivChatType.Echo,
        });
    }
}
