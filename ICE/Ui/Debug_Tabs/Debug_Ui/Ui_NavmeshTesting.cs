using Dalamud.Interface.Utility.Raii;
using ICE.Ui.MainUi.MissionPages;
using ICE.Utility_Ex;
using Pictomancy;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace ICE.Ui.Debug_Tabs.Debug_Ui
{
    internal class Ui_NavmeshTesting
    {
        private static readonly List<Vector3> savedSpots = new();
        private static Vector3 destination = Vector3.Zero;
        private static List<Vector3> path = new();
        private static bool findingPath;
        private static string pathProblem = string.Empty;

        // Picto Stuff
        private const float LineWidth = 0;
        private const float DotRadius = 4.2f;
        private const uint LineColor = 804847871;
        private const uint WPColor = 4294180358;
        private const uint TextCol = 2667577343;

        public static void Draw()
        {
            ImGui.Text($"Travel task: {Task_Travel.Status} | {P.NavTask.CurrentTask?.Name ?? "Not going anywhere"}");
            if (ImGui.Button("Stop traveling"))
            {
                Ui_TaskManagerInfo.StopTasks();
                Task_Travel.ResetFailedPlanets();
            }

            DebugWindow.Header("Other planets");
            DrawPlanetTravel();

            DebugWindow.Header("On this planet");
            DrawPath();

            DebugWindow.Header("Saved spots");
            DrawSavedSpots();

            DrawPathInWorld();
        }

        private static void DrawPlanetTravel()
        {
            for (var i = 0; i < MoonRegistery.All.Length; i++)
            {
                var moon = MoonRegistery.All[i];
                if (i > 0)
                    ImGui.SameLine();
                using (ImRaii.Disabled(!Task_Travel.CanTravelToPlanet(moon.TerritoryId) || Player.Territory.RowId == moon.TerritoryId))
                {
                    if (ImGui.Button($"Travel to {moon.DisplayName}"))
                        Task_Travel.ToPlanet(moon.TerritoryId);
                }
            }
        }

        private static void DrawPath()
        {
            ImGui.SetNextItemWidth(250);
            ImGui.InputFloat3("Destination", ref destination);
            ImGui.SameLine();
            if (ImGui.Button("Set to me"))
                destination = Player.Position;

            using (ImRaii.Disabled(!Player.Available || destination == Vector3.Zero))
            {
                if (ImGui.Button("Go there"))
                    P.TaskManager.Enqueue(() => Task_NavmeshMove.Task_NavTo(destination, stayMounted: true), "Debug: going to the destination");

                ImGui.SameLine();
                using (ImRaii.Disabled(findingPath))
                {
                    if (ImGui.Button(findingPath ? "Looking for a path..." : "Show the path"))
                        FindPath(Player.Position, destination);
                }
            }

            if (path.Count > 0)
            {
                ImGui.SameLine();
                if (ImGui.Button("Hide the path"))
                    path = new();
                ImGui.SameLine();
                ImGui.Text($"{path.Count} waypoints");
            }
            if (pathProblem != string.Empty)
                ImGui.TextColored(MissionUi.Red, pathProblem);
        }

        private static async void FindPath(Vector3 from, Vector3 to)
        {
            findingPath = true;
            pathProblem = string.Empty;
            try
            {
                IceLogging.DestinationLogs.Log(to);
                path = await Task.Run(() => Movement.FindPath(from, to)) ?? new();
                if (path.Count == 0)
                    pathProblem = "Couldn't find a path there";
            }
            catch (Exception ex)
            {
                path = new();
                pathProblem = ex.Message;
            }
            finally
            {
                findingPath = false;
            }
        }

        private static void DrawSavedSpots()
        {
            if (ImGui.Button("Add where I am"))
                savedSpots.Add(Player.Position);

            for (int i = 0; i < savedSpots.Count; i++)
            {
                using var id = ImRaii.PushId(i);
                var spot = savedSpots[i];

                ImGui.AlignTextToFramePadding();
                ImGui.Text($"X: {spot.X:N2}, Y: {spot.Y:N2}, Z: {spot.Z:N2}");
                ImGui.SameLine();
                if (ImGui.Button("Use as destination"))
                    destination = spot;
                ImGui.SameLine();
                if (ImGui.Button("Move to me"))
                    savedSpots[i] = Player.Position;
                ImGui.SameLine();
                if (ImGui.Button("Remove"))
                {
                    savedSpots.RemoveAt(i);
                    i--;
                }
            }
        }

        private static void DrawPathInWorld()
        {
            // Finding a new one happens in the background, so it can't get swapped out halfway through
            var shown = path;
            if (shown.Count == 0)
                return;

            using var drawList = PctService.Draw();
            if (drawList == null)
                return;

            for (int i = 0; i < shown.Count; i++)
            {
                var wp = shown[i];
                if (i < shown.Count - 1)
                    drawList.AddLine(wp, shown[i + 1], LineWidth, LineColor);

                drawList.AddDot(wp, DotRadius, WPColor);
                drawList.AddText(new Vector3(wp.X, wp.Y + 5, wp.Z), TextCol, $"{i + 1}", 0);
            }
        }
    }
}
