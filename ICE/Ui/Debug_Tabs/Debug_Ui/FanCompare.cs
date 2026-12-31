using Dalamud.Interface.Utility.Raii;
using ICE.Scheduler.Handlers.PictoStuff;
using ICE.Utilities.GatheringHelper.FanGenerator;
using ICE.Utilities.GatheringHelper.RouteLoader;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace ICE.Ui.Debug_Tabs.Debug_Ui;

/// <summary>
/// Generates a new fan for a node and shows it next to the one it had.<br></br>
/// Nothing on the node changes until "Use" is pressed, except for nodes that were just added.
/// </summary>
internal static class FanCompare
{
    private const string Tag = "Fan Generator";
    private static readonly Vector4 OutlineColor = new(0.2f, 0.9f, 1f, 1f);
    private static readonly Vector4 WarningColor = new(1f, 0.75f, 0.2f, 1f);

    private class Comparison
    {
        public required FanInfo Before { get; init; }
        public FanResult? New { get; set; }
        public string Problem { get; set; } = string.Empty;
        public bool Running { get; set; } = true;
    }

    // Goes by the node itself and not its id, that way reloading the files also forgets these
    private static readonly Dictionary<NodeInfo, Comparison> comparisons = new();
    private static readonly Queue<(NodeInfo Node, bool Use)> queue = new();
    private static bool showOutline = true;

    public static bool IsRunning { get; private set; }
    public static int Waiting => queue.Count;

    /// <param name="use">Put it on the node right away, for nodes that don't have a real fan yet</param>
    public static void Generate(NodeInfo node, bool use = false)
    {
        if (comparisons.TryGetValue(node, out var current) && current.Running)
            return;

        comparisons[node] = new() { Before = Copy(node.Fan) };
        queue.Enqueue((node, use));
        if (!IsRunning)
            _ = RunQueue();
    }

    // One at a time, they all want the game thread for the collision checks
    private static async Task RunQueue()
    {
        IsRunning = true;
        try
        {
            while (true)
            {
                // Back to the game thread for every node, the window uses all of this too
                if (await Svc.Framework.RunOnTick(TakeNext) is not { } next)
                    return;

                var (node, use) = next;
                FanResult? result = null;
                string problem = "Nowhere to stand around this node";
                try
                {
                    result = await FanSource.GenerateAsync(node);
                }
                catch (InvalidOperationException ex)
                {
                    // Something we need isn't there, the message says what
                    problem = ex.Message;
                    IceLogging.Error($"Node {node.NodeId}: {ex}", Tag);
                }
                catch (OperationCanceledException)
                {
                    problem = "MappingTheRealm took too long to answer, try again";
                    IceLogging.Error($"Node {node.NodeId}: {problem}", Tag);
                }
                catch (Exception ex)
                {
                    problem = "Failed, see /xllog";
                    IceLogging.Error($"Node {node.NodeId}: {ex}", Tag);
                }

                await Svc.Framework.RunOnTick(() => Finish(node, use, result, problem));
            }
        }
        catch (Exception ex)
        {
            IceLogging.Error($"Stopped: {ex}", Tag);
            queue.Clear();
            comparisons.Clear();
            IsRunning = false;
        }
    }

    private static (NodeInfo Node, bool Use)? TakeNext()
    {
        if (queue.TryDequeue(out var next))
            return next;

        // Has to be in the same go, otherwise something added right after the check would be left waiting
        IsRunning = false;
        return null;
    }

    private static void Finish(NodeInfo node, bool use, FanResult? result, string problem)
    {
        if (!comparisons.TryGetValue(node, out var comparison))
            return;

        comparison.Running = false;
        comparison.New = result;
        comparison.Problem = result == null ? problem : string.Empty;
        if (result == null)
            return;

        IceLogging.Info($"Node {node.NodeId}: was {Describe(comparison.Before)}, new {Describe(result.Fan)}, usable {result.UsableAngles}/360{(result.Reachable ? "" : ", NO PATH")} | {result.Report.Replace("\n", "; ")}", Tag);
        if (use)
            CopyTo(result.Fan, node.Fan);
    }

    public static void Draw(NodeInfo node, bool onPlanet)
    {
        comparisons.TryGetValue(node, out var comparison);
        bool running = comparison is { Running: true };

        using (ImRaii.Disabled(running || !onPlanet))
        {
            if (ImGui.Button(running ? "Generating...###GenerateFan" : "Generate fan###GenerateFan"))
                Generate(node);
        }
        if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            ImGui.SetTooltip(onPlanet ? "Makes a new fan and outlines it in game.\nThe node isn't changed until you press Use." : "You need to be on this planet");

        if (comparison == null || running)
            return;

        if (comparison.New is not { } found)
        {
            ImGui.TextWrapped(comparison.Problem);
            return;
        }

        ImGui.SameLine();
        if (ImGui.Button("Use"))
            CopyTo(found.Fan, node.Fan);
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("Puts the new fan on the node. You still have to save it.");
        ImGui.SameLine();
        if (ImGui.Button("Put back"))
            CopyTo(comparison.Before, node.Fan);
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("Goes back to the fan this node had before you pressed Generate fan.");

        ImGui.Text($"Before: {Describe(comparison.Before)}");
        using (ImRaii.PushColor(ImGuiCol.Text, OutlineColor))
            ImGui.Text($"New: {Describe(found.Fan)}");
        if (found.Report.Length > 0 && ImGui.IsItemHovered())
            ImGui.SetTooltip($"What's in each direction (0 = north):\n{found.Report}");
        ImGui.TextDisabled($"{found.UsableAngles} of 360 directions have ground");

        if (!found.Reachable)
            ImGui.TextColored(WarningColor, "No path found from here to the new fan, check it first");

        ImGui.Checkbox("Outline the new fan", ref showOutline);
        if (showOutline && onPlanet)
            PictoManager.DrawFanOutline(node.Position, found.Fan, OutlineColor);
    }

    public static void DrawOptions()
    {
        bool stayLevel = C.FanGen_StayLevel;
        if (ImGui.Checkbox("Keep fans at node height or below", ref stayLevel))
        {
            C.FanGen_StayLevel = stayLevel;
            C.SaveDebounced();
        }
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("Only uses ground level with the node or lower.\nUntick it for nodes where the only place to stand is higher up.");

        bool checkReach = C.FanGen_CheckReach;
        if (ImGui.Checkbox("Only use spots I can walk to", ref checkReach))
        {
            C.FanGen_CheckReach = checkReach;
            C.SaveDebounced();
        }
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("Asks MappingTheRealm for a path from where you are to the fan.\nvnavmesh always leaves out what you can't get to.");

        var wallBuffer = C.FanGen_WallBuffer;
        ImGui.SetNextItemWidth(150);
        if (ImGui.SliderFloat("Wall buffer", ref wallBuffer, 0f, 2f, wallBuffer <= 0 ? "Off" : "%.2f yalms"))
        {
            C.FanGen_WallBuffer = Math.Clamp(wallBuffer, 0f, 2f);
            C.SaveDebounced();
        }
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("Leaves out spots this close to a wall, rock or anything else solid.\nIf that leaves nothing decent, the fan is made without it.");

        var gridReach = C.FanGen_GridReach;
        ImGui.SetNextItemWidth(150);
        if (ImGui.SliderFloat("Grid reach", ref gridReach, 0f, 1f, "%.2f yalms"))
        {
            C.FanGen_GridReach = Math.Clamp(gridReach, 0f, 1f);
            C.SaveDebounced();
        }
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("The mesh stops a bit before rocks, this is how far past its edge a spot can still be.\nHigher gets closer to them. Only used with MappingTheRealm.");

        bool closest = C.FanGen_Side == FanSide.ClosestToPlayer;
        ImGui.AlignTextToFramePadding();
        ImGui.Text("Generate on the");
        ImGui.SameLine();
        if (ImGui.RadioButton("widest side", !closest))
        {
            C.FanGen_Side = FanSide.Widest;
            C.SaveDebounced();
        }
        ImGui.SameLine();
        if (ImGui.RadioButton("side closest to me", closest))
        {
            C.FanGen_Side = FanSide.ClosestToPlayer;
            C.SaveDebounced();
        }

        if (!closest)
            return;

        var maxArc = C.FanGen_ClosestMaxArc;
        ImGui.SetNextItemWidth(150);
        if (ImGui.SliderInt("Max width (degrees)", ref maxArc, 30, 360))
        {
            C.FanGen_ClosestMaxArc = Math.Clamp(maxArc, 30, 360);
            C.SaveDebounced();
        }
    }

    private static string Describe(FanInfo fan)
    {
        int arc = (((int)fan.Fan_EndAngle - (int)fan.Fan_StartAngle) % 360 + 360) % 360 + 1;
        return $"{fan.Fan_StartAngle:0} to {fan.Fan_EndAngle:0} ({arc}°), {fan.Fan_DistanceMin:0.0}-{fan.Fan_DistanceMax:0.0}y, height {fan.Fan_Height:0.00}";
    }

    private static FanInfo Copy(FanInfo fan)
    {
        var copy = new FanInfo();
        CopyTo(fan, copy);
        return copy;
    }

    private static void CopyTo(FanInfo from, FanInfo to)
    {
        to.Fan_StartAngle = from.Fan_StartAngle;
        to.Fan_EndAngle = from.Fan_EndAngle;
        to.Fan_DistanceMin = from.Fan_DistanceMin;
        to.Fan_DistanceMax = from.Fan_DistanceMax;
        to.Fan_Height = from.Fan_Height;
    }
}
