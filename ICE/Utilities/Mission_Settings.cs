using System.Collections.Generic;

namespace ICE.Utilities
{
    internal static class Mission_Settings
    {
        // States that get set in the main Ui
        internal static bool StopAfterCurrent = false;
        internal static uint previousAbandonRank = 0;

        internal static ModeSelect Mode = ModeSelect.Standard;
        internal static uint SelectedJob = 8;

        // The last mission that got picked + why, so the ui can tell you
        internal static MissionPick? LastPick = null;
        internal sealed record MissionPick(uint MissionId, string Reason, DateTime Time);

        // Relic run started over IPC: one class to one tool stage, with the Researchingway turn-in and job swap.
        // Kept in memory only, so the user's agenda and settings are never touched or saved.
        internal static RelicRunInfo? RelicRun = null;
        internal static string RelicRunResult = "Idle";

        internal sealed record RelicRunInfo(uint Job, int TargetStage, uint BattleJob);

        // The agenda ICE works through: the relic run's single goal while one is active, else the user's own.
        internal static List<ConfigFiles.Config.AgendaInfo> Agenda => RelicRun is { } run
            ? [new() { SelectedJob = run.Job, SelectedMode = ModeSelect.RelicMode, SelectedOption = PlaylistOptions.SelectedRelicLv, SelectedRelicLevel = run.TargetStage }]
            : C.Cosmic_Agenda;

        // Gather Specifics
        internal static Vector2 previousMap = Vector2.Zero;
        internal static uint previousRouteId = 0;
        internal static int nodeCounter = 0;
        internal static int nodeTotal = 0;
        
        internal static uint item_collectableId = 0;
        internal static uint Collectable_BuffCount = 0;

        internal static Dictionary<string, uint> SkillUseAmount { get; set; } = new()
        {
            ["BoonIncrease2"] = 0,
            ["BoonIncrease1"] = 0,
            ["Tidings"] = 0,
            ["YieldII"] = 0,
            ["YieldI"] = 0,
            ["BountifulYieldII"] = 0,
            ["BonusIntegrityChance"] = 0,
            ["BonusIntegrity"] = 0,
            ["FieldMasteryIII"] = 0,
            ["FieldMasteryII"] = 0,
            ["FieldMasteryI"] = 0,
            ["FieldMasteryTemp"] = 0,
        };

        internal static bool Abandon = false;
        internal static bool AnimationLockAbandonState = false;
        internal static uint PossiblyStuck = 0;

        internal static Vector3? NearestCollectionPoint = null;

        internal static TurninState TurninState = TurninState.None;

        internal static void ResetNodeCounter()
        {
            nodeCounter = 0;
            nodeTotal = 0;
        }
        internal static void ResetCollectableState()
        {
            item_collectableId = 0;
        }

        public static Dictionary<uint, int> missionApperenceCount = new Dictionary<uint, int>();
        public static int rerollThreshold = 3;
    }
}
