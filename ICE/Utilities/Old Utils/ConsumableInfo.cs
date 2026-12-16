using FFXIVClientStructs.FFXIV.Client.Game;
using Lumina.Excel.Sheets;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace ICE.Utilities
{
    internal unsafe class ConsumableInfo
    {
        internal static (uint Id, string Name)[] GatherFood;
        internal static (uint Id, string Name)[] CrafterFood;
        internal static (uint Id, string Name)[] Pots;
        internal static (uint Id, string Name)[] Manuals;
        internal static (uint Id, string Name)[] SquadronManuals;

        internal static void Init()
        {
            // One pass over the Item sheet instead of five. Lumina-only, so this runs on the background loader.
            var gatherFood = new List<(uint, string)>();
            var crafterFood = new List<(uint, string)>();
            var pots = new List<(uint, string)>();
            var manuals = new List<(uint, string)>();
            var squadronManuals = new List<(uint, string)>();

            foreach (var item in Svc.Data.GetExcelSheet<Item>())
            {
                if (IsGatherFood(item)) gatherFood.Add((item.RowId, item.Name.ToString()));
                if (IsCraftersFood(item)) crafterFood.Add((item.RowId, item.Name.ToString()));
                if (IsCraftersPot(item)) pots.Add((item.RowId, item.Name.ToString()));
                if (IsManual(item)) manuals.Add((item.RowId, item.Name.ToString()));
                if (IsSquadronManual(item)) squadronManuals.Add((item.RowId, item.Name.ToString()));
            }

            GatherFood = gatherFood.ToArray();
            CrafterFood = crafterFood.ToArray();
            Pots = pots.ToArray();
            Manuals = manuals.ToArray();
            SquadronManuals = squadronManuals.ToArray();
        }

        internal static ItemFood? GetItemConsumableProperties(Item item, bool hq)
        {
            if (!item.ItemAction.IsValid)
                return null;
            var action = item.ItemAction.Value;
            var actionParams = hq ? action.DataHQ : action.Data; // [0] = status, [1] = extra == ItemFood row, [2] = duration
            if (actionParams[0] is not 48 and not 49)
                return null; // not 'well fed' or 'medicated'
            return Svc.Data.GetExcelSheet<ItemFood>()?.GetRow(actionParams[1]);
        }
        internal static bool IsGatherFood(Item item)
        {
            if (item.ItemUICategory.RowId != 46)
                return false; // not a 'meal'
            var consumable = GetItemConsumableProperties(item, false);
            return consumable != null && consumable.Value.Params.Any(p => p.BaseParam.RowId is 10 or 72 or 73); // gp/gathering/perception
        }
        internal static bool IsCraftersFood(Item item)
        {
            if (item.ItemUICategory.RowId != 46)
                return false; // not a 'meal'
            var consumable = GetItemConsumableProperties(item, false);
            return consumable != null && consumable.Value.Params.Any(p => p.BaseParam.RowId is 11 or 70 or 71); // cp/craftsmanship/control
        }
        internal static bool IsCraftersPot(Item item)
        {
            if (item.ItemUICategory.RowId != 44)
                return false; // not a 'medicine'
            var consumable = GetItemConsumableProperties(item, false);
            return consumable != null && consumable.Value.Params.Any(p => p.BaseParam.RowId is 11 or 70 or 71 or 69 or 68); // cp/craftsmanship/control/increased spiritbond/reduced durability loss
        }
        internal static bool IsManual(Item item)
        {
            if (item.ItemUICategory.RowId != 63)
                return false; // not 'other'
            if (!item.ItemAction.IsValid)
                return false;
            var action = item.ItemAction.Value;
            return action.Action.RowId == 816 && action.Data[0] is 300 or 301 or 1751 or 5329;
        }
        internal static bool IsSquadronManual(Item item)
        {
            if (item.ItemUICategory.RowId != 63)
                return false; // not 'other'
            if (!item.ItemAction.IsValid)
                return false;
            var action = item.ItemAction.Value;
            return action.Action.RowId == 816 && action.Data[0] is 2291 or 2292 or 2293 or 2294;
        }
    }
}
