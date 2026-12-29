using ICE.Utilities.Cosmic_Helper;
using ICE.Utility_Ex.Sheets;
using Lumina.Excel.Sheets;
using System.Collections.Generic;

namespace ICE.Utilities.Sheets;

/// <summary>
/// Missions that are the same thing, only for a different class. Crafters have the same recipes (progress/quality/durability) with different items,
/// and most of the MIN ones have a BTN one that wants the same amounts. So a time for one of them is good for all of them
/// </summary>
public static partial class CosmicInfo
{
    /// <summary>Everything that has to match. Fisher and dual class don't have any twins, so those are always by themselves</summary>
    private static string GroupKey(MissionEntry mission, WKSMissionUnit row, WKSMissionToDo toDo)
    {
        if (mission.Jobs.Count > 1 || mission.IsFishMission)
            return $"Alone {mission.Id}";

        var crafter = CosmicHelper.CrafterJobList.Contains(mission.Jobs[0]);
        var (reward, score, action) = (mission.RewardInfo, mission.ScoreInfo, mission.TemporaryAction);
        List<object> parts =
        [
            mission.MapInfo.TerritoryId, crafter, mission.Rank, mission.IsCritical, mission.IsWeather, mission.IsTimed, mission.IsSequence,
            score.Bronze, score.Silver, score.Gold, row.MissionTime,
            reward.CosmoCredit, reward.LunarCredit, reward.DronebitReward,
            action.ActionId, action.UseAmount,
            string.Join(",", toDo.RequiredItemQuantity.Select(x => (int)x)),
        ];

        if (!crafter)
        {
            parts.Add(toDo.WKSMissionText.RowId);
            return string.Join("|", parts);
        }

        var recipes = row.WKSMissionRecipe.Value.Recipe.Select(x => x.RowId).Where(x => x != 0).Distinct()
            .Where(ExcelHelper.RecipeSheet.HasRow).Select(x => ExcelHelper.RecipeSheet.GetRow(x))
            .Select(x => $"{x.RecipeLevelTable.RowId},{x.DifficultyFactor},{x.QualityFactor},{x.DurabilityFactor},{x.AmountResult},{x.IsExpert}")
            .Order();
        parts.Add(string.Join(";", recipes));
        return string.Join("|", parts);
    }

    private static void LinkGroups(Dictionary<uint, MissionEntry> missions)
    {
        foreach (var group in missions.Values.GroupBy(x => x.GroupKey))
        {
            var ids = group.Select(x => x.Id).Order().ToList();
            var note = group.Select(x => x.BestSPM).FirstOrDefault(x => x.SPM > 0);
            var scores = group.Where(x => x.RewardInfo.ClassScore > 0).GroupBy(x => x.RewardInfo.ClassScore).OrderByDescending(x => x.Count()).ToList();
            if (scores.Count > 1)
                IceLogging.Debug($"These should all have the same class score, but they don't: {string.Join(", ", group.Select(x => $"{x.Id} = {x.RewardInfo.ClassScore}"))}", "Cosmic Loader");

            foreach (var mission in group)
            {
                mission.Group = ids;
                if (mission.BestSPM.SPM <= 0 && note != null)
                    mission.BestSPM = note;
            }
        }
    }

    /// <summary>The class score that most of the group has, since a couple of them have a weird one on record. If there's no telling which one is right, then it's the one of the mission itself</summary>
    public static uint GroupScore(MissionEntry mission)
    {
        var scores = mission.Group.Select(x => Missions[x].RewardInfo.ClassScore).Where(x => x > 0).GroupBy(x => x).OrderByDescending(x => x.Count()).ToList();
        if (scores.Count == 0)
            return 0;

        var unsure = scores.Count > 1 && scores[0].Count() == scores[1].Count();
        return unsure && mission.RewardInfo.ClassScore > 0 ? mission.RewardInfo.ClassScore : scores[0].Key;
    }
}
