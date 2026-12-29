using ICE.Utilities.Cosmic_Helper;
using ICE.Utility_Ex;
using System.Collections.Generic;
using static ICE.ConfigFiles.Config;

namespace ICE.Utilities
{
    /// <summary>Making goals, naming them, and turning the old agendas into them</summary>
    internal static class AgendaGoals
    {
        public static readonly GoalType[] CanAdd = [GoalType.ToolLevel, GoalType.ClassLevel, GoalType.ClassScore, GoalType.ToolMastery, GoalType.Cosmocredits, GoalType.PlanetCredits, GoalType.Dronebits, GoalType.MissionTimes];

        /// <summary>What the target can go up to</summary>
        public static int MaxTarget(GoalType type) => type switch
        {
            GoalType.ToolLevel => MoonRegistery.HighestMaxRelicStage,
            GoalType.ClassLevel => 100,
            GoalType.ClassScore or GoalType.ToolMastery => 500_000,
            GoalType.Cosmocredits => 30_000,
            GoalType.PlanetCredits => 10_000,
            GoalType.Dronebits => 5_000,
            GoalType.MissionTimes => 20,
            _ => 1,
        };

        public static AgendaGoal New(GoalType type, uint job) => new()
        {
            Type = type,
            Jobs = type.IsPerClass() ? [job] : type == GoalType.MissionTimes ? CosmicHelper.SupportedJobs.Where(x => BestMissions.KindOf(x) == BestMissions.KindOf(job)).ToList() : [],
            Target = type == GoalType.MissionTimes ? 5 : MaxTarget(type),
            Planet = type.HasPlanet() ? PickPlanet(type) : 0,
            OnlyMine = type is not (GoalType.ToolLevel or GoalType.ClassLevel or GoalType.MissionTimes),
        };

        public static bool PlanetHas(GoalType type, uint planet)
            => MoonRegistery.TryGetMoon(planet, out var moon) && (type != GoalType.Dronebits || moon.HasCosmodrome);

        // The one you're on, or the newest one if that doesn't work
        private static uint PickPlanet(GoalType type)
        {
            var current = Player.Territory.RowId;
            return PlanetHas(type, current) ? current : MoonRegistery.TerritoryIds.Last(x => PlanetHas(type, x));
        }

        /// <summary>The old goals went by whatever planet you were on, so that's what they turn into the first time that you're on one</summary>
        public static void FillInPlanets()
        {
            if (!PlayerHelper.IsInCosmicZone())
                return;

            foreach (var goal in C.Agenda_Goals.Where(x => x.Type.HasPlanet() && !PlanetHas(x.Type, x.Planet)))
            {
                goal.Planet = PickPlanet(goal.Type);
                C.SaveDebounced();
            }
        }

        public static string Title(AgendaGoal goal) => goal.Type switch
        {
            GoalType.ToolLevel => goal.MaxToolXp ? "Max tool xp" : $"Tool level {goal.Target}",
            GoalType.ClassLevel => $"Class level {goal.Target}",
            GoalType.ClassScore => $"Class score {goal.Target:N0}",
            GoalType.ToolMastery => $"Tool mastery {goal.Target:N0}",
            GoalType.Cosmocredits => $"{goal.Target:N0} cosmocredits",
            GoalType.PlanetCredits => $"{goal.Target:N0} {PlanetName(goal)} credits",
            GoalType.Dronebits => $"{goal.Target:N0} {PlanetName(goal)} dronebits",
            GoalType.MissionTimes => $"Mission times on {(goal.Planet == 0 ? "this planet" : MoonRegistery.GetDisplayName(goal.Planet))} ({goal.Target}x {goal.Turnin})",
            GoalType.OldGoldMissions => "All missions golded",
            _ => goal.Type.ToString(),
        };

        private static string PlanetName(AgendaGoal goal) => goal.Planet == 0 ? "planet" : MoonRegistery.GetDisplayName(goal.Planet);

        public static string TypeName(GoalType type) => type switch
        {
            GoalType.ToolLevel => "Tool level",
            GoalType.ClassLevel => "Class level",
            GoalType.ClassScore => "Class score",
            GoalType.ToolMastery => "Tool mastery",
            GoalType.Cosmocredits => "Cosmocredits",
            GoalType.PlanetCredits => "Planet credits",
            GoalType.Dronebits => "Dronebits",
            GoalType.MissionTimes => "Mission times",
            _ => type.ToString(),
        };

        #region The old agendas

        public static void ConvertConfig()
        {
            if (C.Agenda_Converted)
                return;

            C.Agenda_Goals.AddRange(Convert(C.Cosmic_Agenda));
            foreach (var profile in C.Agenda_Profiles)
                ConvertProfile(profile);

            C.Agenda_Converted = true;
            C.Save();
            IceLogging.Info($"Turned {C.Cosmic_Agenda.Count} old agenda rows into {C.Agenda_Goals.Count} goals, and went through {C.Agenda_Profiles.Count} saved ones");
        }

        public static void ConvertProfile(AgendaProfileInfo profile)
        {
            profile.Goals ??= new();
            profile.MissionList ??= new();
            profile.Description ??= "";
            if (profile.Goals.Count == 0)
                profile.Goals = Convert(profile.MissionList);

            // These can come from anywhere, so don't trust that everything is filled in
            profile.Goals.RemoveAll(x => x == null || !Enum.IsDefined(x.Type));
            foreach (var goal in profile.Goals)
            {
                goal.Jobs = (goal.Jobs ?? []).Where(CosmicHelper.SupportedJobs.Contains).Distinct().ToList();
                goal.Target = Math.Clamp(goal.Target, 1, MaxTarget(goal.Type));
                if (goal.Turnin is not (TurninState.Bronze or TurninState.Silver or TurninState.Gold))
                    goal.Turnin = TurninState.Gold;
                if (goal.Type == GoalType.MissionTimes)
                    goal.OnlyMine = false;
            }
        }

        public static List<AgendaGoal> Convert(List<AgendaInfo> old)
        {
            var goals = new List<AgendaGoal>();
            foreach (var row in old)
            {
                // Those never did anything
                if (row == null || row.SelectedOption == PlaylistOptions.None || Convert(row) is not { } goal)
                    continue;

                if (goals.LastOrDefault() is { } last && CanMerge(last, goal))
                    last.Jobs.AddRange(goal.Jobs);
                else
                    goals.Add(goal);
            }
            return goals;
        }

        private static AgendaGoal? Convert(AgendaInfo row)
        {
            var goal = new AgendaGoal
            {
                Jobs = [row.SelectedJob],
                // Relic Grind only sticks to your missions if you had that turned on
                OnlyMine = row.SelectedMode == ModeSelect.Standard || (row.SelectedMode == ModeSelect.RelicMode && C.XPRelicOnlyEnabled),
            };

            if (MoonRegistery.IsMaxRelicPlaylistGoal(row.SelectedOption))
                return Set(GoalType.ToolLevel, MoonRegistery.GetMaxRelicGoal(row.SelectedOption));

            switch (row.SelectedOption)
            {
                case PlaylistOptions.SelectedRelicLv: return Set(GoalType.ToolLevel, row.SelectedRelicLevel);
                case PlaylistOptions.ToolMaxExp:
                    goal.MaxToolXp = true;
                    return Set(GoalType.ToolLevel, MoonRegistery.HighestMaxRelicStage);
                case PlaylistOptions.ClassLevel: return Set(GoalType.ClassLevel, row.ClassLevel);
                case PlaylistOptions.ClassScore: return Set(GoalType.ClassScore, row.ClassScore);
                case PlaylistOptions.MasteryScore: return Set(GoalType.ToolMastery, row.ClassScore);
                case PlaylistOptions.CreditAmount: return Set(GoalType.Cosmocredits, row.CreditAmount);
                case PlaylistOptions.PlanetAmount: return Set(GoalType.PlanetCredits, row.PlanetAmount);
                case PlaylistOptions.DronebitAmount: return Set(GoalType.Dronebits, row.DronebitAmount);
                case PlaylistOptions.GoldClassMissions: return Set(GoalType.OldGoldMissions, 1);
                default: return null;
            }

            AgendaGoal Set(GoalType type, int target)
            {
                goal.Type = type;
                goal.Target = target;
                return goal;
            }
        }

        // The classes in a goal go by the class order, so it only gets merged if that doesn't change what gets done first
        private static bool CanMerge(AgendaGoal a, AgendaGoal b)
            => a.Type.IsPerClass() && a.Type == b.Type && a.Target == b.Target && a.MaxToolXp == b.MaxToolXp && a.OnlyMine == b.OnlyMine
            && !a.Jobs.Contains(b.Jobs[0]) && C.JobPrio.IndexOf(a.Jobs[^1]) < C.JobPrio.IndexOf(b.Jobs[0]);

        #endregion
    }
}
