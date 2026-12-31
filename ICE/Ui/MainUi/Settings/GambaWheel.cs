using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using ICE.Ui.MainUi.MissionPages;
using ICE.Utility_Ex;
using static ICE.ConfigFiles.Config;

namespace ICE.Ui.MainUi.Settings;

/// <summary>Gamble tab: when it goes to the wheel, and how much you want each of the items on it</summary>
internal static class GambaWheel
{
    private static GambaType? Kind;
    private static bool HideUnlocked;

    public static void Draw()
    {
        int? credits = null;
        var unit = "planet credits";
        if (MoonRegistery.TryGetMoon(Player.Territory.RowId, out var moon))
        {
            PlayerHelper.GetItemCount(moon.PlanetCreditItemId, out var count);
            credits = count;
            unit = $"{moon.DisplayName} credits";
        }

        // Older settings can have a higher minimum than when it goes. One spin still needs to fit in there
        var goAt = Math.Max(C.GambaAtAmount, C.GambaCreditsMinimum + Task_Gamba.SpinCost);
        Spending.Header("Gamble between missions", C.GambaBetweenRuns, x => C.GambaBetweenRuns = x,
            "Goes to the wheel once you have enough credits of the planet that you're on, and keeps spinning until you're down to what you want to keep",
            credits, goAt, unit, "Goes to the wheel", credits == null ? "Every planet has its own credits, so this shows up once you're on one" : string.Empty,
            DrawAmounts, DrawOptions);

        var scale = ImGuiHelpers.GlobalScale;
        var avail = ImGui.GetContentRegionAvail();
        if (avail.X >= 760f * scale)
        {
            var wheelWidth = MathF.Min(360f * scale, avail.X * 0.36f);
            var height = MathF.Max(avail.Y, 300f * scale);
            DrawWeights(new Vector2(avail.X - wheelWidth - ImGui.GetStyle().ItemSpacing.X, height));
            ImGui.SameLine();
            DrawWheels(new Vector2(0, height));
        }
        else
        {
            Spending.Panel("Wheels", DrawWheelInfo);
            DrawWeights(new Vector2(0, MathF.Max(ImGui.GetContentRegionAvail().Y, 300f * scale)));
        }
    }

    private static void DrawAmounts()
    {
        Spending.Slider("Go when I have", C.GambaAtAmount, 1000, 10000, 1000, x =>
        {
            C.GambaAtAmount = x;
            C.GambaCreditsMinimum = Math.Min(C.GambaCreditsMinimum, x - Task_Gamba.SpinCost);
        });
        Spending.Slider("Always keep", C.GambaCreditsMinimum, 0, C.GambaAtAmount - Task_Gamba.SpinCost, 100, x => C.GambaCreditsMinimum = x,
            $"It stops spinning before it goes under this. One spin is {Task_Gamba.SpinCost:N0}, so this can only go up to {Task_Gamba.SpinCost:N0} less than when it goes");
    }

    private static void DrawOptions()
    {
        Spending.Toggle("Also play when I open it", C.GambaEnabled, x => C.GambaEnabled = x,
            "Starts by itself when you open the wheel yourself. Turn it off if you want to do those spins on your own");
        Spending.Toggle("Prefer the smaller wheel", C.GambaPreferSmallerWheel, x => C.GambaPreferSmallerWheel = x,
            "Goes by the average weight of a wheel instead of the total, so the one with less items on it wins more often");
    }

    private static void DrawWeights(Vector2 size)
    {
        using var child = ImRaii.Child("##Weights", size, true);
        if (!child.Success)
            return;

        ImGui.AlignTextToFramePadding();
        Theme_Colors.HeaderText("What do you want the most?");
        ImGui.SameLine();
        ImGui.TextDisabled("Higher weight = wants it more");

        Spending.KindChips(ref Kind, C.GambaItemWeights.Select(x => x.Type).Distinct().OrderBy(x => x));

        ImGui.Checkbox("Hide what I've already unlocked", ref HideUnlocked);
        MissionUi.NextItem(MissionUi.ButtonWidth("Set unlocked to 0"));
        if (Spending.CtrlButton("Set unlocked to 0", "Everything that you've unlocked goes to a weight of 0, no matter what's being shown"))
        {
            foreach (var item in C.GambaItemWeights.Where(x => Spending.Unlocked(x.ItemId) == true))
                item.Weight = 0;
            C.Save();
        }
        MissionUi.NextItem(MissionUi.ButtonWidth("Reset weights"));
        if (Spending.CtrlButton("Reset weights", "Puts all of the weights back to how they were"))
            Task_Gamba.EnsureGambaWeightsInitialized(true);

        using var table = ImRaii.Table("##WeightItems", 3, ImGuiTableFlags.SizingFixedFit | ImGuiTableFlags.ScrollY | ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerH | ImGuiTableFlags.NoSavedSettings,
            new Vector2(0, MathF.Max(ImGui.GetContentRegionAvail().Y, 160f * ImGuiHelpers.GlobalScale)));
        if (!table.Success)
            return;
        ImGui.TableSetupColumn("Item", ImGuiTableColumnFlags.WidthStretch);
        ImGui.TableSetupColumn("Unlocked");
        ImGui.TableSetupColumn("Weight");
        ImGui.TableSetupScrollFreeze(0, 1);
        ImGui.TableHeadersRow();

        foreach (var item in C.GambaItemWeights.OrderBy(x => x.Type).ThenBy(x => x.ItemId))
        {
            var unlocked = Spending.Unlocked(item.ItemId);
            if ((Kind != null && item.Type != Kind) || (HideUnlocked && unlocked == true))
                continue;

            using var id = ImRaii.PushId((int)item.ItemId);
            ImGui.TableNextRow();

            ImGui.TableNextColumn();
            Spending.ItemIcon(item.ItemId);
            ImGui.AlignTextToFramePadding();
            ImGui.TextUnformatted(Spending.ItemName(item.ItemId));
            if (ImGui.IsItemHovered())
                ImGui.SetTooltip(Spending.ItemName(item.ItemId));

            ImGui.TableNextColumn();
            ImGui.AlignTextToFramePadding();
            if (unlocked == true)
                IceGui.Text(MissionUi.Green, "Yes");
            else
                ImGui.TextUnformatted(unlocked == null ? "-" : "No");

            ImGui.TableNextColumn();
            ImGui.SetNextItemWidth(120f * ImGuiHelpers.GlobalScale);
            var weight = item.Weight;
            if (ImGui.InputInt("##weight", ref weight, 5, 25))
            {
                item.Weight = weight;
                C.SaveDebounced();
            }
        }
    }

    private static void DrawWheels(Vector2 size)
    {
        using var child = ImRaii.Child("##Wheels", size, true);
        if (child.Success)
            DrawWheelInfo();
    }

    private static void DrawWheelInfo()
    {
        Theme_Colors.HeaderText("Which wheel it takes");
        if (!GenericHelpers.TryGetAddonMaster<AddonMaster.WKSLottery>("WKSLottery", out var gamba) || !gamba.IsAddonReady)
        {
            using var wrap = ImRaii.TextWrapPos(0f);
            ImGui.TextDisabled("Open the wheel in game, and this shows which one it would take and why");
            return;
        }

        var left = gamba.LeftWheelItems;
        var right = gamba.RightWheelItems;
        var (leftWeight, rightWeight) = Task_Gamba.GetWeights(gamba);

        // Same as what it does when it's actually picking one: an empty one always wins
        bool? takesLeft = left.Length == 0 ? true : right.Length == 0 ? false : leftWeight == rightWeight ? null : leftWeight > rightWeight;
        DrawWheel("Left wheel", left, leftWeight, takesLeft == true);
        ImGui.Spacing();
        DrawWheel("Right wheel", right, rightWeight, takesLeft == false);
        ImGui.Spacing();
        IceGui.Text(MissionUi.Green, takesLeft switch
        {
            true => "Takes the left one",
            false => "Takes the right one",
            null => "They're the same, so it picks one at random",
        });
    }

    private static void DrawWheel(string name, AddonMaster.WKSLottery.WheelItems[] items, float weight, bool picked)
    {
        var dim = ImGui.GetStyle().Colors[(int)ImGuiCol.TextDisabled];
        var normal = ImGui.GetStyle().Colors[(int)ImGuiCol.Text];
        IceGui.Text(picked ? MissionUi.Green : normal, name);
        Spending.TextOnRight($"{(C.GambaPreferSmallerWheel ? "Average" : "Total")} {weight:0.#}", picked ? MissionUi.Green : normal);
        ImGui.Separator();
        foreach (var item in items)
        {
            Spending.ItemIcon(item.itemId);
            ImGui.AlignTextToFramePadding();
            ImGui.TextUnformatted(item.itemAmount > 1 ? $"{item.itemName} x{item.itemAmount}" : item.itemName);
            Spending.TextOnRight($"{Task_Gamba.GetWeight(item.itemId)}", dim);
        }
    }
}
