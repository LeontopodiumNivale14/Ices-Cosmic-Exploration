#if DEBUG
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using ICE.Scheduler.Handlers.PictoStuff;
using ICE.Utility_Ex;
using Lumina.Excel.Sheets;
using System.Collections.Generic;
using System.Globalization;

namespace ICE.Ui.Debug_Tabs.Debug_Ui;

/// <summary>Every spot that a drone can show up at, and the ones that we've actually seen, on the map and in a list</summary>
internal static class Ui_DroneLocations
{
    private const uint SeenColor = 0xFF40C8FF;  // Gold
    private const uint FileColor = 0xFFFFC060;  // Blue
    private const uint HoverColor = 0xFFFFFFFF;
    private const uint NodeColor = 0xFFFF60C0;  // Purple
    private const uint PlayerColor = 0xFF50FF50; // Green

    private static uint planet;
    private static uint lastTerritory;
    private static bool showInWorld;
    private static bool showNodes;
    private static Vector3? hovered;
    // Only has the planets where you picked one yourself
    private static readonly Dictionary<uint, int> PickedMap = new();
    private static readonly Dictionary<uint, (List<DroneLocations.FileGroup> Groups, string Result)> GameFiles = new();
    private static DroneLocations.FileGroup? shownGroup;

    public static void Draw()
    {
        var planets = MoonRegistery.All.ToList();
        if (planets.Count == 0)
            return;

        // Follows you when you go to another planet, but you can still look at the other ones
        var territory = Player.Territory.RowId;
        if (territory != lastTerritory)
        {
            lastTerritory = territory;
            if (planets.Any(x => x.TerritoryId == territory))
                planet = territory;
        }
        if (planets.All(x => x.TerritoryId != planet))
            planet = planets[0].TerritoryId;

        foreach (var moon in planets)
        {
            if (ImGui.RadioButton($"{moon.DisplayName} ({DroneLocations.Get(moon.TerritoryId).Count})", planet == moon.TerritoryId))
                planet = moon.TerritoryId;
            ImGui.SameLine();
        }
        ImGui.NewLine();

        var spots = DroneLocations.Get(planet);
        DrawButtons(spots, planet == territory);

        var size = MathF.Min(ImGui.GetContentRegionAvail().X, 600f * ImGuiHelpers.GlobalScale);
        DrawMap(spots, size);
        hovered = null;
        if (ImGui.CollapsingHeader("All possible spots", ImGuiTreeNodeFlags.DefaultOpen))
            DrawPossible();
        if (ImGui.CollapsingHeader("Seen so far"))
            DrawTable(spots);
        if (ImGui.CollapsingHeader("Search the game files"))
            DrawFileGroups();

        if (!showInWorld || planet != territory)
            return;
        // Falls back to the ones we've seen, in case this planet doesn't have them in its files
        var possible = DroneLocations.GetPossible(planet);
        foreach (var spot in possible.Count > 0 ? possible.Select(x => x.Position) : spots.Select(x => x.Position()))
            PictoManager.DrawArrow(spot, 0x80FF0000, 0xFFFFFFFF);
    }

    private static void DrawButtons(IReadOnlyList<DroneLocations.Spot> spots, bool here)
    {
        var possible = DroneLocations.GetPossible(planet);
        if (possible.Count > 0)
        {
            ImGui.TextUnformatted($"Seen {possible.Count(x => DroneLocations.SeenAt(planet, x.Position) != null)} of {possible.Count} possible spots");
            var unknown = spots.Count(x => possible.All(y => DroneLocations.SeenAt(planet, y.Position) != x));
            if (unknown > 0)
                ImGui.TextColored(new Vector4(1f, 0.6f, 0.2f, 1f), $"{unknown} of the ones you've seen aren't in the game files, so there are more than these");
        }
        else
        {
            ImGui.TextUnformatted("This planet doesn't have them in its files, so it's only the ones you've seen");
        }

        using (ImRaii.Disabled(possible.Count == 0))
        {
            if (ImGui.Button("Copy all possible ones as C#"))
                Copy(possible.Select(x => x.Position));
        }
        ImGui.SameLine();
        if (ImGui.Button("Copy the seen ones as C#"))
            Copy(spots.Select(x => x.Position()));

        using (ImRaii.Disabled(!here))
            ImGui.Checkbox("Show them in the world", ref showInWorld);

        if (SchedulerMain.State == IceState.Idle && Task_Travel.Status == TravelStatus.Traveling)
        {
            ImGui.SameLine();
            if (ImGui.Button("Stop traveling"))
                StopTravel();
        }
    }

    private static void Copy(IEnumerable<Vector3> spots)
        => ImGui.SetClipboardText(string.Join("\n", spots.Select(x => string.Create(CultureInfo.InvariantCulture, $"new({x.X:0.00}f, {x.Y:0.00}f, {x.Z:0.00}f),"))));

    /// <summary>The planet's map changes as it gets built up, and the game has all of them</summary>
    private static unsafe Map DrawMapPicker(float width)
    {
        var maps = DroneLocations.GetMaps(planet);
        if (maps.Count == 0)
            return Svc.Data.GetExcelSheet<TerritoryType>().GetRow(planet).Map.Value;

        // The one that the game is using right now. If you're somewhere else, then it's the newest one
        var agent = AgentMap.Instance();
        var current = agent == null ? -1 : maps.FindIndex(x => x.RowId == agent->CurrentMapId);
        var normal = current >= 0 ? current : maps.Count - 1;
        var version = Math.Clamp(PickedMap.GetValueOrDefault(planet, normal), 0, maps.Count - 1) + 1;

        ImGui.SetNextItemWidth(width * 0.5f);
        if (ImGui.SliderInt("Map version", ref version, 1, maps.Count, $"%d / {maps.Count}", ImGuiSliderFlags.AlwaysClamp))
            PickedMap[planet] = version - 1;
        ImGui.SameLine();
        using (ImRaii.Disabled(!PickedMap.ContainsKey(planet)))
        {
            if (ImGui.Button(current >= 0 ? "Use the current one" : "Use the newest one"))
                PickedMap.Remove(planet);
        }

        return maps[version - 1];
    }

    private static void DrawMap(IReadOnlyList<DroneLocations.Spot> spots, float size)
    {
        var map = DrawMapPicker(size);
        var id = map.Id.ToString();
        var texture = Svc.Texture.GetFromGame($"ui/map/{id}/{id.Replace("/", "")}_m.tex").GetWrapOrDefault();
        var origin = ImGui.GetCursorScreenPos();
        // It's a button instead of an image, that way clicking on it doesn't drag the window around
        var clicked = ImGui.InvisibleButton("##Map", new Vector2(size));
        var mapHovered = ImGui.IsItemHovered();
        var draw = ImGui.GetWindowDrawList();
        if (texture != null)
            draw.AddImage(texture.Handle, origin, origin + new Vector2(size));

        var radius = 5f * ImGuiHelpers.GlobalScale;
        if (shownGroup != null && GameFiles.TryGetValue(planet, out var files) && files.Groups.Contains(shownGroup))
        {
            foreach (var spot in shownGroup.Spots)
                draw.AddCircle(OnMap(spot), radius + 3f * ImGuiHelpers.GlobalScale, FileColor, 0, 2f * ImGuiHelpers.GlobalScale);
        }

        if (showNodes)
        {
            foreach (var node in DroneLocations.GetNodes(planet))
                draw.AddCircleFilled(OnMap(node.Position), 2.5f * ImGuiHelpers.GlobalScale, NodeColor);
        }

        // Ring = possible, filled in = seen one there
        foreach (var spot in DroneLocations.GetPossible(planet))
        {
            var center = OnMap(spot.Position);
            if (spot.Position == hovered)
                draw.AddCircleFilled(center, radius * 1.5f, HoverColor);
            draw.AddCircle(center, radius, FileColor, 0, 2f * ImGuiHelpers.GlobalScale);
        }

        foreach (var spot in spots)
        {
            var center = OnMap(spot.Position());
            draw.AddCircleFilled(center, radius, spot.Position() == hovered ? HoverColor : SeenColor);
            draw.AddCircle(center, radius, 0xFF000000);
        }

        DrawPlayer();

        // The closest one to your mouse, with a bit of extra room so you don't have to be exactly on it
        if (mapHovered)
        {
            var mouse = ImGui.GetMousePos();
            var closest = DroneLocations.GetPossible(planet).Select(x => x.Position).Concat(spots.Select(x => x.Position()))
                .Where(x => Vector2.Distance(OnMap(x), mouse) <= radius * 1.8f)
                .OrderBy(x => Vector2.Distance(OnMap(x), mouse))
                .Cast<Vector3?>().FirstOrDefault();
            if (closest is { } spot)
            {
                draw.AddCircle(OnMap(spot), radius * 1.8f, HoverColor, 0, 2f * ImGuiHelpers.GlobalScale);
                ImGui.SetTooltip($"{Describe(spot)}\nClick for options");
                if (clicked)
                {
                    selected = spot;
                    ImGui.OpenPopup("##SpotMenu");
                }
            }
        }
        DrawSpotMenu();

        // Arrow that points where you're looking, and a line to where you're headed
        void DrawPlayer()
        {
            if (planet != Player.Territory.RowId || Player.Object is not { } player)
                return;

            var scale = ImGuiHelpers.GlobalScale;
            var center = OnMap(player.Position);
            if (goal is { } target && Task_Travel.Status == TravelStatus.Traveling)
                draw.AddLine(center, OnMap(target), PlayerColor, 1.5f * scale);

            var forward = new Vector2(MathF.Sin(player.Rotation), MathF.Cos(player.Rotation));
            var side = new Vector2(-forward.Y, forward.X);
            var tip = center + forward * 11f * scale;
            var left = center - forward * 7f * scale + side * 7f * scale;
            var right = center - forward * 7f * scale - side * 7f * scale;
            draw.AddTriangleFilled(tip, left, right, PlayerColor);
            draw.AddTriangle(tip, left, right, 0xFF000000, 1.5f * scale);
        }

        // The map texture is 2048 wide, with the middle of the zone in the middle of it
        Vector2 OnMap(Vector3 position)
            => origin + ((new Vector2(position.X + map.OffsetX, position.Z + map.OffsetY) * (map.SizeFactor / 100f)) + new Vector2(1024f)) * (size / 2048f);
    }

    private static string Describe(Vector3 spot)
    {
        var area = DroneLocations.GetPossible(planet).FirstOrDefault(x => x.Position == spot)?.Area ?? "Not in the game files";
        var seen = DroneLocations.SeenAt(planet, spot);
        return $"{area}\n{spot:N2}\n{(seen == null ? "Not seen yet" : $"Seen {seen.Seen}x")}";
    }

    #region Travel

    private static Vector3 selected;
    // Where we're headed, in case you pick another one while it's still on its way to the planet
    private static Vector3? goal;

    private static void DrawSpotMenu()
    {
        using var popup = ImRaii.Popup("##SpotMenu");
        if (!popup.Success)
            return;

        ImGui.TextUnformatted(Describe(selected));
        ImGui.Separator();

        var problem = TravelProblem();
        if (ImGui.MenuItem(Movement.CanChangeZones ? "Travel here with MTR" : "Travel here with vnavmesh", string.Empty, false, problem == null))
            Travel(selected);
        if (problem != null)
            ImGui.TextDisabled(problem);
        if (Task_Travel.Status == TravelStatus.Traveling && ImGui.MenuItem("Stop traveling"))
            StopTravel();
        if (ImGui.MenuItem("Copy as C#"))
            Copy([selected]);
    }

    /// <summary>Null = good to go</summary>
    private static string? TravelProblem()
        => SchedulerMain.State != IceState.Idle ? "ICE is running, stop that first"
        : !Movement.Installed ? "Needs MappingTheRealm or vnavmesh"
        : planet != Player.Territory.RowId && !Movement.CanChangeZones ? "It's on another planet, and only MappingTheRealm can go there"
        : null;

    private static void Travel(Vector3 spot)
    {
        goal = spot;
        if (planet == Player.Territory.RowId)
        {
            Task_Travel.To(spot, false, 3.5f);
            return;
        }

        Task_Travel.ResetFailedPlanets(); // You picked it yourself, so always give it a try
        Task_Travel.ToPlanet(planet);
        P.TaskManager.Enqueue(() =>
        {
            if (goal == spot && Task_Travel.Status == TravelStatus.Arrived)
                Task_Travel.To(spot, false, 3.5f);
            return true;
        }, "Drone location: on to the spot");
    }

    private static void StopTravel()
    {
        goal = null;
        Task_Travel.Stop();
    }

    private static void TravelButton(Vector3 spot)
    {
        var problem = TravelProblem();
        using (ImRaii.Disabled(problem != null))
        {
            if (ImGui.SmallButton("Travel"))
                Travel(spot);
        }
        if (problem != null && ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            ImGui.SetTooltip(problem);
    }

    #endregion

    private static void DrawPossible()
    {
        var possible = DroneLocations.GetPossible(planet);
        if (possible.Count == 0)
        {
            ImGui.TextDisabled("None in the game files. Once you've seen a few, use the search below to see if they're under another name");
            return;
        }

        using var table = ImRaii.Table("##PossibleSpots", 5, ImGuiTableFlags.Borders | ImGuiTableFlags.RowBg | ImGuiTableFlags.SizingFixedFit | ImGuiTableFlags.ScrollY,
            new Vector2(0, 300f * ImGuiHelpers.GlobalScale));
        if (!table.Success)
            return;

        ImGui.TableSetupColumn("#");
        ImGui.TableSetupColumn("Area");
        ImGui.TableSetupColumn("Position");
        ImGui.TableSetupColumn("Seen");
        ImGui.TableSetupColumn("##Buttons");
        ImGui.TableSetupScrollFreeze(0, 1);
        ImGui.TableHeadersRow();

        for (var i = 0; i < possible.Count; i++)
        {
            var spot = possible[i];
            using var id = ImRaii.PushId(i);
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            ImGui.TextUnformatted($"{i + 1}");
            ImGui.TableNextColumn();
            ImGui.TextUnformatted(spot.Area);
            ImGui.TableNextColumn();
            ImGui.Selectable($"{spot.Position:N2}");
            if (ImGui.IsItemHovered())
                hovered = spot.Position; // Lights up on the map
            ImGui.TableNextColumn();
            ImGui.TextUnformatted(DroneLocations.SeenAt(planet, spot.Position) is { } seen ? $"{seen.Seen}x" : "-");
            ImGui.TableNextColumn();
            TravelButton(spot.Position);
        }
    }

    private static void DrawFileGroups()
    {
        ImGui.TextWrapped("Shows what the layout files have at the spots that you already know. If most of a group is on them, then the rest of that group could be the ones you don't know yet");
        if (ImGui.Button("Search with the drones you've seen"))
        {
            var found = DroneLocations.SearchGameFiles(planet, out var result);
            GameFiles[planet] = (found, result);
            shownGroup = null;
        }
        ImGui.SameLine();
        if (ImGui.Button("Search with the gathering nodes"))
        {
            var found = DroneLocations.SearchNodes(planet, out var result);
            GameFiles[planet] = (found, result);
            shownGroup = null;
            showNodes = true;
        }
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("Uses all of the nodes that are saved in the gathering routes");
        ImGui.SameLine();
        ImGui.Checkbox("Nodes on the map", ref showNodes);

        if (!GameFiles.TryGetValue(planet, out var files))
            return;

        ImGui.TextUnformatted(files.Result);
        if (files.Groups.Count == 0)
            return;

        using var table = ImRaii.Table("##FileGroups", 7, ImGuiTableFlags.Borders | ImGuiTableFlags.RowBg | ImGuiTableFlags.SizingFixedFit | ImGuiTableFlags.ScrollY,
            new Vector2(0, 300f * ImGuiHelpers.GlobalScale));
        if (!table.Success)
            return;

        ImGui.TableSetupColumn("Type");
        ImGui.TableSetupColumn("Layer");
        ImGui.TableSetupColumn("File");
        ImGui.TableSetupColumn("On your spots");
        ImGui.TableSetupColumn("In the group");
        ImGui.TableSetupColumn("Of those, on a spot");
        ImGui.TableSetupColumn("##Buttons");
        ImGui.TableSetupScrollFreeze(0, 1);
        ImGui.TableHeadersRow();

        for (var i = 0; i < files.Groups.Count; i++)
        {
            var group = files.Groups[i];
            using var id = ImRaii.PushId(i);
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            ImGui.TextUnformatted(group.Type);
            ImGui.TableNextColumn();
            ImGui.TextUnformatted(group.Layer);
            ImGui.TableNextColumn();
            ImGui.TextUnformatted(group.File);
            ImGui.TableNextColumn();
            ImGui.TextUnformatted($"{group.Hits}");
            ImGui.TableNextColumn();
            ImGui.TextUnformatted($"{group.Spots.Count}");
            ImGui.TableNextColumn();
            ImGui.TextUnformatted($"{group.Used} ({group.Used * 100 / group.Spots.Count}%)");

            ImGui.TableNextColumn();
            var shown = shownGroup == group;
            if (ImGui.Checkbox("On the map", ref shown))
                shownGroup = shown ? group : null;
            ImGui.SameLine();
            if (ImGui.SmallButton("Copy"))
                Copy(group.Spots);
        }
    }

    private static void DrawTable(IReadOnlyList<DroneLocations.Spot> spots)
    {
        if (spots.Count == 0)
        {
            ImGui.TextDisabled("Haven't seen any drones here yet");
            return;
        }

        DroneLocations.Spot? remove = null;
        using (var table = ImRaii.Table("##DroneLocations", 6, ImGuiTableFlags.Borders | ImGuiTableFlags.RowBg | ImGuiTableFlags.SizingFixedFit))
        {
            if (!table.Success)
                return;

            ImGui.TableSetupColumn("#");
            ImGui.TableSetupColumn("Position");
            ImGui.TableSetupColumn("Seen");
            ImGui.TableSetupColumn("Last seen");
            ImGui.TableSetupColumn("From");
            ImGui.TableSetupColumn("##Buttons");
            ImGui.TableHeadersRow();

            for (var i = 0; i < spots.Count; i++)
            {
                var spot = spots[i];
                using var id = ImRaii.PushId(i);
                ImGui.TableNextRow();

                ImGui.TableNextColumn();
                ImGui.TextUnformatted($"{i + 1}");
                ImGui.TableNextColumn();
                ImGui.Selectable($"{spot.Position():N2}");
                if (ImGui.IsItemHovered())
                    hovered = spot.Position(); // Lights up on the map
                ImGui.TableNextColumn();
                ImGui.TextUnformatted($"{spot.Seen}");
                ImGui.TableNextColumn();
                ImGui.TextUnformatted($"{spot.LastSeen.ToLocalTime():g}");
                ImGui.TableNextColumn();
                ImGui.TextUnformatted(spot.Exact ? "Artifact" : "Map marker");
                if (ImGui.IsItemHovered() && !spot.Exact)
                    ImGui.SetTooltip("Only saw this one on the map so far. The position gets more exact once you've been close to it");

                ImGui.TableNextColumn();
                TravelButton(spot.Position());
                ImGui.SameLine();
                using (ImRaii.Disabled(!ImGui.GetIO().KeyCtrl))
                {
                    if (ImGui.SmallButton("Remove"))
                        remove = spot;
                }
                if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
                    ImGui.SetTooltip("Hold ctrl to click it");
            }
        }

        if (remove != null)
            DroneLocations.Remove(planet, remove);
    }
}
#endif
