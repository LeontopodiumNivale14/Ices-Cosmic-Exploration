using ChillCore.Gui.ImGuiTable;
using Dalamud.Interface.Utility;
using System.Collections.Generic;
using static ICE.Utilities.Cosmic_Helper.CosmicHelper;

namespace ICE.Ui.MainUi.ModeSelect_Modes.CosmicTable;

/// <summary>For columns that size themselves off of what's in them (label, icons...)</summary>
public interface IMeasuredColumn
{
    /// <summary>How wide it should be in actual pixels. -1 = just let ImGui figure it out</summary>
    float MeasureWidth();
}

/// <summary>ChillCore's table, plus the couple of things that every mission table needs</summary>
public abstract class MissionTableBase : Table<MissionInfo>
{
    protected MissionTableBase(string id, List<MissionInfo> missions)
    {
        Id = id;
        Rows = [.. missions]; // Sorting moves the rows around, so this needs to be its own list
        Sortable = true;
        Flags |= ImGuiTableFlags.ScrollX | ImGuiTableFlags.PreciseWidths | ImGuiTableFlags.SizingFixedFit
               | ImGuiTableFlags.Reorderable | ImGuiTableFlags.Resizable | ImGuiTableFlags.Borders;
        Flags &= ~ImGuiTableFlags.NoBordersInBodyUntilResize;
    }

    /// <summary>Call this if something changed what's enabled/filtered, and the list needs to catch up</summary>
    public void SetFilterDirty() => IsFilterDirty = IsSortDirty = true;

    // Rows have buttons + icons in them, so they're a frame tall and not just a line of text
    public override float CalculateLineHeight() => ImGui.GetFrameHeight() + ImGui.GetStyle().CellPadding.Y * 2;

    public new void Draw()
    {
        // The table multiplies the width by the scale, but these are measured with it already on there
        foreach (var column in Columns)
            column.Width = column is IMeasuredColumn measured && measured.MeasureWidth() is > 0 and var width
                ? width / ImGuiHelpers.GlobalScale
                : -1;

        base.Draw();
    }

    internal static void CenterText(string text)
    {
        var offset = (ImGui.GetContentRegionAvail().X - ImGui.CalcTextSize(text).X) / 2;
        if (offset > 0)
            ImGui.SetCursorPosX(ImGui.GetCursorPosX() + offset);
        ImGui.TextUnformatted(text);
    }

    /// <summary>If two missions are the same in the column you're sorting by, then it goes by id. Otherwise they shuffle around every time it sorts</summary>
    internal static int ThenById(int result, MissionInfo lhs, MissionInfo rhs) => result != 0 ? result : lhs.Id.CompareTo(rhs.Id);
}
