namespace ICE.Enums
{
    /// <summary>What a goal on the agenda is for. These are saved as numbers, so only add new ones at the end</summary>
    public enum GoalType
    {
        ToolLevel = 0,
        ClassLevel = 1,
        ClassScore = 2,
        ToolMastery = 3,
        Cosmocredits = 4,
        PlanetCredits = 5,
        Dronebits = 6,

        OldGoldMissions = 7, // Can't be added anymore, it's only so an old agenda that had one doesn't lose it

        MissionTimes = 8,
    }

    public static class GoalTypeEx
    {
        /// <summary>These are done per class. The rest doesn't care which class does it</summary>
        public static bool IsPerClass(this GoalType type) => type is GoalType.ToolLevel or GoalType.ClassLevel or GoalType.ClassScore or GoalType.ToolMastery or GoalType.OldGoldMissions;

        public static bool HasPlanet(this GoalType type) => type is GoalType.PlanetCredits or GoalType.Dronebits or GoalType.MissionTimes;
    }
}
