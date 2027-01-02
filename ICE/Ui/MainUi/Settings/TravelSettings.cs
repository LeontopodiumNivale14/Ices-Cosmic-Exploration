using ChillCore.Gui.Settings;
using Dalamud.Interface;
using ICE.Ui.Debug_Tabs.Debug_Ui;
using ICE.Utilities.GatheringHelper;
using static ICE.ConfigFiles.Config;

namespace ICE.Ui.MainUi.Settings.Settings_Misc;

public static partial class SettingsUi
{
    private static SettingsPage GettingAround() => new(Travel, TravelPage,
        new("Moving",
            Toggle("Use Stellar Sprint", () => C.MoonSprint, v => C.MoonSprint = v, "", "auto"),
            Toggle("Use the aethernet", () => C.UseAethernet, v => C.UseAethernet = v,
                "Only works with MappingTheRealm, which picks the best way to get places by itself. vnavmesh always walks"),
            Toggle("Randomize where it stops", () => C.RandomizeWaypoints, v => C.RandomizeWaypoints = v,
                "Small random offset, that way you don't always follow the exact same path", "waypoint positions", "pathfinding"),
            Slider("How far off", () => C.RandomizeWaypointsRadius, v => C.RandomizeWaypointsRadius = v, 0.5f, 1.0f, "%.1f yalms", "", "randomize radius", "waypoint").Under(() => C.RandomizeWaypoints),
            Toggle("Show the spot that it picked", () => C.RandomizeWaypointsDebug, v => C.RandomizeWaypointsDebug = v, "", "randomize", "debug target").Under(() => C.RandomizeWaypoints)),
        new("Getting stuck",
            Toggle("Get itself unstuck", () => C.JumpIfStuck_V2 || C.RetargetIfStuck, v =>
                {
                    C.JumpIfStuck_V2 = v;
                    C.RetargetIfStuck = false;
                },
                "Only used with vnavmesh. MappingTheRealm gets itself unstuck", "jump", "retarget", "stuck detection"),
            SettingEntry.Custom("How", DrawUnstuckKind, "", "jump", "retarget", "unstuck").Under(() => C.JumpIfStuck_V2 || C.RetargetIfStuck),
            Slider("After being stuck for", () => C.StuckDelayMs, v => C.StuckDelayMs = v, 500, 3000, "%d ms", "", "delay").Under(() => C.JumpIfStuck_V2 || C.RetargetIfStuck)),
        new("Red alerts",
            Toggle("Travel with the red alert NPC", () => C.UseRedAlertNpc, v => C.UseRedAlertNpc = v, "Beta, might not work"),
            Toggle("Don't walk to red alerts", () => C.DisablePathfindingToRedAlert, v => C.DisablePathfindingToRedAlert = v, "", "disable pathfinding"),
            Toggle("Skip hub activities during one", () => C.DisableHub_Critical, v => C.DisableHub_Critical = v, "", "critical")));

    private static void DrawUnstuckKind()
    {
        if (ImGui.RadioButton("Jump", !C.RetargetIfStuck))
        {
            C.JumpIfStuck_V2 = true;
            C.RetargetIfStuck = false;
            C.Save();
        }
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("Tries to jump over whatever is in the way");

        ImGui.SameLine();
        if (ImGui.RadioButton("Find a new path", C.RetargetIfStuck))
        {
            C.RetargetIfStuck = true;
            C.JumpIfStuck_V2 = false;
            C.Save();
        }
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("Stops and makes a new path to the same place (also picks a new random spot if that's on)");
    }

    private static SettingsPage SavedSpots() => new(Travel, "Saved Spots",
        new("Crafting",
            Toggle("Go back to my own spot to craft", () => C.PersonalReturnSpot, v => C.PersonalReturnSpot = v, "You can set one for every planet", "personal return spot"),
            SettingEntry.Custom("Spot on this planet", DrawCraftingSpot, "", "location", "return").Under(() => C.PersonalReturnSpot)),
        new("Fishing",
            SettingEntry.Custom("Fishing spots", DrawFishingSpots, "", "personalized", "location", "fishing hole", "raycast")));

    private static void DrawCraftingSpot()
    {
        var territory = Player.Territory.RowId;
        var hasSpot = C.CrafterLocations.TryGetValue(territory, out var spot);
        if (ImGui.Button("Use where I'm standing"))
        {
            C.CrafterLocations[territory] = Player.Position;
            C.Save();
        }
        ImGui.SameLine();
        IceGui.Text(hasSpot ? $"({spot.X:N1}, {spot.Y:N1}, {spot.Z:N1})" : "Nothing set for this planet");
    }

    private static FishingDebug? _fishingDebug;

    private static void DrawFishingSpots()
    {
        _fishingDebug ??= new FishingDebug();

        ImGui.TextDisabled("Spots that you've saved get used instead of a random one that comes with the plugin.");

        var currentTerritory = Player.Territory.RowId;

        if (GatheringUtil.MoonFishingLocations.TryGetValue(currentTerritory, out var fishingHoles))
        {
            ImGui.Text($"Planet: {Player.Territory.Value.PlaceName.Value.Name}");
            ImGui.Checkbox("Show fishing spot raycast", ref _fishingDebug.ShowFishRay);
            if (Player.Object is { } player && _fishingDebug.ShowFishRay)
            {
                _fishingDebug.Draw();
            }

            ImGui.Separator();

            foreach (var hole in fishingHoles.Keys)
            {
                // Find existing entry for this zone + map coord, or creating a new one if one doesn't exist
                var entry = C.Personal_FishLocation.FirstOrDefault(f => f.ZoneId == currentTerritory && f.MapCoords == hole);

                if (entry == null)
                {
                    entry = new FishingLocations
                    {
                        ZoneId = currentTerritory,
                        X = hole.X,
                        Y = hole.Y,
                        WorldPosition = null
                    };
                    C.Personal_FishLocation.Add(entry);
                    C.SaveDebounced();
                }

                ImGui.PushID($"{hole}_Flag");

                if (IceGui.IconButtonWithText(FontAwesomeIcon.Flag, $"  X: {hole.X:N2} Y: {hole.Y:N2}"))
                {
                    var mission = CosmicInfo.Missions.Where(x => x.Value.MapInfo.MapPosition == hole).FirstOrDefault();
                    Utils.SetGatheringRing(mission.Value.MapInfo.TerritoryId, (int)hole.X, (int)hole.Y, mission.Value.MapInfo.Radius, $"{hole.X:N2} {hole.Y:N2}");
                }
                ImGui.SameLine();

                string currentPos = entry.WorldPosition == null ? "Add New" : $"Remove";

                if (ImGui.Button($"{currentPos}"))
                {
                    entry.WorldPosition = entry.WorldPosition == null ? Player.Position : null;
                    C.Save();
                }

                if (entry.WorldPosition != null)
                {
                    ImGui.SameLine();
                    ImGui.Text($"{entry.WorldPosition.Value:N2}");
                }

                ImGui.PopID();
            }
        }
        else
        {
            ImGui.Text($"Current planet has no stored fishing holes in the sheets. (Might need to be added?)");
        }
    }
}
