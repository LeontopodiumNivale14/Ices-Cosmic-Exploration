using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Component.GUI;
using ICE.ExtraUtil;
using ICE.Utilities.Cosmic_Helper;
using ICE.Utility_Ex;
using InteropGenerator.Runtime.Attributes;
using System.Collections.Generic;
using static ICE.ConfigFiles.Config;

namespace ICE.Scheduler.Tasks
{
    internal static class Task_BuyCosmoItems
    {
        public static void Enqueue()
        {
            P.TaskManager.Enqueue(Credit_PathToVendor, "Pathing to the credit vendor");

            if (CanPurchaseFromShop(C.CosmoShoppingOrder_Gear, Shop_Cosmocredits.Shop_MountsCards))
            {
                P.TaskManager.EnqueueMulti
                    (
                        new(TalkToCreditNPC, "Npc Talk: Cosmogear"),
                        new(() => SelectShop(0), "Selecting Cosmocredit Exchange"),
                        new(BuyGearItems, "Buying items from the vendor"),
                        new(CloseShop, "Closing the shop menu"),
                        new(DelayInsert, "Delaying between next interaction")
                    );
            }

            if (CanPurchaseFromShop(C.CosmoShoppingOrder, Shop_Cosmocredits.Shop_MateriaDye))
            {
                P.TaskManager.EnqueueMulti
                    (
                        new(TalkToCreditNPC, "Npc Talk: Material Exchange"),
                        new(() => SelectShop(1), "Selecting Material Exchange"),
                        new(BuyMaterialItems, "Buying items from the vendor", Utils.TaskConfig),
                        new(CloseShop, "Closing the shop menu")
                    );
            }

            bool tokenExchange = CanExchangeTokens();
            bool mountExchange = CanExchangeMount();

            if (tokenExchange || mountExchange)
            {
                P.TaskManager.EnqueueMulti
                (
                    new(TalkToCreditNPC, "Npc Talk: Material Exchange"),
                    new(() => SelectShop(2), "Selecting Material Exchange"),
                    new(BuyPlanetBoolets, "Buying booklets from the NPC", Utils.TaskConfig),
                    new(CloseExchange, "Closing the exchange window")
                );
            }
        }

        private static bool CanPurchaseFromShop(List<uint> shoppingOrder, Dictionary<uint, Shop_Cosmocredits.ItemInfo> shopData)
        {
            PlayerHelper.GetItemCount(CosmicHelper.CosmoCreditItemId, out var currencyAmount);
            currencyAmount -= C.CosmoKeepAmount;

            foreach (var itemId in shoppingOrder)
            {
                if (!C.CosmoShopping.TryGetValue(itemId, out var item))
                    continue;

                if (!shopData.TryGetValue(itemId, out var shopItem))
                    continue;

                // Check BuyAmount
                if (item.BuyAmount > 0 && currencyAmount >= shopItem.Cost)
                    return true;

                // Check KeepAmount
                PlayerHelper.GetItemCount(itemId, out int currentCount);
                if (item.KeepAmount > currentCount && currencyAmount >= shopItem.Cost)
                    return true;

                // Check KeepBuying
                if (item.KeepBuying && currencyAmount >= shopItem.Cost)
                    return true;
            }

            return false;
        }
        public static bool CanExchangeTokens()
        {
            var territory = Player.Territory.RowId;
            int bookletAmount = 100;
            var bookletBuyAmount = C.BookletBuy_Amount;

            if (MoonRegistery.TokenIds.TryGetValue(territory, out var tokenInfo))
            {
                if (PlayerHelper.GetItemCount(tokenInfo.tokenId, out var tokenCount))
                {
                    return tokenCount >= bookletAmount && tokenCount >= bookletBuyAmount && C.BookletBuy_Enable;
                }
            }

            return false;
        }
        public static bool CanExchangeMount()
        {
            var territory = Player.Territory.RowId;
            int mountAmount = 60;
            var mountBuyAmount = C.PlanetMount_Amount;

            if (MoonRegistery.TokenIds.TryGetValue(territory, out var tokenInfo))
            {
                if (PlayerHelper.GetItemCount(tokenInfo.bookletId, out var bookletCount))
                {
                    return bookletCount >= mountAmount && bookletCount >= mountBuyAmount && C.PlanetMount_Enable;
                }
            }

            return false;
        }
        private static bool? Credit_PathToVendor()
        {
            string handle = "[Task_Credits: PathTo]";
            var zoneId = Player.Territory.RowId;

            if (NpcData.TryGetNpc(Player.Territory.RowId, NpcData.NpcType.Credit, out var npcEntry))
            {
                Vector3 randomPos = NpcData.GetRandomPointInCircle(npcEntry.Location_Circle, 0.5f);
                if (!Task_NavmeshMove.Task_NavTo(randomPos, distance: 6, npcLoc: npcEntry.Location_Npc).Value)
                {
                    if (IceThrottler.Throttle("Repair move message", 1000))
                        IceLogging.Verbose($"Pathing to repair NPC. Current distance: {Player.DistanceTo(npcEntry.Location_Npc)}", handle);
                }
                else
                {
                    IceLogging.Debug("We're close enough to the repair npc! Continuing on", handle);
                    return true;
                }
            }
            else
            {
                if (IceThrottler.Throttle("Error message: NPC", 5000))
                    IceLogging.Error("Hey! We don't have this npc coded yet, which means I forgot bout it, could you let me know\n" +
                                     $"Planet Territory ID: {Player.Territory.RowId}", handle);
            }

            return false;
        }
        private static unsafe bool? TalkToCreditNPC()
        {
            if (GenericHelpers.TryGetAddonMaster<SelectIconString>("SelectIconString", out var iconString) && iconString.IsAddonReady)
            {
                IceLogging.Info("Icon string is visible! Time to shop");
                return true;
            }
            else
            {
                if (NpcData.TryGetNpc(Player.Territory.RowId, NpcData.NpcType.Credit, out var researchInfo))
                {
                    Utils.TryGetObjectByDataId(researchInfo.NpcId, out var researchNpc);
                    if (IceThrottler.Throttle("Interacting with researchingway"))
                    {
                        Utils.TargetgameObject(researchNpc);
                        Utils.InteractWithObject(researchNpc);
                    }

                    if (GenericHelpers.TryGetAddonMaster<AddonMaster.ShopExchangeCurrency>("ShopExchangeCurrency", out var shopExchange) && shopExchange.IsAddonReady)
                    {
                        if (IceThrottler.Throttle("Closing shop menu"))
                        {
                            ChillCore.Automation.Callback.Fire(shopExchange.Base, true, -1);
                        }
                    }
                }
            }

            return false;
        }
        private static bool? SelectShop(int shopSelection)
        {
            // Something to consider here... there's 2 different shops. Probably going to need to add a check to see which one we're going to select because I *-know-* people are going to ask about it >.>
            // For now, just going to support the one shop
            if (GenericHelpers.TryGetAddonMaster<SelectIconString>("SelectIconString", out var iconString) && iconString.IsAddonReady)
            {
                if (IceThrottler.Throttle($"Selecting Shop Selection: {shopSelection}"))
                {
                    var select = iconString.Entries[shopSelection];
                    IceLogging.Debug($"Selecting: {select.Text}");
                    select.Select();
                }
            }
            else if (GenericHelpers.TryGetAddonMaster<ShopExchangeItem>(out var shopItem) && shopItem.IsAddonReady)
            {
                return true;
            }
            else if (GenericHelpers.TryGetAddonMaster<AddonMaster.ShopExchangeCurrency>("ShopExchangeCurrency", out var shopExchange) && shopExchange.IsAddonReady)
            {
                return true;
            }

            return false;
        }
        private static unsafe bool? CloseShop()
        {
            if (GenericHelpers.TryGetAddonByName<AtkUnitBase>("ShopExchangeCurrency", out var shopAddon) && shopAddon->IsReady)
            {
                if (IceThrottler.Throttle("Close Shop"))
                    shopAddon->Close(true);
                return false;
            }
            else
                return true;
        }
        private static unsafe bool? CloseExchange()
        {
            if (GenericHelpers.TryGetAddonByName<AtkUnitBase>("ShopExchangeItem", out var shopExchange) && shopExchange->IsReady)
            {
                if (IceThrottler.Throttle("Close Shop"))
                    shopExchange->Close(true);
                return false;
            }
            else
                return true;
        }

        private static int delay = 0;
        private static bool? DelayInsert()
        {
            if (delay > 1)
            {
                delay = 0;
                return true;
            }
            else
            {
                if (IceFrameThrottler.Throttle("Throttling the frames", 16))
                {
                    delay += 1;
                }
            }
            return false;
        }

        private static int BuyAmount = 0;
        private static int KeepAmount = 0;

        private static uint previousItemId = 0;
        private static int previousItemCount = -1;

        private static unsafe bool? BuyGearItems()
        {
            string tag = "Shopping: Gear Items";

            bool TryPurchaseGearItem(AddonMaster.ShopExchangeCurrency shopExchange, uint amountAvailable, bool singleBuy = false, bool keepAmount = false, bool keepBuying = false)
            {
                if (previousItemId != 0 && singleBuy)
                {
                    if (C.CosmoShopping.TryGetValue(previousItemId, out var config))
                    {
                        // We have an item that we're expecting to change +1, so we're going to check that
                        if (PlayerHelper.GetItemCount(previousItemId, out var currentCount))
                        {
                            if (IceThrottler.Throttle($"Item Check Count Log {previousItemId}", 1000))
                            {
                                IceLogging.Verbose($"Checking itemId: {previousItemId}. Last Count: {previousItemCount}", tag);
                            }
                            if (previousItemCount < currentCount)
                            {
                                IceLogging.Verbose("We got an increase in the current count. Time to update the shopping list", tag);
                                if (config.BuyAmount != 0 && singleBuy)
                                {
                                    config.BuyAmount -= 1;
                                    if (config.BuyAmount < 0)
                                        config.BuyAmount = 0;
                                    C.Save();
                                }
                                previousItemId = 0;
                                previousItemCount = -1;
                                IceLogging.Verbose("All Need to keep stuff is reset", tag);
                            }

                            return true;
                        }
                        else
                        {
                            if (IceThrottler.Throttle($"Warning itemID not found: {previousItemId}"))
                                IceLogging.Error($"Hey! {previousItemId} wasn't found... which shouldn't be the case", tag);

                            return false;
                        }
                    }
                    else
                    {
                        IceLogging.Error("Somehow... we're here? Which means something got pulled from the config wrong... We shouldn't be, so we're just going to reset everything/not change values");
                        previousItemId = 0;
                        previousItemCount = -1;
                        return true;
                    }
                }

                foreach (var itemId in C.CosmoShoppingOrder_Gear)
                {
                    if (C.CosmoShopping.TryGetValue(itemId, out var config))
                    {
                        PlayerHelper.GetItemCount(itemId, out var currentCount);
                        var itemInfo = Shop_Cosmocredits.Shop_MountsCards[itemId];

                        IceLogging.Debug($"Checking for ItemID: {itemId} {itemInfo.Name}", tag);

                        var shopItem = shopExchange.BasicShopItems.Where(x => Shop_Cosmocredits.Shop_MountsCards.ContainsKey(x.ItemId));
                        if (shopItem == null)
                        {
                            if (Shop_Cosmocredits.Shop_MountsCards.TryGetValue(itemId, out var shopInfo))
                            {
                                if (IceThrottler.Throttle("Callback fire"))
                                    ChillCore.Automation.Callback.Fire(shopExchange.Base, true, 4, -1, 1, 3);

                                IceLogging.Verbose("Selecting tab for item", tag);

                                return true;
                            }
                        }

                        IceLogging.Verbose("On the correct tab, so we're going to see bout buying an item", tag);

                        var maxAfordable = (int)(amountAvailable / itemInfo.Cost);
                        if (maxAfordable == 0)
                        {
                            IceLogging.Verbose($"Skipping: {itemId} due to not being able to buy amount: {maxAfordable} | Current Amount: {currentCount}", tag);
                            continue;
                        }

                        bool buyItem = false;

                        if (singleBuy && config.BuyAmount != 0)
                            buyItem = true;
                        else if (config.KeepAmount != 0 && currentCount < config.KeepAmount && keepAmount)
                            buyItem = true;
                        else if (config.KeepBuying && keepBuying)
                            buyItem = true;

                        IceLogging.Debug($"Buy Check: {buyItem} | Single Buy: {singleBuy} | Keep Amount: {keepAmount} | Keep Buying: {keepBuying}", tag);

                        if (buyItem)
                        {
                            if (IceThrottler.Throttle("Selecting item", 500))
                            {
                                ChillCore.Automation.Callback.Fire(shopExchange.Base, true, 0, itemInfo.Index);
                                previousItemId = itemId;
                                previousItemCount = currentCount;
                            }

                            return true;
                        }
                    }
                    else
                    {
                        IceLogging.Error($"No item exist in the gear shop: {itemId}", tag);
                    }
                }

                return false;
            }

            if (GenericHelpers.TryGetAddonMaster<SelectYesno>("SelectYesno", out var YesNo) && YesNo.IsAddonReady)
            {
                if (IceThrottler.Throttle("SelectYesNo"))
                    YesNo.Yes();
            }
            else if (GenericHelpers.TryGetAddonMaster<AddonMaster.ShopExchangeCurrency>("ShopExchangeCurrency", out var shopExchange) && shopExchange.IsAddonReady)
            {
                var currencyAmount = shopExchange.CurrencyAmount - (uint)C.CosmoKeepAmount;

                if (TryPurchaseGearItem(shopExchange, currencyAmount, singleBuy: true))
                    return false;

                if (TryPurchaseGearItem(shopExchange, currencyAmount, keepAmount: true))
                    return false;

                if (TryPurchaseGearItem(shopExchange, currencyAmount, keepBuying: true))
                    return false;

                IceLogging.Debug("Gear shop is finished, continuing", tag);
                return true;
            }

            return false;
        }
        private static uint ItemId = 0;
        private static bool? BuyMaterialItems()
        {
            bool TryPurchaseMaterialItem(AddonMaster.ShopExchangeCurrency shopExchange, uint currencyAmount, Func<CosmoShoppingList, uint, int> getTargetAmount, Action<int> setAmount)
            {
                foreach (var itemId in C.CosmoShoppingOrder)
                {
                    if (!C.CosmoShopping.TryGetValue(itemId, out var item))
                        continue;

                    int targetAmount = getTargetAmount(item, itemId);
                    if (targetAmount <= 0)
                        continue;

                    var shopExchangeItem = shopExchange.BasicShopItems.FirstOrDefault(x => x.ItemId == itemId);
                    if (shopExchangeItem == null)
                        continue;

                    int maxAffordable = (int)(currencyAmount / shopExchangeItem.CostAmount);
                    if (maxAffordable <= 0)
                        continue;

                    int buyAmount = Math.Min(maxAffordable, targetAmount);
                    if (buyAmount > 99) buyAmount = 99;

                    if (IceThrottler.Throttle("Selecting Item to Buy"))
                    {
                        shopExchangeItem.Select(buyAmount);
                        setAmount(buyAmount);
                        ItemId = itemId;
                    }
                    return true;
                }
                return false;
            }

            if (GenericHelpers.TryGetAddonMaster<SelectYesno>("SelectYesno", out var YesNo) && YesNo.IsAddonReady)
            {
                if (IceThrottler.Throttle("Buy Item", 500))
                {
                    YesNo.Yes();
                    if (BuyAmount != 0)
                    {
                        if (C.CosmoShopping.TryGetValue(ItemId, out var config))
                        {
                            config.BuyAmount -= BuyAmount;
                            if (config.BuyAmount <= 0)
                                config.BuyAmount = 0;
                            C.Save();
                        }
                        BuyAmount = 0;
                        KeepAmount = 0;
                    }
                }
            }
            else if (GenericHelpers.TryGetAddonMaster<AddonMaster.ShopExchangeCurrency>("ShopExchangeCurrency", out var shopExchange) && shopExchange.IsAddonReady)
            {
                var currencyAmount = shopExchange.CurrencyAmount - (uint)C.CosmoKeepAmount;

                // Then try KeepAmount (accounting for what player already has)
                if (TryPurchaseMaterialItem(shopExchange, currencyAmount,
                    (item, itemId) =>
                    {
                        PlayerHelper.GetItemCount(itemId, out int currentCount);
                        return Math.Max(0, item.KeepAmount - currentCount);
                    },
                    (amount) => KeepAmount = amount))
                    return false;

                // Try BuyAmount first
                if (TryPurchaseMaterialItem(shopExchange, currencyAmount,
                    (item, itemId) => item.BuyAmount,
                    (amount) => BuyAmount = amount))
                    return false;

                // Finally try KeepBuying (buy max affordable)
                if (TryPurchaseMaterialItem(shopExchange, currencyAmount,
                    (item, itemId) => item.KeepBuying ? int.MaxValue : 0,
                    (amount) => KeepAmount = amount))
                    return false;

                return true;
            }

            return false;
        }

        private static int Counter = 0;
        private static bool WaitCounter = false;
        private static bool NeedsMergeCheck = true;

        public static bool? BuyPlanetBoolets()
        {
            string tag = "Shop Exchange: Planet Booklets";

            var territory = Player.Territory.RowId;
            if (MoonRegistery.TokenIds.TryGetValue(territory, out var tokenInfo) 
                && PlayerHelper.GetItemCount(tokenInfo.tokenId, out var tokenCount))
            {
                if (GenericHelpers.TryGetAddonMaster<AddonMaster.Request>(out var request) && request.IsAddonReady)
                {
                    if (IceThrottler.Throttle("Request attempt"))
                    {
                        IceLogging.Verbose("Attempting to turnin request", tag);
                    }
                }
                else if (GenericHelpers.TryGetAddonMaster<SelectYesno>("SelectYesno", out var YesNo) && YesNo.IsAddonReady)
                {
                    if (IceThrottler.Throttle("Buy Item", 500))
                    {
                        YesNo.Yes();
                    }
                }
                else if (WaitCounter)
                {
                    if (IceThrottler.Throttle("Waiting for counter to count"))
                    {
                        Counter += 1;
                    }
                    if (Counter > 3)
                    {
                        WaitCounter = false;
                        Counter = 0;
                    }

                    return false;
                }
                else if (GenericHelpers.TryGetAddonMaster<AddonMaster.ShopExchangeItemDialog>(out var shopExchangeDialog) && shopExchangeDialog.IsAddonReady)
                {
                    if (IceThrottler.Throttle("Buy Item", 500))
                    {
                        IceLogging.Verbose("Buying the item");
                        shopExchangeDialog.Exchange();
                        WaitCounter = true;
                    }
                }
                else if (GenericHelpers.TryGetAddonMaster<ShopExchangeItem>(out var shopExchange) && shopExchange.IsAddonReady)
                {
                    if (IceThrottler.Throttle($"Token Report"))
                        IceLogging.Verbose($"Current Token Count: {tokenCount}");

                    if (tokenCount >= 100)
                    {
                        if (NeedsMergeCheck)
                        {
                            if (IceThrottler.Throttle("Merging items", 1000))
                            {
                                if (MergeItems())
                                {
                                    IceLogging.Verbose("Merged split stacks, will re-check next pass", tag);
                                }
                                else
                                {
                                    NeedsMergeCheck = false;
                                    IceLogging.Verbose("Inventory confirmed clean, proceeding to buy", tag);
                                }
                            }

                            return false; // not going to buy until the merge check is completed here. Safety and preventing soft locks...
                        }

                        int maxExchange = 9;
                        var bookletShop = shopExchange.ItemInfo.Where(x => x.ItemId == tokenInfo.bookletId).FirstOrDefault();
                        if (bookletShop != null)
                        {
                            long buyAmountLong = tokenCount / bookletShop.ExchangeItems[0].RequiredAmount;
                            int buyAmount = (int)Math.Min(maxExchange, buyAmountLong);

                            if (buyAmount != 0)
                            {
                                if (IceThrottler.Throttle("Selecting the item"))
                                {
                                    IceLogging.Verbose($"Going to buy: {buyAmount} of booklets");
                                    bookletShop.Select(buyAmount);
                                    NeedsMergeCheck = true; // re-check before the *next* buy, since this purchase will add new stacks
                                }
                            }
                            else
                            {
                                IceLogging.Verbose("We have reached the end of buying tokens, exiting out of the process", tag);
                                if (CanExchangeMount())
                                    P.TaskManager.Insert(BuyPlanetMount, "Buying Planet Mount");
                                return true;
                            }
                        }
                    }
                    else
                    {
                        IceLogging.Verbose("We've reached the limit of buying booklets, going to exit out", tag);
                        if (CanExchangeMount())
                            P.TaskManager.Insert(BuyPlanetMount, "Buying Planet Mount");
                        return true;
                    }
                }
            }

            return false;
        }
        public static bool? BuyPlanetMount()
        {
            string tag = "Shop Exchange: Planet Mount";

            var territory = Player.Territory.RowId;
            if (MoonRegistery.TokenIds.TryGetValue(territory, out var tokenInfo)
                && PlayerHelper.GetItemCount(tokenInfo.bookletId, out var mountCount))
            {
                if (GenericHelpers.TryGetAddonMaster<AddonMaster.Request>(out var request) && request.IsAddonReady)
                {
                    if (IceThrottler.Throttle("Request attempt"))
                    {
                        IceLogging.Verbose("Attempting to turnin request", tag);
                    }
                }
                else if (GenericHelpers.TryGetAddonMaster<SelectYesno>("SelectYesno", out var YesNo) && YesNo.IsAddonReady)
                {
                    if (IceThrottler.Throttle("Buy Item", 500))
                    {
                        YesNo.Yes();
                    }
                }
                else if (WaitCounter)
                {
                    if (IceThrottler.Throttle("Waiting for counter to count"))
                    {
                        Counter += 1;
                    }
                    if (Counter > 3)
                    {
                        WaitCounter = false;
                        Counter = 0;
                    }

                    return false;
                }
                else if (GenericHelpers.TryGetAddonMaster<AddonMaster.ShopExchangeItemDialog>(out var shopExchangeDialog) && shopExchangeDialog.IsAddonReady)
                {
                    if (IceThrottler.Throttle("Buy Item", 500))
                    {
                        IceLogging.Verbose("Buying the item");
                        shopExchangeDialog.Exchange();
                        WaitCounter = true;
                    }
                }
                else if (GenericHelpers.TryGetAddonMaster<ShopExchangeItem>(out var shopExchange) && shopExchange.IsAddonReady)
                {
                    if (IceThrottler.Throttle($"Token Report"))
                        IceLogging.Verbose($"Current Token Count: {mountCount}");

                    if (mountCount >= 60)
                    {
                        int maxExchange = 1;

                        var mountShop = shopExchange.ItemInfo.Where(x => x.ItemId == tokenInfo.mountId).FirstOrDefault();
                        if (mountShop != null)
                        {
                            long buyAmountLong = mountCount / mountShop.ExchangeItems[0].RequiredAmount;
                            int buyAmount = (int)Math.Min(maxExchange, buyAmountLong);

                            if (IceThrottler.Throttle("Merging items", 1000))
                            {
                                MergeItems();
                            }

                            if (buyAmount != 0)
                            {
                                if (IceThrottler.Throttle("Selecting the item"))
                                {
                                    IceLogging.Verbose($"Going to buy: {buyAmount} of booklets");
                                    mountShop.Select(buyAmount);
                                }
                            }
                            else
                            {
                                IceLogging.Verbose("We have reached the end of buying tokens, exiting out of the process", tag);
                                return true;
                            }
                        }
                    }
                    else
                    {
                        IceLogging.Verbose("We've reached the limit of buying booklets, going to exit out", tag);
                        return true;
                    }
                }
            }

            return false;
        }
        public static bool CanPurchaseAnyItem()
        {
            // Get current currency amount (you'll need to determine how to get this without the shop window)

            PlayerHelper.GetItemCount(CosmicHelper.CosmoCreditItemId, out var currencyAmount);
            currencyAmount -= C.CosmoKeepAmount;

            // Try BuyAmount first
            if (CanPurchaseItem(currencyAmount,
                (item, itemId) => item.BuyAmount))
                return true;

            // Then try KeepAmount (accounting for what player already has)
            if (CanPurchaseItem(currencyAmount,
                (item, itemId) =>
                {
                    PlayerHelper.GetItemCount(itemId, out int currentCount);
                    return Math.Max(0, item.KeepAmount - currentCount);
                }))
                return true;

            // Finally try KeepBuying (buy max affordable)
            if (CanPurchaseItem(currencyAmount,
                (item, itemId) => item.KeepBuying ? int.MaxValue : 0))
                return true;

            // Nothing can be purchased
            return false;
        }
        private static bool CanPurchaseItem(int currencyAmount, Func<CosmoShoppingList, uint, int> getTargetAmount)
        {
            foreach (var GearItemId in C.CosmoShoppingOrder_Gear)
            {
                if (!C.CosmoShopping.TryGetValue(GearItemId, out var item))
                    continue;

                int targetAmount = getTargetAmount(item, GearItemId);
                if (targetAmount <= 0)
                    continue;

                // Check if item exists in the cosmocredit shop dictionary
                if (!Shop_Cosmocredits.Shop_MountsCards.TryGetValue(GearItemId, out var shopItem))
                    continue;

                int maxAffordable = (int)(currencyAmount / shopItem.Cost);
                if (maxAffordable <= 0)
                    continue;

                // We can afford to buy at least one of this item
                return true;
            }

            foreach (var itemId in C.CosmoShoppingOrder)
            {
                if (!C.CosmoShopping.TryGetValue(itemId, out var item))
                    continue;

                int targetAmount = getTargetAmount(item, itemId);
                if (targetAmount <= 0)
                    continue;

                // Check if item exists in the cosmocredit shop dictionary
                if (!Shop_Cosmocredits.Shop_MateriaDye.TryGetValue(itemId, out var shopItem))
                    continue;

                int maxAffordable = (int)(currencyAmount / shopItem.Cost);
                if (maxAffordable <= 0)
                    continue;

                // We can afford to buy at least one of this item
                return true;
            }
            return false;
        }
        public static unsafe bool MergeItems()
        {
            var inv = InventoryManager.Instance();

            var incompleteStacks = InventoryType.Bags
                .SelectMany(container => inv->GetItems(container))
                .Where(handle => handle.ItemId != 0
                    && !handle.IsCollectible
                    && handle.ItemLocation != null
                    && handle.ItemLocation.GetInventoryItem() != null
                    && handle.ItemLocation.GetInventoryItem()->Quantity < handle.GameData()?.StackSize)
                .GroupBy(handle => new { handle.ItemId, handle.IsHighQuality })
                .Where(group => group.Count() > 1)
                .ToList();

            if (incompleteStacks.Count == 0)
                return false; // nothing to do, inventory already clean

            foreach (var group in incompleteStacks)
            {
                var firstSlot = group.First();
                if (firstSlot.ItemLocation == null) continue;

                var destItem = firstSlot.ItemLocation.GetInventoryItem();
                if (destItem == null) continue;

                var stackSize = firstSlot.GameData()?.StackSize ?? uint.MaxValue;
                var destQty = destItem->Quantity;

                foreach (var slot in group.Skip(1))
                {
                    if (slot.ItemLocation == null || destQty >= stackSize) continue;

                    var srcItem = slot.ItemLocation.GetInventoryItem();
                    if (srcItem == null) continue;

                    inv->MoveItemSlot(slot.ItemLocation.Container, slot.ItemLocation.Slot,
                        firstSlot.ItemLocation.Container, firstSlot.ItemLocation.Slot, true);

                    destQty += srcItem->Quantity;
                }
            }

            return true; // we queued moves this pass
        }
    }
}
