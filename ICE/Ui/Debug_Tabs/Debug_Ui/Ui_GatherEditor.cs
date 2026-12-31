using ChillCore.Gui;
using Dalamud.Game.ClientState.Objects.Enums;
using Dalamud.Interface;
using Dalamud.Interface.ImGuiFileDialog;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using ICE.Scheduler.Handlers.PictoStuff;
using ICE.Utilities.Cosmic_Helper;
using ICE.Utilities.GatheringHelper;
using ICE.Utilities.GatheringHelper.RouteLoader;
using ICE.Utility_Ex;
using System.Collections.Generic;

namespace ICE.Ui.Debug_Tabs.Debug_Ui;

/// <summary>
/// Editor for the gathering routes and their nodes, based on Gather &amp; Chill's. <br></br>
/// <see cref="Draw"/> is the full one in the debug window, <see cref="DrawSmall"/> is the little window for while you're running around
/// </summary>
internal static class Ui_GatherEditor
{
    private const uint Miner = 16;
    private const uint Botanist = 17;
    private const string DragId = "IceGatherEditorNode";

    /// <summary>How much closer another node has to be before "Follow me" switches to it, so it doesn't flicker between two</summary>
    private const float FollowMargin = 0.5f;
    /// <summary>Within this of a node we're standing at it, whether it's there right now or not</summary>
    private const float AtNode = 5f;

    private static readonly Vector4 WarningColor = new(1f, 0.8f, 0.3f, 1f);
    private static readonly Vector4 MissingColor = new(1f, 0.4f, 0.4f, 1f);
    private static readonly Vector4 GoodColor = new(0.5f, 1f, 0.5f, 1f);

    // By id, because loading the files again makes new routes and nodes
    private static uint selectedPlanet;
    private static uint selectedRoute;
    private static uint selectedNode;

    private static string search = string.Empty;
    private static bool onlyMissing;
    private static bool showOrder;
    private static bool followPlayer = true;
    private static bool onlySelectedRoute = true;

    private static string status = string.Empty;
    private static bool statusIsProblem;

    private static int fullEditorFrame = -10;
    private static int drawnFrame = -1;

    private static readonly FileDialogManager fileDialog = new();

    private static uint CurrentPlanet => Player.Available ? Player.Territory.RowId : 0;
    private static bool OnPlanet => selectedPlanet != 0 && selectedPlanet == CurrentPlanet;

    #region Full editor

    public static void Draw()
    {
        fullEditorFrame = ImGui.GetFrameCount();
        if (selectedPlanet == 0)
            SelectPlanet(MoonRegistery.IsKnownCosmicTerritory(CurrentPlanet) ? CurrentPlanet : MoonRegistery.All[0].TerritoryId);

        DrawPlanets();
        DrawSaving();
        ImGui.Separator();

        using (var table = ImRaii.Table("Gather Editor", 3, ImGuiTableFlags.BordersInnerV | ImGuiTableFlags.Resizable, ImGui.GetContentRegionAvail()))
        {
            if (table)
            {
                ImGui.TableSetupColumn("Routes", ImGuiTableColumnFlags.WidthFixed, 190 * ImGuiHelpers.GlobalScale);
                ImGui.TableSetupColumn("Route", ImGuiTableColumnFlags.WidthFixed, 280 * ImGuiHelpers.GlobalScale);
                ImGui.TableSetupColumn("Node", ImGuiTableColumnFlags.WidthStretch);

                ImGui.TableNextRow();
                ImGui.TableNextColumn();
                DrawRouteList();

                ImGui.TableNextColumn();
                using (var child = ImRaii.Child("RoutePanel", ImGui.GetContentRegionAvail()))
                {
                    if (child)
                        DrawRoute();
                }

                ImGui.TableNextColumn();
                using (var child = ImRaii.Child("NodePanel", ImGui.GetContentRegionAvail()))
                {
                    if (child)
                        DrawNode();
                }
            }
        }

        DrawInWorld();
        fileDialog.Draw();
    }

    private static void DrawPlanets()
    {
        foreach (var moon in MoonRegistery.All)
        {
            var label = moon.DisplayName + (RouteEdits.HasChanges(moon.TerritoryId) ? "*" : "");
            using (ImRaii.PushColor(ImGuiCol.Text, GoodColor, moon.TerritoryId == CurrentPlanet))
            {
                if (ImGui.RadioButton($"{label}###Planet{moon.TerritoryId}", selectedPlanet == moon.TerritoryId))
                    SelectPlanet(moon.TerritoryId);
            }
            if (ImGui.IsItemHovered())
                ImGui.SetTooltip($"{(moon.TerritoryId == CurrentPlanet ? "You're here\n" : "")}* = has changes that aren't saved yet");
            ImGui.SameLine();
        }

        if (ImGui.Button("Small window"))
            NodeEditorWindow.SwapToSmall();
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("Swaps this for a small window that follows you from node to node.\nYou can also open it with /ice nodes");
    }

    private static void DrawSaving()
    {
        DrawSaveButton();

        ImGui.SameLine();
        using (ImRaii.Disabled(RouteEdits.Changed.Count == 0 || FanCompare.IsRunning || !ImGui.IsKeyDown(ImGuiKey.LeftShift)))
        {
            if (ImGui.Button("Undo all changes"))
            {
                RouteEdits.Discard();
                SetStatus("Back to what's in the files");
            }
        }
        if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            ImGui.SetTooltip("Hold Shift. Loads the files again, that drops everything you haven't saved on all of the planets.");

        ImGui.SameLine();
        if (ImGui.Button("Save folder"))
        {
            fileDialog.OpenFolderDialog("Select the folder to save routes in", (success, path) =>
            {
                if (!success || string.IsNullOrEmpty(path))
                    return;

                C.CustomRoutePath = path;
                C.Save();
                SetStatus("Folder changed, files in it are loaded the next time the plugin starts");
            });
        }
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip(GatheringRouteLoader.GetBasePath());

        DrawStatus();
    }

    // Both editors have this one
    private static void DrawSaveButton()
    {
        bool changed = RouteEdits.HasChanges(selectedPlanet);
        using (ImRaii.PushColor(ImGuiCol.Text, WarningColor, changed))
        using (ImRaii.Disabled(!changed || FanCompare.IsRunning))
        {
            if (!ImGui.Button(changed ? "Save planet*###SavePlanet" : "Save planet###SavePlanet"))
                return;
        }

        try
        {
            RouteEdits.Save(selectedPlanet);
            SetStatus($"Saved at {DateTime.Now:HH:mm:ss}");
        }
        catch (Exception ex)
        {
            IceLogging.Error($"Couldn't save the routes of {selectedPlanet}: {ex}", "Gather Editor");
            SetStatus($"Couldn't save: {ex.Message}", true);
        }
    }

    private static void DrawStatus()
    {
        if (status.Length == 0)
            return;

        ImGui.SameLine();
        ImGui.TextColored(statusIsProblem ? MissingColor : GoodColor, status);
    }

    private static void SetStatus(string text, bool problem = false) => (status, statusIsProblem) = (text, problem);

    #endregion

    #region Selecting

    private static void SelectPlanet(uint territoryId)
    {
        if (selectedPlanet == territoryId)
            return;

        selectedPlanet = territoryId;
        selectedRoute = 0;
        selectedNode = 0;
    }

    private static void SelectRoute(uint routeId)
    {
        if (selectedRoute == routeId)
            return;

        selectedRoute = routeId;
        selectedNode = CurrentRoute()?.Nodes.FirstOrDefault()?.NodeId ?? 0;
    }

    private static GatheringRoute? CurrentRoute()
        => GatheringRouteLoader.GetRoute(selectedRoute) is { } route && route.TerritoryId == selectedPlanet ? route : null;

    // The routes first, a node that was just added isn't in the planet's list until it's saved
    private static NodeInfo? CurrentNode()
        => selectedNode == 0 ? null : CurrentRoute()?.Nodes.FirstOrDefault(x => x.NodeId == selectedNode) ?? NodesOnRoutes().FirstOrDefault(x => x.NodeId == selectedNode);

    private static IEnumerable<NodeInfo> NodesOnRoutes()
        => GatheringRouteLoader.LoadedRoutes.Values.Where(x => x.TerritoryId == selectedPlanet).SelectMany(x => x.Nodes);

    #endregion

    #region Route list

    private static void DrawRouteList()
    {
        ImGui.SetNextItemWidth(-1);
        ImGui.InputTextWithHint("##RouteSearch", "Route, node or mission", ref search, 64);
        ImGui.Checkbox("Only without nodes", ref onlyMissing);

        using var child = ImRaii.Child("RouteList", ImGui.GetContentRegionAvail());
        if (!child)
            return;

        var spots = GatheringUtil.GatherSpots
            .Where(x => x.Value.TerritoryId == selectedPlanet && (x.Value.JobId.Contains(Miner) || x.Value.JobId.Contains(Botanist)))
            .Where(x => !onlyMissing || !GatheringRouteLoader.HasNode(x.Key))
            .Where(x => MatchesSearch(x.Key, x.Value))
            .OrderBy(x => x.Key)
            .ToList();

        if (spots.Count == 0)
            ImGui.TextDisabled("No routes found");

        foreach (var job in new[] { Miner, Botanist })
        {
            var routes = spots.Where(x => JobOf(x.Key, x.Value) == job).ToList();
            if (routes.Count == 0)
                continue;

            if (!ImGui.CollapsingHeader($"{(job == Miner ? "Miner" : "Botanist")} ({routes.Count})###Job{job}", ImGuiTreeNodeFlags.DefaultOpen))
                continue;

            foreach (var (routeId, spot) in routes)
                DrawRouteRow(routeId, spot);
        }
    }

    private static void DrawRouteRow(uint routeId, GatheringUtil.MapInfo spot)
    {
        int nodes = GatheringRouteLoader.GetRoute(routeId)?.Nodes.Count ?? 0;
        var label = $"{routeId}{(RouteEdits.Changed.Contains(routeId) ? "*" : "")} | {(nodes == 0 ? "no nodes" : $"{nodes} nodes")}";
        using (ImRaii.PushColor(ImGuiCol.Text, MissingColor, nodes == 0))
        {
            if (ImGui.Selectable($"{label}###Route{routeId}", selectedRoute == routeId))
                SelectRoute(routeId);
        }
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip(string.Join("\n", spot.MissionIds.Select(id => $"[{id}] {MissionName(id)}")));
    }

    private static bool MatchesSearch(uint routeId, GatheringUtil.MapInfo spot)
    {
        var text = search.Trim();
        return text.Length == 0
            || routeId.ToString().Contains(text)
            || spot.MissionIds.Any(id => id.ToString() == text || MissionName(id).Contains(text, StringComparison.OrdinalIgnoreCase))
            || GatheringRouteLoader.GetRoute(routeId)?.Nodes.Any(x => x.NodeId.ToString() == text) == true;
    }

    private static uint JobOf(uint routeId, GatheringUtil.MapInfo spot)
        => GatheringRouteLoader.GetRoute(routeId)?.GatheringJobId ?? (spot.JobId.Contains(Botanist) ? Botanist : Miner);

    private static string MissionName(uint missionId) => CosmicInfo.Missions.TryGetValue(missionId, out var mission) ? mission.Name : "Unknown";

    #endregion

    #region Route

    private static void DrawRoute()
    {
        if (!GatheringUtil.GatherSpots.TryGetValue(selectedRoute, out var spot) || spot.TerritoryId != selectedPlanet)
        {
            ImGui.TextDisabled("Pick a route on the left");
            return;
        }

        ImGui.AlignTextToFramePadding();
        ImGui.Text($"Route {selectedRoute}");
        ImGui.SameLine();
        if (IceGui.IconButton(FontAwesomeIcon.Flag, "RouteFlag"))
            Utils.SetGatheringRing(spot.TerritoryId, spot.X, spot.Y, spot.Radius, $"Route {selectedRoute}");
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip($"Shows it on the map\nX: {spot.X} Y: {spot.Y} Radius: {spot.Radius}");
        ImGui.SameLine();
        using (ImRaii.Disabled(!P.Navmesh.Installed))
        {
            if (IceGui.IconButton(FontAwesomeIcon.Running, "RouteWalk"))
                Svc.Commands.ProcessCommand("/vnav moveflag");
        }
        if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            ImGui.SetTooltip("Walks to your map flag with vnavmesh, so press the flag button first");

        foreach (var id in spot.MissionIds)
            DrawMission(id);
        ImGui.Separator();

        if (CurrentRoute() is not { } route)
        {
            ImGui.TextWrapped("This route doesn't have a file yet.");
            if (ImGui.Button("Create missing files"))
            {
                try
                {
                    SetStatus($"Created {GatheringRouteLoader.CreateMissingStubs().Count} files");
                }
                catch (Exception ex)
                {
                    IceLogging.Error($"Couldn't create the route files: {ex}", "Gather Editor");
                    SetStatus($"Couldn't create them: {ex.Message}", true);
                }
            }
            return;
        }

        DrawRouteNodes(route);
        ImGui.Separator();
        DrawAddNodes(route);
    }

    private static void DrawMission(uint missionId)
    {
        if (!CosmicInfo.Missions.TryGetValue(missionId, out var mission))
            return;

        var size = new Vector2(ImGui.GetTextLineHeight());
        foreach (var job in mission.Jobs)
        {
            if (!CosmicHelper.ClassInfoDict.TryGetValue(job, out var info))
                continue;

            ImGui.Image(info.JobIcon.GetWrapOrEmpty().Handle, size);
            ImGui.SameLine();
        }
        ImGui.TextWrapped($"[{missionId}] {mission.Name}");
    }

    private static void DrawRouteNodes(GatheringRoute route)
    {
        ImGui.Text($"Nodes ({route.Nodes.Count})");
        ImGui.SameLine();
        ImGui.TextDisabled("drag to reorder");
        ImGui.SameLine();
        ImGui.Checkbox("Show order", ref showOrder);
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("Draws lines between the nodes in game, in the order they get visited");

        (int From, int To)? move = null;
        int remove = -1;
        for (int i = 0; i < route.Nodes.Count; i++)
        {
            var node = route.Nodes[i];
            using var id = ImRaii.PushId((int)node.NodeId);

            if (IceGui.IconButton(FontAwesomeIcon.Trash, "Remove"))
                remove = i;
            if (ImGui.IsItemHovered())
                ImGui.SetTooltip("Takes it off this route. It's not saved until you press Save planet.");

            ImGui.SameLine();
            ImGui.AlignTextToFramePadding();
            var distance = OnPlanet ? $" | {Player.DistanceTo(node.Position):N0}y" : "";
            if (ImGui.Selectable($"{i + 1}. {node.NodeId}{distance}###Node", selectedNode == node.NodeId))
                selectedNode = node.NodeId;

            if (ImGui.BeginDragDropSource())
            {
                ImGuiDragDrop.SetDragDropPayload(DragId, $"{i}");
                ImGui.Text($"{node.NodeId}");
                ImGui.EndDragDropSource();
            }
            if (ImGui.BeginDragDropTarget())
            {
                if (ImGuiDragDrop.AcceptDragDropPayload(DragId, out var payload) && int.TryParse(payload, out var from))
                    move = (from, i);
                ImGui.EndDragDropTarget();
            }
        }

        if (remove >= 0)
        {
            route.Nodes.RemoveAt(remove);
        }
        else if (move is { } change && change.From != change.To && change.From >= 0 && change.From < route.Nodes.Count)
        {
            var node = route.Nodes[change.From];
            route.Nodes.RemoveAt(change.From);
            route.Nodes.Insert(change.To, node);
        }
    }

    private static void DrawAddNodes(GatheringRoute route)
    {
        ImGui.Text("Add nodes");
        if (!OnPlanet)
        {
            ImGui.TextDisabled("You need to be on this planet");
            return;
        }

        // Only what's not on a route yet, every node belongs to just the one
        var known = GatheringRouteLoader.LoadedRoutes.Values.SelectMany(x => x.Nodes).Select(x => x.NodeId).ToHashSet();
        var nearby = Svc.Objects
            .Where(x => x.ObjectKind == ObjectKind.GatheringPoint && !known.Contains(x.BaseId))
            .OrderBy(x => Player.DistanceTo(x.Position))
            .DistinctBy(x => x.BaseId)
            .Select(x => (Id: x.BaseId, x.Position))
            .ToList();

        if (nearby.Count == 0)
        {
            ImGui.TextDisabled("Every node around you is on a route already");
            return;
        }

        if (ImGui.Button($"Add all {nearby.Count}"))
        {
            foreach (var (id, position) in nearby)
                AddNode(route, id, position);
        }
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("Closest one first. They all get a generated fan.");

        var target = Svc.Targets.Target?.BaseId;
        foreach (var (id, position) in nearby)
        {
            if (ImGui.Button($"{id} | {Player.DistanceTo(position):N1}y{(id == target ? " (target)" : "")}###Add{id}"))
                AddNode(route, id, position);
        }
    }

    private static void AddNode(GatheringRoute route, uint nodeId, Vector3 position)
    {
        // Still in the planet's file when it got taken off a route before, then it already has a fan
        if (GatheringRouteLoader.LoadedNodes.TryGetValue(route.TerritoryId, out var planet)
            && planet.Nodes.FirstOrDefault(x => x.NodeId == nodeId && x.Locations.Count > 0) is { } existing)
        {
            route.Nodes.Add(existing);
        }
        else
        {
            var node = new NodeInfo { NodeId = nodeId, Locations = [new() { Position = position }] };
            route.Nodes.Add(node);
            FanCompare.Generate(node, use: true);
        }
        selectedNode = nodeId;
    }

    #endregion

    #region Node

    private static void DrawNode()
    {
        if (CurrentNode() is not { } node)
        {
            ImGui.TextDisabled("Pick a node to edit it");
            return;
        }

        ImGui.Text($"Node {node.NodeId}");
        ImGui.SameLine();
        ImGui.TextDisabled(OnPlanet ? $"{Player.DistanceTo(node.Position):N1}y away" : "on another planet");
        ImGui.TextDisabled($"X: {node.Position.X:N2}  Y: {node.Position.Y:N2}  Z: {node.Position.Z:N2}");

        DrawMoveButtons(node);
        ImGui.Separator();
        FanCompare.Draw(node, OnPlanet);
        ImGui.Separator();
        DrawFanNumbers(node);

        if (ImGui.CollapsingHeader("Generator settings"))
            FanCompare.DrawOptions();
        if (ImGui.CollapsingHeader("Colors in game"))
            DrawColors();
    }

    private static void DrawMoveButtons(NodeInfo node)
    {
        string? problem = SchedulerMain.State != IceState.Idle ? "ICE is running, stop that first"
            : !OnPlanet ? "You need to be on this planet"
            : !Movement.Installed ? "Needs MappingTheRealm or vnavmesh"
            : null;

        if (MoveButton("Walk to it", "Walks to a random spot in the fan", problem))
        {
            StopMoving();
            var spot = GatherFan.RandomPosition(node);
            P.TaskManager.Enqueue(() => Movement.Start(spot));
        }
        ImGui.SameLine();
        if (MoveButton("Like a mission", "Goes there the same way ICE does while gathering, but stays on the mount", problem))
        {
            StopMoving();
            P.TaskManager.Enqueue(() => Task_NavmeshMove.Task_GatherMove(node, stayMounted: true));
        }
        ImGui.SameLine();
        if (MoveButton("Quickest way", "Travels to a random spot in the fan, with the aethernet and such when that's quicker", problem))
        {
            StopMoving();
            Task_Travel.To(GatherFan.RandomPosition(node));
        }
        ImGui.SameLine();
        if (MoveButton("Stop", "Stops moving", SchedulerMain.State != IceState.Idle ? problem : null))
            StopMoving();
    }

    private static bool MoveButton(string label, string tooltip, string? problem)
    {
        bool pressed;
        using (ImRaii.Disabled(problem != null))
            pressed = ImGui.Button(label);
        if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            ImGui.SetTooltip(problem ?? tooltip);
        return pressed;
    }

    private static void StopMoving()
    {
        P.TaskManager.Abort();
        Task_Travel.Stop();
        Task_NavmeshMove.ResetGatherMove();
    }

    private static void DrawFanNumbers(NodeInfo node)
    {
        var fan = node.Fan;
        using var id = ImRaii.PushId("Fan");

        fan.Fan_StartAngle = Drag("Start", fan.Fan_StartAngle, 1f, 0, 360, "%.0f");
        ImGui.SameLine();
        fan.Fan_EndAngle = Drag("End", fan.Fan_EndAngle, 1f, 0, 360, "%.0f");
        fan.Fan_DistanceMin = Drag("Min distance", fan.Fan_DistanceMin, 0.02f, 0, 4, "%.2f");
        ImGui.SameLine();
        fan.Fan_DistanceMax = Drag("Max distance", fan.Fan_DistanceMax, 0.02f, 0, 4, "%.2f");
        fan.Fan_Height = Drag("Height", fan.Fan_Height, 0.02f, 0, 5, "%.2f");

        ImGui.SameLine();
        using (ImRaii.Disabled(!ImGui.IsKeyDown(ImGuiKey.LeftShift)))
        {
            if (ImGui.Button("Basic fan"))
            {
                fan.Fan_StartAngle = 0;
                fan.Fan_EndAngle = 359;
                fan.Fan_DistanceMin = 1;
                fan.Fan_DistanceMax = 2;
                fan.Fan_Height = 0;
            }
        }
        if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            ImGui.SetTooltip("Hold Shift. All the way around, 1 to 2 yalms from the node.");
    }

    private static float Drag(string label, float value, float speed, float min, float max, string format)
    {
        ImGui.SetNextItemWidth(80 * ImGuiHelpers.GlobalScale);
        ImGui.DragFloat(label, ref value, speed, min, max, format);
        return value;
    }

    private static void DrawColors()
    {
        var fan = C.Picto_GatherFan;
        if (ImGui.ColorEdit4("Fans", ref fan))
        {
            C.Picto_GatherFan = fan;
            C.SaveDebounced();
        }
        var selected = C.Picto_SelectedFan;
        if (ImGui.ColorEdit4("Selected fan", ref selected))
        {
            C.Picto_SelectedFan = selected;
            C.SaveDebounced();
        }
    }

    #endregion

    #region Small window

    /// <summary>One node at a time, and it follows you around so you don't have to pick it yourself</summary>
    public static void DrawSmall()
    {
        using var windowId = ImRaii.PushId("Small Gather Editor");

        // While the full editor is open, picking things there would get undone right away
        bool fullEditorOpen = ImGui.GetFrameCount() - fullEditorFrame <= 1;
        bool following = followPlayer && !fullEditorOpen;
        if ((following || selectedPlanet == 0) && MoonRegistery.IsKnownCosmicTerritory(CurrentPlanet))
            SelectPlanet(CurrentPlanet);

        var route = CurrentRoute();
        var nodes = (route != null && onlySelectedRoute ? route.Nodes : NodesOnRoutes()).ToList();
        int current = nodes.FindIndex(x => x.NodeId == selectedNode);

        // Not halfway through a drag or while it's generating
        if (following && OnPlanet && nodes.Count > 0 && !ImGui.IsAnyItemActive() && !FanCompare.IsRunning)
        {
            current = NodeToFollow(nodes, current);
            selectedNode = nodes[current].NodeId;
        }

        using (ImRaii.Disabled(nodes.Count == 0))
        {
            if (ImGui.ArrowButton("Previous", ImGuiDir.Left))
                Step(-1);
            ImGui.SameLine();
            if (ImGui.ArrowButton("Next", ImGuiDir.Right))
                Step(1);
        }
        ImGui.SameLine();
        ImGui.Checkbox("Follow me", ref followPlayer);
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("Edits the node you're targeting, or the one closest to you.\nThe arrows turn it off, and it waits while the full editor is open.");
        if (route != null)
        {
            ImGui.SameLine();
            ImGui.Checkbox($"Only route {route.RouteId}", ref onlySelectedRoute);
            if (ImGui.IsItemHovered())
                ImGui.SetTooltip("Skips nodes that aren't on the route that's picked in the full editor");
        }
        if (followPlayer && fullEditorOpen)
            ImGui.TextDisabled("Not following while the full editor is open");

        if (current < 0)
        {
            ImGui.TextDisabled(nodes.Count == 0 ? "No nodes here" : "Pick a node with the arrows");
        }
        else
        {
            var node = nodes[current];
            var owner = GatheringRouteLoader.LoadedRoutes.Values.FirstOrDefault(x => x.Nodes.Contains(node));
            ImGui.Text($"Node {node.NodeId}");
            ImGui.SameLine();
            ImGui.TextDisabled($"route {owner?.RouteId}, {(OnPlanet ? $"{Player.DistanceTo(node.Position):N1}y away" : "on another planet")}");

            FanCompare.Draw(node, OnPlanet);
            ImGui.Separator();
            DrawMoveButtons(node);

            if (ImGui.CollapsingHeader("Generator settings"))
                FanCompare.DrawOptions();
            if (ImGui.CollapsingHeader("Adjust by hand"))
                DrawFanNumbers(node);

            if (OnPlanet)
                PictoManager.DrawArrowToward(node.Position, height: 3.5f);
        }

        ImGui.Separator();
        DrawSaveButton();
        ImGui.SameLine();
        if (ImGui.Button("Full editor"))
            NodeEditorWindow.SwapToFull();
        DrawStatus();

        DrawInWorld();

        void Step(int direction)
        {
            followPlayer = false;
            current = current < 0 ? 0 : (current + direction + nodes.Count) % nodes.Count;
            selectedNode = nodes[current].NodeId;
        }
    }

    // The targeted node, otherwise the one we're standing at, otherwise the closest one that's actually there
    private static int NodeToFollow(List<NodeInfo> nodes, int current)
    {
        if (Svc.Targets.Target is { ObjectKind: ObjectKind.GatheringPoint } target && nodes.FindIndex(x => x.NodeId == target.BaseId) is var targeted and >= 0)
            return targeted;

        float Distance(int index) => Player.DistanceTo(nodes[index].Position) - (index == current ? FollowMargin : 0);

        int closest = Enumerable.Range(0, nodes.Count).MinBy(Distance);
        if (Distance(closest) <= AtNode)
            return closest;

        var there = Svc.Objects
            .Where(x => x.ObjectKind == ObjectKind.GatheringPoint && x.IsTargetable)
            .Select(x => nodes.FindIndex(node => node.NodeId == x.BaseId))
            .Where(index => index >= 0)
            .ToList();
        return there.Count > 0 ? there.MinBy(Distance) : closest;
    }

    #endregion

    private static void DrawInWorld()
    {
        // Both windows can be open, once is enough
        if (!OnPlanet || drawnFrame == ImGui.GetFrameCount())
            return;
        drawnFrame = ImGui.GetFrameCount();

        var node = CurrentNode();
        var nodes = CurrentRoute()?.Nodes.ToList() ?? [];
        if (node != null && !nodes.Contains(node))
            nodes.Add(node);

        foreach (var shown in nodes)
            PictoManager.DrawGatheringFan(shown, node?.Position ?? Vector3.Zero);

        if (showOrder && CurrentRoute() is { Nodes.Count: > 1 } route)
            PictoManager.DrawConnectors(route.Nodes.Select(x => (x.NodeId, x.Position)).ToList());
    }
}
