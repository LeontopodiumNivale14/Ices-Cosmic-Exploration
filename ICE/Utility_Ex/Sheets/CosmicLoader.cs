using ICE.Utilities.Cosmic_Helper;
using ICE.Utilities.GatheringHelper;
using ICE.Utility_Ex;
using ICE.Utility_Ex.Sheets;
using Lumina.Excel.Sheets;
using System.Collections.Generic;

namespace ICE.Utilities.Sheets;

public static partial class CosmicInfo
{
    // Place where I load all the dictionary info into one nice and tidy little ball
    // Just so... I don't have to look for it through all the different functions

    private const uint FisherJob = 18;

    /// <summary>
    /// Fills <see cref="Missions"/> from the game sheets. Runs in the background on startup, so nothing in here can touch
    /// the config. Anything config based goes in <see cref="ApplyStoredScores"/>.<br></br>
    /// Needs <see cref="ExcelHelper.Init"/>, the score CSV, the mission notes and the fishing presets loaded first.
    /// </summary>
    public static void CreateInitialDictionary()
    {
        var missionSheet = ExcelHelper.WKSMissionUnit;
        Dictionary<uint, MissionEntry> missions = new();

        foreach (var row in missionSheet)
        {
            if (row.RowId == 0 || row.ClassJobCategory[0].RowId == 0)
                continue;

            // Which moon this mission belongs to. Unresolved ones get skipped (and logged) vs defaulting to Sinus
            var territoryId = Resolve(row);
            if (territoryId == 0)
                continue;

            missions[row.RowId] = CreateMission(row, territoryId);
        }

        LinkSequenceMissions(missions);
        AddPluginData(missions);
        LinkGroups(missions);

        // Only swap it in once it's fully built, so nothing can ever see a half filled dictionary
        Missions = missions;
        IceLogging.Info($"Loaded {missions.Count} missions", "Cosmic Loader");
    }

    /// <summary>
    /// Uses the scores saved in the config for any mission the CSV doesn't have. Reads the config, so game thread only.
    /// </summary>
    public static void ApplyStoredScores()
    {
        foreach (var (missionId, mission) in Missions)
        {
            if (mission.RewardInfo.ClassScore == 0 && C.ScoreKeeper.TryGetValue(missionId, out var storedScore))
                mission.RewardInfo.ClassScore = storedScore;
        }
    }

    private static MissionEntry CreateMission(WKSMissionUnit row, uint territoryId)
    {
        // Sheet that contains all the information on what the mission needs to do
        var toDo = row.MissionToDo[0].Value;

        MissionEntry mission = new()
        {
            Id = row.RowId,
            ToDoId = toDo.RowId,
            Name = CleanName(row.Name.ToString()),
            Jobs = LoadJobs(row),
            Rank = row.LevelGroup,
            Level = LevelFromRank(row.LevelGroup),
            PreviousMissionId = row.LockedBehind.RowId,
            MapInfo = LoadMap(row, territoryId),
            RewardInfo = LoadRewards(row.RowId),
            ScoreInfo = new()
            {
                Bronze = toDo.Unknown2, // - - - HEY. BRONZE SCORE IS KEPT HERE - - - //
                Silver = row.SilverStarRequirement,
                Gold = row.GoldStarRequirement,
            },
            SupplyInfo = LoadSupplies(row),
            TemporaryAction = LoadTemporaryAction(toDo),
        };

        LoadTimeAndWeather(mission, row.WKSMissionLotterySpecialCond.RowId);

        // Everything after this checks the flags/adds onto them, so this needs to stay above the job specific stuff
        mission.Attributes = BaseAttributes(mission, toDo.WKSMissionText.RowId, row.IsSpecialQuest);

        if (mission.Jobs.Any(CosmicHelper.CrafterJobList.Contains))
            LoadCrafts(mission, row, toDo);

        // Fisher is part of this list as well, since some of those missions want a specific fish
        if (mission.Jobs.Any(CosmicHelper.GatheringJobList.Contains))
            mission.GatherInfo = LoadGathering(toDo);

        if (mission.IsFishMission)
            mission.FishInfo = LoadFishing(toDo);

        ApplyGreaterReach(mission);
        mission.GroupKey = GroupKey(mission, row, toDo);

        return mission;
    }

    #region General Info

    private static string CleanName(string name) => name
        .Replace("<nbsp>", " ")
        .Replace("<->", "")
        .Replace("\uE0BE ", "");

    private static List<uint> LoadJobs(WKSMissionUnit row)
    {
        List<uint> jobs = [row.ClassJobCategory[0].RowId - 1];

        // Second job is only used by the dual class missions
        var secondJob = row.ClassJobCategory[1].RowId;
        if (secondJob != 0)
            jobs.Add(secondJob - 1);

        return jobs;
    }

    private static uint LevelFromRank(uint rank) => rank switch
    {
        0 => 0,
        1 => 10,
        2 => 50,
        3 => 90,
        _ => 100,
    };

    private static void LoadTimeAndWeather(MissionEntry mission, uint conditionId)
    {
        if (CosmicHelper.WeatherSelection.Contains(conditionId))
        {
            mission.Weather = conditionId switch
            {
                13 => CosmicWeather.UmbralWind,
                14 => CosmicWeather.MoonDust,
                15 => CosmicWeather.Clouds,
                16 => CosmicWeather.Rain,
                23 => CosmicWeather.ClearSkies,
                24 => CosmicWeather.FairSkies,
                _ => CosmicWeather.None,
            };
            return;
        }

        var condition = ExcelHelper.SpecialCondSheet.GetRow(conditionId);
        mission.StartTime = condition.StartTimeHour;
        mission.EndTime = condition.EndTimeHour;
    }

    private static MapDetails LoadMap(WKSMissionUnit row, uint territoryId)
    {
        var gatherToDo = row.MissionToDo[0];
        var criticalToDo = row.MissionToDo[1];
        var marker = gatherToDo.Value.MapMarker;

        return new()
        {
            TerritoryId = territoryId,
            MarkerId = marker.RowId,
            MapPosition = new(marker.Value.X - 1024, marker.Value.Y - 1024),
            Radius = marker.Value.Radius,
            GatherKey = gatherToDo.RowId != 0 ? marker.RowId : 0,
            CriticalKey = criticalToDo.RowId != 0 ? criticalToDo.Value.MapMarker.RowId : 0,
        };
    }

    private static RewardDetails LoadRewards(uint missionId)
    {
        var reward = ExcelHelper.ExpSheet.GetRow(missionId);

        RewardDetails details = new()
        {
            CosmoCredit = reward.CosmoCredits,
            LunarCredit = reward.PlanetCredits,
            DronebitReward = reward.BaseDronebits,
            ExpModifier_1 = reward.ExpModifier[0],
            ExpModifier_2 = reward.ExpModifier[1],
            ExpModifier_3 = reward.ExpModifier[2],
        };

        if (reward.ItemCount != 0)
        {
            details.TokenItemId = reward.Item.RowId;
            details.TokenItemAmount = reward.ItemCount;
        }

        // A mission can only have a max of 3 types of XP at a time
        for (var i = 0; i < 3; i++)
        {
            var expKind = reward.TypeIndex[i];
            if (expKind != 0)
                details.RelicXpInfo[expKind] = reward.ResearchReward[i];
        }

        return details;
    }

    private static List<SupplyDetails> LoadSupplies(WKSMissionUnit row)
    {
        List<SupplyDetails> supplies = new();
        var supplySheet = row.WKSMissionSupplyItem.Value;

        for (var i = 0; i < 3; i++)
        {
            var moonItem = supplySheet.Item[i];
            if (moonItem.RowId == 0)
                continue;

            // First value takes it to WKSItemInfo, second one takes it to Item [Actual sheet we want]
            var item = moonItem.Value.Item;
            supplies.Add(new()
            {
                ItemId = item.RowId,
                Count = supplySheet.ItemCount[i],
                Name = item.Value.Name.ToString(),
                IconId = item.Value.Icon,
            });
        }

        return supplies;
    }

    private static ActionDetails LoadTemporaryAction(WKSMissionToDo toDo)
    {
        var actionId = toDo.TemporaryAction.RowId;
        if (actionId == 0 || !ExcelHelper.ActionSheet.TryGetRow(actionId, out var action))
            return new();

        return new()
        {
            ActionId = actionId,
            UseAmount = toDo.Unknown14,
            Name = action.Name.ToString(),
            IconId = action.Icon,
        };
    }

    #endregion

    #region Attributes

    // Esentially a quick way to know what kind of mission it is at a glance
    // Expert crafts + crafted collectables get added in LoadCrafts, since that needs the recipes
    private static MissionAttributes BaseAttributes(MissionEntry mission, uint missionTextId, bool isCritical)
    {
        var attributes = ActivityAttributes(mission.Jobs, missionTextId);

        if (isCritical)
            attributes |= MissionAttributes.Critical;
        if (mission.Weather != CosmicWeather.None)
            attributes |= MissionAttributes.ProvisionalWeather;
        if (mission.StartTime != 0 || mission.EndTime != 0)
            attributes |= MissionAttributes.ProvisionalTimed;
        if (mission.PreviousMissionId != 0)
            attributes |= MissionAttributes.ProvisionalSequential;

        const MissionAttributes provisionalMask = MissionAttributes.ProvisionalWeather | MissionAttributes.ProvisionalTimed | MissionAttributes.ProvisionalSequential;
        if (mission.Rank == 6 && (attributes & provisionalMask) == MissionAttributes.None)
            attributes |= MissionAttributes.Master;

        return attributes;
    }

    private static MissionAttributes ActivityAttributes(List<uint> jobs, uint missionTextId)
    {
        var gatherOrFish = jobs.Contains(FisherJob) ? MissionAttributes.Fish : MissionAttributes.Gather;

        // Dual class specifically. Always has 2 classes. (Sinus Exclusive)
        if (jobs.Count > 1)
            return MissionAttributes.Craft | gatherOrFish;

        if (jobs.Any(CosmicHelper.CrafterJobList.Contains))
        {
            return missionTextId is 100 or 147
                ? MissionAttributes.Craft | MissionAttributes.Collectables
                : MissionAttributes.Craft;
        }

        return missionTextId switch
        {
            103 => MissionAttributes.Gather | MissionAttributes.Limited,
            104 => MissionAttributes.Gather | MissionAttributes.Score_TimeRemaining,
            105 => MissionAttributes.Gather | MissionAttributes.Score_GatherX,
            106 => MissionAttributes.Gather | MissionAttributes.Score_Chain,
            107 => MissionAttributes.Gather | MissionAttributes.Score_Boon,
            108 => MissionAttributes.Gather | MissionAttributes.Score_Chain | MissionAttributes.Score_Boon,
            109 or 111 or 372 => MissionAttributes.Gather | MissionAttributes.Collectables,
            110 => MissionAttributes.Gather | MissionAttributes.ReducedItems | MissionAttributes.Score_TimeRemaining,
            112 => MissionAttributes.Gather | MissionAttributes.ReducedItems,
            113 => MissionAttributes.Fish | MissionAttributes.Score_Variety | MissionAttributes.Score_TimeRemaining,
            114 or 115 => MissionAttributes.Fish | MissionAttributes.Score_TimeRemaining,
            116 => MissionAttributes.Fish | MissionAttributes.Limited | MissionAttributes.Score_Variety,
            117 => MissionAttributes.Fish | MissionAttributes.Limited | MissionAttributes.Score_LargestSize,
            118 => MissionAttributes.Fish | MissionAttributes.Limited | MissionAttributes.Collectables,
            119 or 121 => MissionAttributes.Fish,
            120 => MissionAttributes.Fish | MissionAttributes.Score_LargestSize,
            122 => MissionAttributes.Fish | MissionAttributes.Collectables,
            141 => MissionAttributes.Fish,

            // Auxesia Master Missions (currently)
            312 or 313 => MissionAttributes.Gather | MissionAttributes.Score_Chain | MissionAttributes.Score_Boon,
            314 => MissionAttributes.Gather | MissionAttributes.Collectables,

            // 139 is the critical text, which also just depends on the job
            _ => gatherOrFish,
        };
    }

    // Missions that hand you Greater Reach get their own version of the scoring flags
    private static void ApplyGreaterReach(MissionEntry mission)
    {
        const uint greaterReach = 42060;
        if (mission.TemporaryAction.ActionId != greaterReach)
            return;

        const MissionAttributes boonAndChain = MissionAttributes.Score_Boon | MissionAttributes.Score_Chain;
        var replacement = (mission.Attributes & boonAndChain) switch
        {
            boonAndChain => MissionAttributes.GreaterReach_Boon_Chain,
            MissionAttributes.Score_Boon => MissionAttributes.GreaterReach_Boon,
            MissionAttributes.Score_Chain => MissionAttributes.GreaterReach_Chain,
            _ => MissionAttributes.GreaterReach_GatherX,
        };

        mission.Attributes = (mission.Attributes & ~boonAndChain) | replacement;
    }

    #endregion

    #region Crafter

    private static void LoadCrafts(MissionEntry mission, WKSMissionUnit row, WKSMissionToDo toDo)
    {
        CrafterDetails crafts = new();
        mission.CrafterInfo = crafts;

        var job = mission.Jobs.First(CosmicHelper.CrafterJobList.Contains);
        var missionRecipes = row.WKSMissionRecipe.Value.Recipe;

        if (mission.IsCritical)
        {
            // Sinus critical crafts need 3 items; every other hub uses 2
            var criticalAmount = mission.MapInfo.TerritoryId == MoonRegistery.Sinus.TerritoryId ? 3 : 2;

            // Criticals never get flagged as expert/collectable, and don't have any materials to track
            if (ExcelHelper.RecipeSheet.TryGetRow(missionRecipes[0].RowId, out var criticalRecipe))
                crafts.Main[(ushort)criticalRecipe.RowId] = CreateCraft(job, criticalRecipe, criticalAmount);

            return;
        }

        // The main item is stored last in the sheet, so going through this backwards to have it first
        List<Recipe> recipes = new();
        for (var i = 2; i >= 0; i--)
        {
            var recipeId = missionRecipes[i].RowId;
            if (recipeId != 0 && recipes.All(x => x.RowId != recipeId))
                recipes.Add(ExcelHelper.RecipeSheet.GetRow(recipeId));
        }

        if (recipes.Count == 2)
        {
            // First one is the main item that you need, second one is the pre-craft that goes into it
            var (main, pre) = (recipes[0], recipes[1]);
            var preAmount = main.AmountIngredient[0];

            AddCraft(crafts.Main, main, RequiredAmount(0), new() { [main.Ingredient[0].RowId] = preAmount });
            AddCraft(crafts.Pre, pre, preAmount, new() { [pre.Ingredient[0].RowId] = preAmount });
        }
        else
        {
            // 1 or 3 recipes means that all of them are main items
            for (var i = 0; i < recipes.Count; i++)
            {
                var recipe = recipes[i];
                Dictionary<uint, int> materials = new() { [recipe.Ingredient[0].RowId] = recipe.AmountIngredient[0] };

                // Only the single recipe missions can have a second material
                if (recipes.Count == 1 && recipe.Ingredient[1].RowId != 0)
                    materials[recipe.Ingredient[1].RowId] = recipe.AmountIngredient[1];

                AddCraft(crafts.Main, recipe, RequiredAmount(i), materials);
            }
        }

        if (crafts.IsExpert)
            mission.Attributes |= MissionAttributes.ExpertCraft;
        if (recipes.Any(x => x.CollectableMetadataKey == 1))
            mission.Attributes |= MissionAttributes.Collectables;

        // Should never be 0. But on the off chance that square decides to be a dick and change it's place
        int RequiredAmount(int index) => Math.Max(1, (int)toDo.RequiredItemQuantity[index]);

        void AddCraft(Dictionary<ushort, CraftItem> list, Recipe recipe, int amount, Dictionary<uint, int> materials)
        {
            var craft = CreateCraft(job, recipe, amount);
            craft.ExpertCraft = craft.RecipeInfo.Expert;
            craft.RequiredItems = materials;
            list[(ushort)recipe.RowId] = craft;
        }
    }

    private static CraftItem CreateCraft(uint job, Recipe recipe, int amount)
    {
        var item = recipe.ItemResult.Value;

        return new()
        {
            ItemId = recipe.ItemResult.RowId,
            RecipeId = recipe.RowId,
            RequiredAmount = amount,
            RecipeInfo = SpecificRecipeInfo(job, recipe.RowId),
            ItemName = item.Name.ToString(),
            IconId = item.Icon,
        };
    }

    #endregion

    #region Gathering + Fishing

    private static GatherDetails LoadGathering(WKSMissionToDo toDo)
    {
        GatherDetails details = new();

        for (var i = 0; i < 3; i++)
        {
            var requiredItem = toDo.RequiredItem[i].RowId;
            if (requiredItem == 0)
                continue;

            var itemId = ExcelHelper.MoonItemInfoSheet.GetRow(requiredItem).Item.RowId;
            details.RequiredItems.TryAdd(itemId, toDo.RequiredItemQuantity[i]);
        }

        return details;
    }

    private static FishDetails LoadFishing(WKSMissionToDo toDo)
    {
        // Unknown 9 -> Required variety of fish
        // Unknown 17 -> Amount required to complete mission within x time (usually for things like x12->20+ fish)
        var variety = toDo.Unknown9;

        return new()
        {
            VarietyAmount = variety,
            AmountRequired = variety == 0 ? toDo.Unknown17 : 0,
        };
    }

    #endregion

    #region After all the missions are loaded

    // Previous goes from the closest mission -> start of the chain, Next goes from the closest mission -> end of the chain
    private static void LinkSequenceMissions(Dictionary<uint, MissionEntry> missions)
    {
        foreach (var (missionId, mission) in missions)
        {
            if (missions.TryGetValue(mission.PreviousMissionId, out var previous))
                previous.SequenceMissions_Next.Add(missionId);
        }

        foreach (var mission in missions.Values)
        {
            var current = mission;
            while (missions.TryGetValue(current.PreviousMissionId, out var previous)
                && !mission.SequenceMissions_Previous.Contains(previous.Id))
            {
                mission.SequenceMissions_Previous.Add(previous.Id);
                current = previous;
            }

            current = mission;
            while (current.SequenceMissions_Next.Count > 0)
            {
                var next = missions[current.SequenceMissions_Next[0]];

                if (next == mission)
                    break;

                // The first one is always in the list already from the loop above
                if (current != mission)
                {
                    if (mission.SequenceMissions_Next.Contains(next.Id))
                        break;
                    mission.SequenceMissions_Next.Add(next.Id);
                }

                current = next;
            }
        }
    }

    // Things that we keep track of ourselves vs being in the sheets
    private static void AddPluginData(Dictionary<uint, MissionEntry> missions)
    {
        foreach (var (missionId, mission) in missions)
        {
            if (CosmicHelper.MissionScoreDict.TryGetValue(missionId, out var score))
                mission.RewardInfo.ClassScore = score;

            if (CosmicHelper.MissionUnlock.TryGetValue(missionId, out var unlocks))
                mission.MissionUnlock = unlocks;

            if (CosmicHelper.MissionNotes.TryGetValue(missionId, out var note))
                mission.BestSPM = note;

            if (mission.FishInfo != null && GatheringUtil.FishingPreset.TryGetValue(missionId, out var presets))
                mission.FishInfo.AHPresets = presets;
        }
    }

    #endregion
}
