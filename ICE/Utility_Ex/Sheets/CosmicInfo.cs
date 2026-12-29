using Dalamud.Interface.Textures;
using ICE.Utilities.Cosmic_Helper;
using System;
using System.Collections.Generic;
using System.Text;

namespace ICE.Utilities.Sheets;

public static partial class CosmicInfo
{
    public static Dictionary<uint, MissionEntry> Missions = new();

    public class MissionEntry
    {
        public uint Id { get; set; } = 0;
        public uint ToDoId { get; set; } = 0;
        public CrafterDetails? CrafterInfo { get; set; }
        public GatherDetails? GatherInfo { get; set; }
        public FishDetails? FishInfo { get; set; }
        public MapDetails MapInfo { get; set; } = new();
        public RewardDetails RewardInfo { get; set; } = new();
        public ScoreDetails ScoreInfo { get; set; } = new();
        public List<SupplyDetails> SupplyInfo { get; set; } = new(); // Can have up to 3 of these

        // More Generic Info that doesn't really fit in a class..
        public string Name { get; set; }
        public List<uint> Jobs { get; set; } = new();
        public uint Rank { get; set; } = 1;
        public uint Level { get; set; } = 0;
        public MissionAttributes Attributes { get; set; }
        public CosmicWeather Weather { get; set; }
        public uint StartTime { get; set; }
        public uint EndTime { get; set; }
        public ActionDetails TemporaryAction { get; set; } = new();
        public uint PreviousMissionId { get; set; } = 0;
        public List<uint> SequenceMissions_Previous { get; set; } = new();
        public List<uint> SequenceMissions_Next { get; set; } = new();
        public List<uint> MissionUnlock { get; set; } = new();
        public CosmicHelper.CustomNotes BestSPM { get; set; } = new();
        /// <summary>All of the missions that are the same thing (this one too), see MissionGroups</summary>
        public List<uint> Group { get; set; } = new();
        public string GroupKey { get; set; } = "";
        public CosmicHelper.Status CompletionStatus { get; set; } = CosmicHelper.Status.None; // Updated while in game, not from the sheets

        public bool IsProvisional => Attributes.HasFlag(MissionAttributes.ProvisionalWeather)
            || Attributes.HasFlag(MissionAttributes.ProvisionalSequential)
            || Attributes.HasFlag(MissionAttributes.ProvisionalTimed);

        public bool IsCritical => Attributes.HasFlag(MissionAttributes.Critical);
        public bool IsWeather => Attributes.HasFlag(MissionAttributes.ProvisionalWeather);
        public bool IsTimed => Attributes.HasFlag(MissionAttributes.ProvisionalTimed);
        public bool IsSequence => Attributes.HasFlag(MissionAttributes.ProvisionalSequential);
        public bool IsMaster => Attributes.HasFlag(MissionAttributes.Master);
        public bool ARank => Rank is 5 or 4;
        public bool BRank => Rank is 3;
        public bool CRank => Rank is 2;
        public bool Drank => Rank == 1 && !Attributes.HasFlag(MissionAttributes.Critical);
        // Tool Mastery missions: Rank 6 like EX+, but not provisional/critical (EX+ are always weather/timed).
        public bool Master => Rank == 6 && !IsProvisional && !IsCritical;
        public bool IsGatherMission => Jobs.Contains(16) || Jobs.Contains(17);
        public bool IsFishMission => Jobs.Contains(18);

        // CrafterInfo / GatherInfo / FishInfo are null when the mission doesn't use that kind of job.
        // These are the safe way to read them, you just get an empty list back instead
        public Dictionary<ushort, CraftItem> MainCrafts => CrafterInfo?.Main ?? new();
        public Dictionary<ushort, CraftItem> PreCrafts => CrafterInfo?.Pre ?? new();
        public Dictionary<uint, int> GatherItems => GatherInfo?.RequiredItems ?? new();
        public List<string> FishPresets => FishInfo?.AHPresets ?? new();
    }

    // Crafter Stuff
    public class CraftItem
    {
        public uint ItemId { get; set; }
        public int RequiredAmount { get; set; }
        public uint RecipeId { get; set; }
        public RecipeInfo RecipeInfo { get; set; } = new();
        public bool ExpertCraft { get; set; } = false;
        public Dictionary<uint, int> RequiredItems { get; set; } = new();
        public int IconId { get; set; } = 0;
        public string ItemName { get; set; } = "???";
    }
    public class CrafterDetails
    {
        public Dictionary<ushort, CraftItem> Main { get; set; } = new();
        public Dictionary<ushort, CraftItem> Pre { get; set; } = new();
        public bool IsExpert => Main.Values.Any(x => x.ExpertCraft) || Pre.Values.Any(x => x.ExpertCraft);
    }

    // BTN/MIN Stuff
    public class GatherDetails
    {
        public Dictionary<uint, int> RequiredItems { get; set; } = new();
    }

    // FSH Stuff
    public class FishDetails
    {
        public int AmountRequired { get; set; } = 0;
        public int VarietyAmount { get; set; } = 0;
        public List<string> AHPresets { get; set; } = new();
    }

    // Univeral Stuff
    public class MapDetails
    {
        public Vector2 MapPosition { get; set; } = new();
        public int Radius { get; set; } = 0;
        public uint TerritoryId { get; set; }
        public uint MarkerId { get; set; }
        public uint GatherKey { get; set; }
        public uint CriticalKey { get; set; }
    }
    public class RewardDetails
    {
        public uint ClassScore { get; set; } = 0;
        public uint CosmoCredit { get; set; } = 0;
        public uint LunarCredit { get; set; } = 0;
        public uint TokenItemId { get; set; } = 0;
        public uint TokenItemAmount { get; set; } = 0;
        public uint DronebitReward { get; set; } = 0;
        public Dictionary<int, int> RelicXpInfo { get; set; } = new();
        public uint ExpModifier_1 { get; set; } = 0;
        public uint ExpModifier_2 { get; set; } = 0;
        public uint ExpModifier_3 { get; set; } = 0;
    }
    public class ScoreDetails
    {
        public uint Bronze { get; set; } = 0;
        public uint Silver { get; set; } = 0;
        public uint Gold { get; set; } = 0;
    }
    public class ActionDetails
    {
        public uint ActionId { get; set; } = 0;
        public uint UseAmount { get; set; } = 0;
        public string Name { get; set; } = "";
        public uint IconId { get; set; } = 0;
    }
    public class SupplyDetails
    {
        public uint ItemId { get; set; } = 0;
        public uint Count { get; set; } = 0;
        public string Name { get; set; } = "";
        public uint IconId { get; set; } = 0;
    }
}
