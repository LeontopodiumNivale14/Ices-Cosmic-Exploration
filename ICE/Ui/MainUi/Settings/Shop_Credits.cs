using Dalamud.Interface;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using ICE.Ui.MainUi.MissionPages;
using ICE.Utilities.Cosmic_Helper;
using System.Collections.Generic;
using static ICE.ConfigFiles.Config;

namespace ICE.Ui.MainUi.Settings;

/// <summary>Cosmocredits tab: your shopping list on the left, everything that you can buy on the right</summary>
internal static class Shop_Credits
{
    private static string Search = string.Empty;
    private static ShopKind? Kind;
    private static bool HideUnlocked;

    private static readonly IceGui.RealtimeDragDrop<uint> MaterialDragDrop = new("MaterialShop", id => id.ToString());
    private static readonly IceGui.RealtimeDragDrop<uint> GearDragDrop = new("GearShop", id => id.ToString());

    private static readonly List<ShopKind> Kinds = Shop_Cosmocredits.Shop_MountsCards.Values.Concat(Shop_Cosmocredits.Shop_MateriaDye.Values)
        .Select(x => x.Kind).Distinct().OrderBy(x => x).ToList();

    public static void Draw()
    {
        PlayerHelper.GetItemCount(CosmicHelper.CosmoCreditItemId, out var credits);

        Spending.Header("Buy my list between missions", C.BuyItems, x =>
            {
                C.BuyItems = x;
                C.StopOnceHitCosmoCredits = false;
            },
            "Goes to the vendor once you have enough cosmocredits, and buys what it can from your list.\n" +
            "Changing this turns off stopping at a cosmocredit amount (in Settings > Stop When), since those two would fight each other",
            credits, C.CosmoBuyAtAmount, "cosmocredits", "Goes shopping", WhyNot(credits),
            DrawAmounts);

        var scale = ImGuiHelpers.GlobalScale;
        var avail = ImGui.GetContentRegionAvail();
        if (avail.X >= 860f * scale)
        {
            var shopWidth = MathF.Min(400f * scale, avail.X * 0.36f);
            var height = MathF.Max(avail.Y, 300f * scale);
            DrawList(new Vector2(avail.X - shopWidth - ImGui.GetStyle().ItemSpacing.X, height));
            ImGui.SameLine();
            DrawShop(new Vector2(0, height));
        }
        else
        {
            DrawList(new Vector2(0, MathF.Max(avail.Y * 0.5f, 240f * scale)));
            DrawShop(new Vector2(0, MathF.Max(ImGui.GetContentRegionAvail().Y, 300f * scale)));
        }
    }

    private static string WhyNot(int credits)
    {
        if (C.CosmoShopping.Count == 0)
            return "Your list is empty, so there's nothing to buy";
        if (!C.CosmoShopping.Any(x => Shop_Cosmocredits.CanBuyAgain(x.Key) && (x.Value.KeepBuying || AmountLeft(x.Key, x.Value) > 0)))
            return "You have everything on your list";
        if (credits >= C.CosmoBuyAtAmount && !Task_BuyCosmoItems.CanPurchaseAnyItem())
            return "You can't afford anything on your list yet";
        return string.Empty;
    }

    private static void DrawAmounts()
    {
        Spending.Slider("Go when I have", C.CosmoBuyAtAmount, 0, 30000, 100, x =>
        {
            C.CosmoBuyAtAmount = x;
            C.CosmoKeepAmount = Math.Min(C.CosmoKeepAmount, x);
        });
        Spending.Slider("Always keep", C.CosmoKeepAmount, 0, C.CosmoBuyAtAmount, 100, x => C.CosmoKeepAmount = x, "It never spends these");
    }

    #region My list

    /// <summary>How many it still needs to buy, without counting Spend rest</summary>
    private static int AmountLeft(uint itemId, CosmoShoppingList setting)
    {
        if (!Shop_Cosmocredits.CanBuyAgain(itemId))
            return 0;

        PlayerHelper.GetItemCount(itemId, out var have);
        var left = setting.BuyAmount + Math.Max(0, setting.KeepAmount - have);
        return Shop_Cosmocredits.IsUnique(itemId) ? Math.Min(left, 1) : left;
    }

    private static Shop_Cosmocredits.ItemInfo? GetInfo(uint itemId)
        => Shop_Cosmocredits.Shop_MountsCards.GetValueOrDefault(itemId) ?? Shop_Cosmocredits.Shop_MateriaDye.GetValueOrDefault(itemId);

    private static void DrawList(Vector2 size)
    {
        // Below this it just scrolls sideways, instead of squishing the names
        var minWidth = 590f * ImGuiHelpers.GlobalScale;
        if ((size.X > 0 ? size.X : ImGui.GetContentRegionAvail().X) < minWidth)
            ImGui.SetNextWindowContentSize(new Vector2(minWidth, 0));
        using var child = ImRaii.Child("##MyList", size, true, ImGuiWindowFlags.HorizontalScrollbar);
        if (!child.Success)
            return;

        var cost = C.CosmoShopping.Sum(x => (long)AmountLeft(x.Key, x.Value) * (GetInfo(x.Key)?.Cost ?? 0));
        ImGui.AlignTextToFramePadding();
        Theme_Colors.HeaderText("My list");
        ImGui.SameLine();
        ImGui.TextDisabled(cost > 0 ? $"{cost:N0} cosmocredits to finish it" : string.Empty);
        Spending.NextOnRight(MissionUi.ButtonWidth("Clear list"));
        if (Spending.CtrlButton("Clear list", "Takes everything off your list"))
        {
            C.CosmoShopping.Clear();
            C.CosmoShoppingOrder.Clear();
            C.CosmoShoppingOrder_Gear.Clear();
            C.Save();
        }

        DrawTable("Gear, mounts and housing", "Bought first", C.CosmoShoppingOrder_Gear, GearDragDrop);
        ImGui.Spacing();
        DrawTable("Materials, dyes and items", "Bought after that", C.CosmoShoppingOrder, MaterialDragDrop);
    }

    private static void DrawTable(string name, string note, List<uint> order, IceGui.RealtimeDragDrop<uint> dragDrop)
    {
        ImGui.TextUnformatted(name);
        ImGui.SameLine();
        ImGui.TextDisabled(note);
        if (order.Count == 0)
        {
            ImGui.TextDisabled("Nothing here yet, press the + on something in the shop");
            return;
        }

        uint? remove = null;
        dragDrop.Begin();
        using (var table = ImRaii.Table($"##MyList_{name}", 8, ImGuiTableFlags.SizingFixedFit | ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerH | ImGuiTableFlags.NoSavedSettings))
        {
            if (table.Success)
            {
                ImGui.TableSetupColumn("##Order");
                ImGui.TableSetupColumn("Item", ImGuiTableColumnFlags.WidthStretch);
                ImGui.TableSetupColumn("Cost");
                ImGui.TableSetupColumn("Have");
                ImGui.TableSetupColumn("Always have");
                ImGui.TableSetupColumn("Buy once");
                ImGui.TableSetupColumn("Spend rest");
                ImGui.TableSetupColumn("##Remove");

                ImGui.TableNextRow(ImGuiTableRowFlags.Headers);
                HeaderCell("");
                HeaderCell("Item");
                HeaderCell("Cost");
                HeaderCell("Have");
                HeaderCell("Always have", "Buys more whenever you have less than this. Good for things like cordials, where you always want some on you");
                HeaderCell("Buy once", "Buys this many. The number goes down with every one that it buys, until it's 0");
                HeaderCell("Spend rest", "Once everything else is done, all of the leftover credits go into this one.\nCan only be on for one item");

                for (var i = 0; i < order.Count; i++)
                {
                    if (DrawItem(order, i, dragDrop))
                        remove = order[i];
                }
            }
        }
        dragDrop.End();

        if (remove is { } itemId)
            Remove(itemId);
    }

    private static void HeaderCell(string label, string tooltip = "")
    {
        ImGui.TableNextColumn();
        ImGui.TableHeader(label);
        if (tooltip.Length > 0 && ImGui.IsItemHovered())
            ImGui.SetTooltip(tooltip);
    }

    /// <returns>True if you want it gone</returns>
    private static bool DrawItem(List<uint> order, int index, IceGui.RealtimeDragDrop<uint> dragDrop)
    {
        var itemId = order[index];
        if (!C.CosmoShopping.TryGetValue(itemId, out var setting))
            C.CosmoShopping[itemId] = setting = new();

        using var id = ImRaii.PushId((int)itemId);
        ImGui.TableNextRow();
        dragDrop.SetRowColor(itemId);

        ImGui.TableNextColumn();
        dragDrop.NextRow();
        dragDrop.DrawButtonDummy(itemId, order, index);

        ImGui.TableNextColumn();
        Spending.ItemIcon(itemId);
        ImGui.AlignTextToFramePadding();
        DrawNote(itemId);
        ImGui.TextUnformatted(Spending.ItemName(itemId));
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip(Spending.ItemName(itemId));

        ImGui.TableNextColumn();
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted($"{GetInfo(itemId)?.Cost ?? 0:N0}");

        ImGui.TableNextColumn();
        PlayerHelper.GetItemCount(itemId, out var have);
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted($"{have:N0}");

        var width = 90f * ImGuiHelpers.GlobalScale;
        ImGui.TableNextColumn();
        ImGui.SetNextItemWidth(width);
        var keep = setting.KeepAmount;
        if (ImGui.InputInt("##keep", ref keep))
        {
            setting.KeepAmount = Math.Max(0, keep);
            C.SaveDebounced();
        }

        ImGui.TableNextColumn();
        ImGui.SetNextItemWidth(width);
        var buy = setting.BuyAmount;
        if (ImGui.InputInt("##buy", ref buy))
        {
            setting.BuyAmount = Math.Max(0, buy);
            C.SaveDebounced();
        }

        ImGui.TableNextColumn();
        var rest = setting.KeepBuying;
        if (ImGui.Checkbox("##rest", ref rest))
        {
            foreach (var other in C.CosmoShopping.Values)
                other.KeepBuying = false;
            setting.KeepBuying = rest;
            C.Save();
        }

        ImGui.TableNextColumn();
        return MissionUi.AddButton("##remove", ImGui.GetFrameHeight(), true, "Take it off your list", true);
    }

    // Goes in front of the name, that way you still see it when the name doesn't fit
    private static void DrawNote(uint itemId)
    {
        var unlocked = Spending.Unlocked(itemId) == true;
        var skipped = !Shop_Cosmocredits.CanBuyAgain(itemId);
        if (!unlocked && !skipped)
            return;

        IceGui.Icon(skipped ? MissionUi.Orange : MissionUi.Green, skipped ? FontAwesomeIcon.Ban : FontAwesomeIcon.Check);
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip(skipped ? "It's unique and you already have it, so this one gets skipped"
                : "You've unlocked this already. It still buys it, in case you want to sell it");
        ImGui.SameLine();
    }

    private static void Add(uint itemId)
    {
        if (C.CosmoShopping.ContainsKey(itemId))
            return;

        C.CosmoShopping[itemId] = new() { BuyAmount = 1 };
        (Shop_Cosmocredits.Shop_MountsCards.ContainsKey(itemId) ? C.CosmoShoppingOrder_Gear : C.CosmoShoppingOrder).Add(itemId);
        C.Save();
    }

    private static void Remove(uint itemId)
    {
        C.CosmoShopping.Remove(itemId);
        C.CosmoShoppingOrder.Remove(itemId);
        C.CosmoShoppingOrder_Gear.Remove(itemId);
        C.Save();
    }

    #endregion

    #region Shop

    private static void DrawShop(Vector2 size)
    {
        using var child = ImRaii.Child("##Shop", size, true);
        if (!child.Success)
            return;

        Theme_Colors.HeaderText("Shop");
        ImGui.SetNextItemWidth(-1f);
        ImGui.InputTextWithHint("##ShopSearch", "Search...", ref Search, 64);
        Spending.KindChips(ref Kind, Kinds);
        ImGui.Checkbox("Hide what I've already unlocked", ref HideUnlocked);

        using var table = ImRaii.Table("##ShopItems", 4, ImGuiTableFlags.SizingFixedFit | ImGuiTableFlags.ScrollY | ImGuiTableFlags.RowBg | ImGuiTableFlags.NoSavedSettings,
            new Vector2(0, MathF.Max(ImGui.GetContentRegionAvail().Y, 160f * ImGuiHelpers.GlobalScale)));
        if (!table.Success)
            return;
        ImGui.TableSetupColumn("##Add");
        ImGui.TableSetupColumn("##Name", ImGuiTableColumnFlags.WidthStretch);
        ImGui.TableSetupColumn("##Unlocked");
        ImGui.TableSetupColumn("##Cost");

        var any = false;
        foreach (var (itemId, info) in Shop_Cosmocredits.Shop_MountsCards.Concat(Shop_Cosmocredits.Shop_MateriaDye))
        {
            if ((Kind != null && info.Kind != Kind)
                || (Search.Length > 0 && !Spending.ItemName(itemId).Contains(Search.Trim(), StringComparison.OrdinalIgnoreCase))
                || (HideUnlocked && Spending.Unlocked(itemId) == true))
                continue;

            any = true;
            using var id = ImRaii.PushId((int)itemId);
            ImGui.TableNextRow();

            ImGui.TableNextColumn();
            var added = C.CosmoShopping.ContainsKey(itemId);
            if (MissionUi.AddButton("##add", ImGui.GetFrameHeight(), added, added ? "On your list, click to take it off" : "Add it to your list"))
            {
                if (added)
                    Remove(itemId);
                else
                    Add(itemId);
            }

            ImGui.TableNextColumn();
            Spending.ItemIcon(itemId);
            ImGui.AlignTextToFramePadding();
            ImGui.TextUnformatted(Spending.ItemName(itemId));
            if (ImGui.IsItemHovered())
                ImGui.SetTooltip(Spending.ItemName(itemId));

            ImGui.TableNextColumn();
            if (Spending.Unlocked(itemId) == true)
            {
                ImGui.AlignTextToFramePadding();
                IceGui.Icon(MissionUi.Green, FontAwesomeIcon.Check);
                if (ImGui.IsItemHovered())
                    ImGui.SetTooltip(Shop_Cosmocredits.IsUnique(itemId) ? "Unlocked, and you can't get a second one" : "Unlocked");
            }

            ImGui.TableNextColumn();
            ImGui.AlignTextToFramePadding();
            ImGui.TextUnformatted($"{info.Cost:N0}");
        }

        if (!any)
        {
            ImGui.TableNextRow();
            ImGui.TableSetColumnIndex(1);
            ImGui.TextDisabled("Nothing matches that");
        }
    }

    #endregion
}
