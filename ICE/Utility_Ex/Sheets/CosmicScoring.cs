using ICE.Utilities.Cosmic_Helper;
using System.Collections.Generic;

namespace ICE.Utilities.Sheets;

public static partial class CosmicInfo
{
    public class TurninReward
    {
        public int Completions { get; set; } = 0;
        public double Score { get; set; } = 0;
        public double Cosmocredit { get; set; } = 0;
        public double PlanetCredits { get; set; } = 0;
        public double Dronebits { get; set; } = 0;
        public double Tokens { get; set; } = 0;
    }

    /// <summary>
    /// What the mission has been averaging per minute for each kind of turnin, based on the times saved in the config
    /// </summary>
    public static Dictionary<TurninState, TurninReward> TurninRewards(MissionEntry mission)
    {
        Dictionary<TurninState, TurninReward> rewards = new();
        if (!C.MissionConfig.TryGetValue(mission.Id, out var config))
            return rewards;

        if (mission.IsMaster)
        {
            Add(TurninState.Master_Score, 1, config.AverageTime(), config.Master_Completion);
        }
        else if (mission.IsCritical)
        {
            Add(TurninState.Critical, 1, config.AverageTime(), config.CriticalCompletions);
        }
        else
        {
            Add(TurninState.Bronze, 1, config.AverageGoalTime(TurninState.Bronze), config.BronzeCompletion);
            Add(TurninState.Silver, 4, config.AverageGoalTime(TurninState.Silver), config.SilverCompletions);
            Add(TurninState.Gold, 5, config.AverageGoalTime(TurninState.Gold), config.GoldCompletions);

            if (mission.IsSequence && mission.SequenceMissions_Previous.Count > 0)
                rewards[TurninState.SequenceGold] = SequenceGoldReward(mission);
        }

        return rewards;

        void Add(TurninState state, int multiplier, double averageTime, int completions)
        {
            var info = mission.RewardInfo;
            rewards[state] = new()
            {
                Completions = completions,
                Score = PerMinute(averageTime, info.ClassScore * multiplier),
                Cosmocredit = PerMinute(averageTime, info.CosmoCredit * multiplier),
                PlanetCredits = PerMinute(averageTime, info.LunarCredit * multiplier),
                Dronebits = PerMinute(averageTime, info.DronebitReward * multiplier),
                Tokens = PerMinute(averageTime, info.TokenItemAmount * multiplier),
            };
        }
    }

    // Average of doing the full chain on gold: all the previous missions + this one
    private static TurninReward SequenceGoldReward(MissionEntry mission)
    {
        double time = 0, score = 0, cosmo = 0, planet = 0, dronebits = 0, tokens = 0;

        foreach (var id in mission.SequenceMissions_Previous.Append(mission.Id))
        {
            // If any mission in the chain has no gold completions, sequence gold is meaningless
            if (!Missions.TryGetValue(id, out var step)
                || !C.MissionConfig.TryGetValue(id, out var config)
                || config.GoldCompletions == 0)
                return new();

            time += config.AverageGoalTime(TurninState.Gold);
            score += step.RewardInfo.ClassScore * 5;
            cosmo += step.RewardInfo.CosmoCredit * 5;
            planet += step.RewardInfo.LunarCredit * 5;
            dronebits += step.RewardInfo.DronebitReward * 5;
            tokens += step.RewardInfo.TokenItemAmount * 5;
        }

        return new()
        {
            Completions = C.MissionConfig[mission.Id].GoldCompletions,
            Score = PerMinute(time, score),
            Cosmocredit = PerMinute(time, cosmo),
            PlanetCredits = PerMinute(time, planet),
            Dronebits = PerMinute(time, dronebits),
            Tokens = PerMinute(time, tokens),
        };
    }

    private static double PerMinute(double averageTime, double amount) => averageTime <= 0 ? 0 : 60 * amount / averageTime;
}
