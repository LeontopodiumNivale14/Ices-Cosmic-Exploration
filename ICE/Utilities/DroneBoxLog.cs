using FFXIVClientStructs.FFXIV.Client.Game;
using ICE.Utilities.Cosmic_Helper;
using ICE.Utility_Ex;
using System.Collections.Generic;
using static ICE.ConfigFiles.Config;

namespace ICE.Utilities;

/// <summary>
/// Counts the drone boxes: how many you've bought, how many ICE opened, and what the artifacts gave you. <br></br>
/// The game doesn't tell us any of that, so it goes by how your inventory changes around it
/// </summary>
internal static class DroneBoxLog
{
    private static readonly InventoryType[] LootBags =
    [
        InventoryType.Inventory1, InventoryType.Inventory2, InventoryType.Inventory3, InventoryType.Inventory4,
        InventoryType.Crystals, InventoryType.Currency, InventoryType.KeyItems,
    ];

    // The items can show up a little bit after the artifact is gone
    private const long LootDelay = 2000;

    private static uint planet;
    private static int lastBoxes = -1;
    private static long openingUntil;
    private static long shopUntil;

    private static uint lootPlanet;
    private static Dictionary<uint, int>? before;
    private static long lootAt;
    private static long lootUntil;

    /// <summary>Null = nothing got counted yet</summary>
    public static DroneBoxStats? Get(uint territory) => C.Cosmodrone_Stats.GetValueOrDefault(territory);

    public static void Reset(uint territory)
    {
        C.Cosmodrone_Stats.Remove(territory);
        C.Save();
    }

    /// <summary>Right before we use a box</summary>
    public static void Opening() => openingUntil = Environment.TickCount64 + 30_000;

    /// <summary>Right before we interact with the artifact. Fine to call this every time that it tries</summary>
    public static void Looting()
    {
        if (before != null && lootAt == 0)
            return;

        FinishLoot(); // In case the last one was still waiting on its items
        lootPlanet = Player.Territory.RowId;
        before = Snapshot();
        lootUntil = Environment.TickCount64 + 60_000;
    }

    /// <summary>The artifact is gone, so whatever we get now came from it</summary>
    public static void Looted()
    {
        if (before != null && lootAt == 0)
            lootAt = Environment.TickCount64 + LootDelay;
    }

    /// <summary>Every tick while you're on a planet</summary>
    public static void Tick()
    {
        var now = Environment.TickCount64;
        if (before != null)
        {
            if (lootAt != 0 && now >= lootAt)
                FinishLoot();
            else if (lootAt == 0 && now > lootUntil)
                before = null; // Never got to it, so no idea where the items since then came from
        }

        var territory = Player.Territory.RowId;
        if (!MoonRegistery.TryGetDronebit(territory, out var dronebit) || !PlayerHelper.IsScreenReady()
            || !PlayerHelper.GetItemCount(dronebit.boxId, out var boxes))
        {
            lastBoxes = -1;
            return;
        }

        // The last ones can show up right after you closed the shop
        if (AddonHelper.IsAddonActive("ShopExchangeCurrency"))
            shopUntil = now + 2000;

        var change = boxes - lastBoxes;
        var first = lastBoxes < 0 || planet != territory;
        planet = territory;
        lastBoxes = boxes;
        if (first || change == 0)
            return;

        // Getting some out of a retainer or selling them doesn't count
        if (change > 0 && now < shopUntil)
        {
            GetOrAdd(territory).Bought += change;
            C.SaveDebounced();
        }
        else if (change < 0 && now < openingUntil)
        {
            openingUntil = 0;
            GetOrAdd(territory).Opened -= change;
            C.SaveDebounced();
        }
    }

    private static void FinishLoot()
    {
        if (before == null || lootAt == 0)
            return;

        var stats = GetOrAdd(lootPlanet);
        stats.Looted++;
        foreach (var (itemId, count) in Snapshot())
        {
            var gained = count - before.GetValueOrDefault(itemId);
            if (gained > 0)
                stats.Loot[itemId] = stats.Loot.GetValueOrDefault(itemId) + gained;
        }

        before = null;
        lootAt = 0;
        C.SaveDebounced();
    }

    private static DroneBoxStats GetOrAdd(uint territory)
    {
        if (!C.Cosmodrone_Stats.TryGetValue(territory, out var stats))
            C.Cosmodrone_Stats[territory] = stats = new() { Since = DateTime.UtcNow };
        return stats;
    }

    private static unsafe Dictionary<uint, int> Snapshot()
    {
        var items = new Dictionary<uint, int>();
        var manager = InventoryManager.Instance();
        if (manager == null)
            return items;

        foreach (var bag in LootBags)
        {
            var container = manager->GetInventoryContainer(bag);
            if (container == null)
                continue;

            for (var i = 0; i < container->Size; i++)
            {
                var slot = container->GetInventorySlot(i);
                if (slot != null && slot->ItemId != 0)
                    items[slot->ItemId] = items.GetValueOrDefault(slot->ItemId) + (int)slot->Quantity;
            }
        }

        // Not all of the cosmic currencies are in those bags
        Currency(CosmicHelper.CosmoCreditItemId);
        foreach (var moon in MoonRegistery.All)
        {
            Currency(moon.PlanetCreditItemId);
            if (moon.DronebitCreditId is { } bits)
                Currency(bits);
        }
        return items;

        void Currency(uint itemId)
        {
            if (PlayerHelper.GetItemCount(itemId, out var count))
                items[itemId] = count;
        }
    }
}
