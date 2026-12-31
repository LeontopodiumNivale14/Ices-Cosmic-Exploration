using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using ICE.Ui.MainUi.MissionPages;
using ICE.Utility_Ex;

namespace ICE.Ui.MainUi.Settings;

/// <summary>Dronebits tab: buying the drone boxes, running the search, and what you've gotten out of it so far</summary>
internal static class Shop_Dronebit
{
    private static bool OnDronePlanet => MoonRegistery.TryGetMoon(Player.Territory.RowId, out var moon) && moon.HasCosmodrome;

    public static void Draw()
    {
        int? bits = null;
        var unit = "dronebits";
        var blocked = "The planet that you're on doesn't have dronebits";
        if (MoonRegistery.TryGetMoon(Player.Territory.RowId, out var moon) && MoonRegistery.TryGetDronebit(moon.TerritoryId, out var dronebit))
        {
            PlayerHelper.GetItemCount(dronebit.creditId, out var count);
            PlayerHelper.GetItemCount(dronebit.boxId, out var boxes);
            bits = count;
            unit = $"{moon.DisplayName} dronebits";
            blocked = C.Cosmodrone_MaxKeep != 0 && boxes >= C.Cosmodrone_MaxKeep ? $"You already have {boxes:N0} boxes, so it doesn't buy more" : string.Empty;
        }

        Spending.Header("Buy drone boxes between missions", C.Cosmodrone_Buy, x => C.Cosmodrone_Buy = x, "Goes to the drone vendor once you have enough dronebits of the planet that you're on",
            bits, C.Cosmodrone_BuyAt, unit, "Buys boxes", blocked,
            DrawAmounts);

        var width = ImGui.GetContentRegionAvail().X;
        var sideBySide = width >= 700f * ImGuiHelpers.GlobalScale;
        Spending.Panel("DroneStats", DrawStats, sideBySide ? (width - ImGui.GetStyle().ItemSpacing.X) * 0.55f : 0f);
        if (sideBySide)
            ImGui.SameLine();
        Spending.Panel("DroneSearch", DrawSearch);
    }

    private static void DrawAmounts()
    {
        Spending.Slider("Go when I have", C.Cosmodrone_BuyAt, 200, 5000, 200, x => C.Cosmodrone_BuyAt = x);

        ImGui.TextUnformatted("Most boxes to hold");
        IceGui.HelpMarker("Stops buying once you have this many.\n0 = no limit");
        ImGui.SetNextItemWidth(MathF.Min(120f * ImGuiHelpers.GlobalScale, ImGui.GetContentRegionAvail().X));
        var max = C.Cosmodrone_MaxKeep;
        if (ImGui.InputInt("##MaxBoxes", ref max))
        {
            C.Cosmodrone_MaxKeep = Math.Max(0, max);
            C.SaveDebounced();
        }
    }

    private static void DrawSearch()
    {
        Theme_Colors.HeaderText("Drone search");
        Spending.Toggle("Do drone searches between missions", C.Cosmodrone_Run, x => C.Cosmodrone_Run = x);

        using (ImRaii.TextWrapPos(0f))
            IceGui.Text(MissionUi.Orange, "Do NOT leave this alone. It's still being worked on heavily, so stay at your PC while it's running.");

        if (SchedulerMain.State == IceState.ArtifactSearch)
        {
            if (ImGui.Button("Stop"))
                SchedulerMain.DisablePlugin();
            return;
        }

        var idle = SchedulerMain.State == IceState.Idle;
        if (IceGui.Button("Search now", idle && OnDronePlanet))
            SchedulerMain.State = IceState.ArtifactSearch;
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip(!OnDronePlanet ? "You need to be on a planet that has drones"
                : !idle ? "ICE is already running, stop that first"
                : "Keeps going until you're out of boxes");
    }

    #region Stats

    private static void DrawStats()
    {
        Theme_Colors.HeaderText("Your boxes");
        IceGui.HelpMarker("Bought counts every box you get from the vendor while ICE is loaded, also when you buy them yourself.\n" +
            "Opened and artifacts only count the ones that ICE did for you.\n" +
            "Artifacts can be higher than opened, since there can already be one out there");

        var first = true;
        foreach (var moon in MoonRegistery.All.Where(x => x.HasCosmodrome))
        {
            if (!first)
            {
                ImGui.Spacing();
                ImGui.Separator();
                ImGui.Spacing();
            }
            first = false;
            using var id = ImRaii.PushId((int)moon.TerritoryId);
            DrawPlanet(moon);
        }
    }

    private static void DrawPlanet(CosmicMoonDefinition moon)
    {
        var stats = DroneBoxLog.Get(moon.TerritoryId);
        PlayerHelper.GetItemCount(moon.DronebitCreditId!.Value, out var bits);
        PlayerHelper.GetItemCount(moon.DronebitBoxId!.Value, out var boxes);

        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted(moon.DisplayName);
        ImGui.SameLine();
        ImGui.TextDisabled(stats == null ? "Nothing counted yet" : $"Since {stats.Since.ToLocalTime():d}");
        if (stats != null)
        {
            Spending.NextOnRight(MissionUi.ButtonWidth("Reset"));
            if (Spending.CtrlButton("Reset", $"Starts counting from 0 again for {moon.DisplayName}"))
                DroneBoxLog.Reset(moon.TerritoryId);
        }

        using (var table = ImRaii.Table("##Counts", 5, ImGuiTableFlags.SizingStretchSame | ImGuiTableFlags.NoSavedSettings))
        {
            if (table.Success)
            {
                Count("Dronebits", bits);
                Count("Boxes", boxes);
                Count("Bought", stats?.Bought ?? 0);
                Count("Opened", stats?.Opened ?? 0);
                Count("Artifacts", stats?.Looted ?? 0);
            }
        }

        if (stats == null || stats.Loot.Count == 0)
            return;

        ImGui.TextDisabled("What you got from them");
        foreach (var (itemId, count) in stats.Loot.OrderByDescending(x => x.Value))
        {
            Spending.ItemIcon(itemId);
            ImGui.AlignTextToFramePadding();
            ImGui.TextUnformatted(Spending.ItemName(itemId));
            Spending.TextOnRight($"{count:N0}", ImGui.GetStyle().Colors[(int)ImGuiCol.Text]);
        }
    }

    private static void Count(string label, int count)
    {
        ImGui.TableNextColumn();
        ImGui.TextDisabled(label);
        ImGui.TextUnformatted($"{count:N0}");
    }

    #endregion
}
