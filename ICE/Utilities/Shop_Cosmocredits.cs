using ICE.Utility_Ex.Sheets;
using System.Collections.Generic;

namespace ICE.Utilities;

/// <summary>What kind of thing it is, only used to filter the shop on the Spending page</summary>
public enum ShopKind { Gear, Mount, Card, Cosmetic, Orchestrion, Housing, Item, Dye, Materia }

public class Shop_Cosmocredits
{
    /// <summary>Unique = the game only lets you have a single one of it (it's the Unique tag on the item itself, so there's no list to keep up)</summary>
    public static bool IsUnique(uint itemId)
        => ExcelHelper.ItemSheet != null && ExcelHelper.ItemSheet.TryGetRow(itemId, out var item) && item.IsUnique;

    /// <summary>
    /// False if it's unique, and you either have it on you or used it already. <br></br>
    /// Everything else can always be bought again, even if you unlocked it (you can still sell those)
    /// </summary>
    public static bool CanBuyAgain(uint itemId)
    {
        if (!IsUnique(itemId))
            return true;

        PlayerHelper.GetItemCount(itemId, out var count);
        if (count > 0)
            return false;

        var item = ExcelHelper.ItemSheet!.GetRow(itemId);
        return !UnlockState.IsItemUnlockable(item) || !UnlockState.IsItemUnlocked(item);
    }

    public static Dictionary<uint, ItemInfo> Shop_MountsCards = new()
    {
        #region Armor

        [47929] = new ItemInfo
        {
            Name = "Star Crew Jacket",
            Cost = 8400,
            Tab = 1,
            Index = 14,
        },
        [47930] = new ItemInfo
        {
            Name = "Star Crew Gloves",
            Cost = 4800,
            Tab = 1,
            Index = 15,
        },
        [47931] = new ItemInfo
        {
            Name = "Star Crew Trousers",
            Cost = 7200,
            Tab = 1,
            Index = 16,
        },
        [47932] = new ItemInfo
        {
            Name = "Star Crew Boots",
            Cost = 4800,
            Tab = 1,
            Index = 17,
        },
        [47279] = new ItemInfo
        {
            Name = "Star Captain Hat",
            Cost = 4800,
            Tab = 1,
            Index = 21,
        },
        [47280] = new ItemInfo
        {
            Name = "Star Captain Coat",
            Cost = 8400,
            Tab = 1,
            Index = 22,
        },
        [47281] = new ItemInfo
        {
            Name = "Star Captain Gloves",
            Cost = 4800,
            Tab = 1,
            Index = 23,
        },
        [47282] = new ItemInfo
        {
            Name = "Star Captain Trousers",
            Cost = 7200,
            Tab = 1,
            Index = 24,
        },
        [47283] = new ItemInfo
        {
            Name = "Star Captain Boots",
            Cost = 4800,
            Tab = 1,
            Index = 25,
        },
        [50303] = new ItemInfo
        {
            Name = "Star Admiral's Helm",
            Cost = 4800,
            Tab = 1,
            Index = 31,
        },
        [50304] = new ItemInfo
        {
            Name = "Star Admiral's Coat",
            Cost = 8400,
            Tab = 1,
            Index = 32,
        },
        [50305] = new ItemInfo
        {
            Name = "Star Admiral's Gloves",
            Cost = 4800,
            Tab = 1,
            Index = 33,
        },
        [50306] = new ItemInfo
        {
            Name = "Star Admiral's Trousers",
            Cost = 7200,
            Tab = 1,
            Index = 34,
        },
        [50307] = new ItemInfo
        {
            Name = "Star Admiral's Boots",
            Cost = 4800,
            Tab = 1,
            Index = 35,
        },
        [52418] = new ItemInfo
        {
            Name = "Cosmic Explorer's Cap",
            Cost = 4800,
            Tab = 1,
            Index = 37,
        },
        [52419] = new ItemInfo
        {
            Name = "Cosmic Explorer's Jacket",
            Cost = 8400,
            Tab = 1,
            Index = 38,
        },
        [52420] = new ItemInfo
        {
            Name = "Cosmic Explorer's Halfgloves",
            Cost = 4800,
            Tab = 1,
            Index = 39,
        },
        [52421] = new ItemInfo
        {
            Name = "Cosmic Explorer's Slops",
            Cost = 7200,
            Tab = 1,
            Index = 40,
        },
        [52423] = new ItemInfo
        {
            Name = "Cosmic Explorer's Tights",
            Cost = 7200,
            Tab = 1,
            Index = 41,
        },
        [52422] = new ItemInfo
        {
            Name = "Cosmic Explorer's Boots",
            Cost = 4800,
            Tab = 1,
            Index = 42,
        },

        #endregion

        #region Mounts/Cards/Housing

        [46825] = new ItemInfo
        {
            Name = "Interstellar Dhalmel Whistle",
            Cost = 29000,
            Tab = 3,
            Index = 0,
        },
        [50445] = new ItemInfo
        {
            Name = "Rapid-fab Vacuum Suit Identification Key",
            Cost = 20000,
            Tab = 3,
            Index = 1,
        },
        [50446] = new ItemInfo
        {
            Name = "Alert Red Warp Loader Identification Key",
            Cost = 20000,
            Tab = 3,
            Index = 2,
        },
        [52271] = new ItemInfo
        {
            Name = "Excavating Vacuum Suit Identification Key",
            Cost = 20000,
            Tab = 3,
            Index = 3,
        },
        [52272] = new ItemInfo
        {
            Name = "Carbide Grey Warp Loader Identification Key",
            Cost = 20000,
            Tab = 3,
            Index = 4,
        },
        [48091] = new ItemInfo
        {
            Name = "Cosmic Exploration Framer's Kit",
            Cost = 6000,
            Tab = 3,
            Index = 5,
        },
        [46768] = new ItemInfo
        {
            Name = "Cosmic Constructs Framer's Kit",
            Cost = 6000,
            Tab = 3,
            Index = 6,
        },
        [50019] = new ItemInfo
        {
            Name = "Cosmic Fantasy Framer's Kit",
            Cost = 6000,
            Tab = 3,
            Index = 7,
        },
        [51996] = new ItemInfo
        {
            Name = "Cosmic Growth Framer's Kit",
            Cost = 6000,
            Tab = 3,
            Index = 8,
        },
        [46816] = new ItemInfo
        {
            Name = "Vacuum Suit Card",
            Cost = 4000,
            Tab = 3,
            Index = 9,
        },
        [46817] = new ItemInfo
        {
            Name = "Namingway Card",
            Cost = 6000,
            Tab = 3,
            Index = 10,
        },
        [49787] = new ItemInfo
        {
            Name = "Interstellar Dhalmel Card",
            Cost = 4000,
            Tab = 3,
            Index = 11,
        },
        [52041] = new ItemInfo
        {
            Name = "Cosmic Armored Weapon Beta Card",
            Cost = 4000,
            Tab = 3,
            Index = 12,
        },
        [47985] = new ItemInfo
        {
            Name = "Ballroom Etiquette - Bearing Insult",
            Cost = 9600,
            Tab = 3,
            Index = 13,
        },
        [48153] = new ItemInfo
        {
            Name = "The Faces We Wear - Reading Glasses",
            Cost = 6000,
            Tab = 3,
            Index = 18,
        },
        [46838] = new ItemInfo
        {
            Name = "The Faces We Wear - Ornamented Leather Eyepatch (Left)",
            Cost = 3000,
            Tab = 3,
            Index = 19,
        },
        [46839] = new ItemInfo
        {
            Name = "The Faces We Wear - Ornamented Leather Eyepatch (Right)",
            Cost = 3000,
            Tab = 3,
            Index = 20,
        },
        [48211] = new ItemInfo
        {
            Name = "Hey, Cid! Orchestrion Roll",
            Cost = 6000,
            Tab = 3,
            Index = 26,
        },
        [48213] = new ItemInfo
        {
            Name = "The Airship Orchestrion Roll",
            Cost = 6000,
            Tab = 3,
            Index = 27,
        },
        [46156] = new ItemInfo
        {
            Name = "Carrots of Passion Orchestrion Roll",
            Cost = 6000,
            Tab = 3,
            Index = 28,
        },
        [49836] = new ItemInfo
        {
            Name = "Cosmomodule Inner Wall",
            Cost = 4000,
            Tab = 3,
            Index = 29,
        },
        [49837] = new ItemInfo
        {
            Name = "Cosmomodule Flooring",
            Cost = 4000,
            Tab = 3,
            Index = 30,
        },
        [48732] = new ItemInfo
        {
            Name = "Cosmochair",
            Cost = 3000,
            Tab = 3,
            Index = 36,
        },
        [48735] = new ItemInfo
        {
            Name = "Stellar Lamppost",
            Cost = 3000,
            Tab = 3,
            Index = 43,
        },
        [46176] = new ItemInfo
        {
            Name = "Docking Station Cover",
            Cost = 3000,
            Tab = 3,
            Index = 44,
        },
        [46177] = new ItemInfo
        {
            Name = "Cosmic Circumferbench",
            Cost = 3000,
            Tab = 3,
            Index = 45,
        },
        [49870] = new ItemInfo
        {
            Name = "Cosmic Safety Lamp",
            Cost = 3000,
            Tab = 3,
            Index = 46,
        },
        [49871] = new ItemInfo
        {
            Name = "Cosmic Antenna",
            Cost = 3000,
            Tab = 3,
            Index = 47,
        },
        [49872] = new ItemInfo
        {
            Name = "Shady Cosmoshelter",
            Cost = 3000,
            Tab = 3,
            Index = 48,
        },
        [51280] = new ItemInfo
        {
            Name = "Auxesian Waygate",
            Cost = 3000,
            Tab = 3,
            Index = 49,
        },
        [51281] = new ItemInfo
        {
            Name = "Auxesian Waylight",
            Cost = 3000,
            Tab = 3,
            Index = 50,
        },

        #endregion
    };

    public static Dictionary<uint, ItemInfo> Shop_MateriaDye = new()
    {
        #region Items/Materia/Dyes

        [12669] = new ItemInfo
        {
            Name = "Hi-Cordial",
            Cost = 40,
            Tab = 0,
            Index = 0,
        },
        [45993] = new ItemInfo
        {
            Name = "Queso Fresco",
            Cost = 30,
            Tab = 0,
            Index = 1,
        },
        [45994] = new ItemInfo
        {
            Name = "Woolback Loin",
            Cost = 30,
            Tab = 0,
            Index = 2,
        },
        [45990] = new ItemInfo
        {
            Name = "Cassava",
            Cost = 30,
            Tab = 0,
            Index = 3,
        },
        [45991] = new ItemInfo
        {
            Name = "Splendid Mate Leaves",
            Cost = 30,
            Tab = 0,
            Index = 4,
        },
        [45992] = new ItemInfo
        {
            Name = "Aji Amarillo",
            Cost = 30,
            Tab = 0,
            Index = 5,
        },
        [46252] = new ItemInfo
        {
            Name = "Mason's Abrasive",
            Cost = 1000,
            Tab = 0,
            Index = 6,
        },
        [44035] = new ItemInfo
        {
            Name = "Sungilt Aethersand",
            Cost = 200,
            Tab = 0,
            Index = 7,
        },
        [44036] = new ItemInfo
        {
            Name = "Mythloam Aethersand",
            Cost = 400,
            Tab = 0,
            Index = 8,
        },
        [44037] = new ItemInfo
        {
            Name = "Mythroot Aethersand",
            Cost = 400,
            Tab = 0,
            Index = 9,
        },
        [44038] = new ItemInfo
        {
            Name = "Mythbrine Aethersand",
            Cost = 400,
            Tab = 0,
            Index = 10,
        },
        [46246] = new ItemInfo
        {
            Name = "Levinchrome Aethersand",
            Cost = 600,
            Tab = 0,
            Index = 11,
        },
        [44848] = new ItemInfo
        {
            Name = "Condensed Solution",
            Cost = 250,
            Tab = 0,
            Index = 12,
        },
        [28724] = new ItemInfo
        {
            Name = "Crafter's Delineation",
            Cost = 30,
            Tab = 0,
            Index = 13,
        },
        [49121] = new ItemInfo
        {
            Name = "Cosmic Exploration Aetheryte Ticket",
            Cost = 60,
            Tab = 0,
            Index = 14,
        },
        [43856] = new ItemInfo
        {
            Name = "Shucked Clam",
            Cost = 10,
            Tab = 0,
            Index = 15,
        },
        [43859] = new ItemInfo
        {
            Name = "Ghost Nipper",
            Cost = 10,
            Tab = 0,
            Index = 16,
        },
        [43858] = new ItemInfo
        {
            Name = "Red Maggots",
            Cost = 10,
            Tab = 0,
            Index = 17,
        },
        [43857] = new ItemInfo
        {
            Name = "Dragonfly",
            Cost = 10,
            Tab = 0,
            Index = 18,
        },
        [43854] = new ItemInfo
        {
            Name = "White Worm",
            Cost = 10,
            Tab = 0,
            Index = 19,
        },
        [43855] = new ItemInfo
        {
            Name = "Popper Lure",
            Cost = 100,
            Tab = 0,
            Index = 20,
        },
        [52255] = new ItemInfo
        {
            Name = "Wide Spectrum #1 Dye",
            Cost = 600,
            Tab = 0,
            Index = 21,
        },
        [52256] = new ItemInfo
        {
            Name = "Wide Spectrum #2 Dye",
            Cost = 600,
            Tab = 0,
            Index = 22,
        },
        [41762] = new ItemInfo
        {
            Name = "Gatherer's Guerdon Materia XI",
            Cost = 450,
            Tab = 0,
            Index = 23,
        },
        [41775] = new ItemInfo
        {
            Name = "Gatherer's Guerdon Materia XII",
            Cost = 900,
            Tab = 0,
            Index = 24,
        },
        [41763] = new ItemInfo
        {
            Name = "Gatherer's Guile Materia XI",
            Cost = 450,
            Tab = 0,
            Index = 25,
        },
        [41776] = new ItemInfo
        {
            Name = "Gatherer's Guile Materia XII",
            Cost = 900,
            Tab = 0,
            Index = 26,
        },
        [41764] = new ItemInfo
        {
            Name = "Gatherer's Grasp Materia XI",
            Cost = 450,
            Tab = 0,
            Index = 27,
        },
        [41777] = new ItemInfo
        {
            Name = "Gatherer's Grasp Materia XII",
            Cost = 900,
            Tab = 0,
            Index = 28,
        },
        [41765] = new ItemInfo
        {
            Name = "Craftsman's Competence Materia XI",
            Cost = 450,
            Tab = 0,
            Index = 29,
        },
        [41778] = new ItemInfo
        {
            Name = "Craftsman's Competence Materia XII",
            Cost = 900,
            Tab = 0,
            Index = 30,
        },
        [41766] = new ItemInfo
        {
            Name = "Craftsman's Cunning Materia XI",
            Cost = 450,
            Tab = 0,
            Index = 31,
        },
        [41779] = new ItemInfo
        {
            Name = "Craftsman's Cunning Materia XII",
            Cost = 900,
            Tab = 0,
            Index = 32,
        },
        [41767] = new ItemInfo
        {
            Name = "Craftsman's Command Materia XI",
            Cost = 450,
            Tab = 0,
            Index = 33,
        },
        [41780] = new ItemInfo
        {
            Name = "Craftsman's Command Materia XII",
            Cost = 900,
            Tab = 0,
            Index = 34,
        },

        #endregion
    };

    public class ItemInfo
    {
        public string Name { get; set; }
        public uint Cost { get; set; }
        public int Tab { get; set; } = 3;
        public uint Index { get; set; }

        /// <summary>Goes by the name, since the tabs in the shop have a bit of everything in them</summary>
        public ShopKind Kind => Tab switch
        {
            1 => ShopKind.Gear,
            3 when Name.EndsWith("Whistle") || Name.EndsWith("Identification Key") => ShopKind.Mount,
            3 when Name.EndsWith("Card") => ShopKind.Card,
            3 when Name.EndsWith("Orchestrion Roll") => ShopKind.Orchestrion,
            3 when Name.EndsWith("Framer's Kit") || Name.StartsWith("Ballroom Etiquette") || Name.StartsWith("The Faces We Wear") => ShopKind.Cosmetic,
            3 => ShopKind.Housing,
            _ when Name.EndsWith("Dye") => ShopKind.Dye,
            _ when Name.Contains("Materia ") => ShopKind.Materia,
            _ => ShopKind.Item,
        };
    }
}
