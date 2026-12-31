using ICE.Ui.Debug_Tabs.Debug_Ui;

namespace ICE.Ui;

/// <summary>
/// Small version of the gather editor that only has what's needed to edit one node, so the game stays visible.
/// </summary>
internal class NodeEditorWindow : ThemedWindow
{
    public NodeEditorWindow() : base("Node Editor###IceNodeEditor")
    {
        Flags = ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoCollapse;
        SizeConstraints = new()
        {
            MinimumSize = new(320, 0),
            MaximumSize = new(600, 900),
        };
        // Esc is for the game while you're running between nodes
        RespectCloseHotkey = false;

        P.windowSystem.AddWindow(this);
    }

    public static void SwapToSmall()
    {
        P.debugWindow.IsOpen = false;
        P.nodeEditorWindow.IsOpen = true;
    }

    public static void SwapToFull()
    {
        P.nodeEditorWindow.IsOpen = false;
        P.debugWindow.OpenPage(DebugWindow.GatherRoutes);
    }

    public override void Draw() => Ui_GatherEditor.DrawSmall();
}
