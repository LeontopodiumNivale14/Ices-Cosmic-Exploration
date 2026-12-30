using System.Collections.Generic;
using FFXIVClientStructs.FFXIV.Client.Game.WKS;
using ICE.Utility_Ex;
using ICE.Utility_Ex.Sheets;

namespace ICE.Utilities.Cosmic_Helper;

public static partial class CosmicHelper
{
    public static CosmicInfo.MissionEntry CurrentMissionInfo => CosmicInfo.Missions[CurrentLunarMission];

    public enum Status
    {
        None,
        Completed,
        Gold,
    }

    public class MissionInfo
    {
        public uint Id { get; set; } = 0;
        public bool Enabled()
        {
            if (C.MissionConfig.TryGetValue(Id, out var config))
            {
                return config.Enabled;
            }
            else
            {
                C.MissionConfig[Id] = new();
                return false;
            }
        }
        public CosmicInfo.MissionEntry SheetInfo => CosmicInfo.Missions[Id];
    }

    /// <summary>
    /// Gives the current mission that is active
    /// </summary>
    public static unsafe uint CurrentLunarMission
    {
        get
        {
            try
            {
                var manager = WKSManager.Instance();
                if (manager == null)
                    return 0;

                return manager->State.CurrentMission.MissionUnitRowId;
            }
            catch (AccessViolationException)
            {
                IceLogging.Error("We're currently getting access violations with this, so returning 0");
                return 0;
            }
            catch (Exception)
            {
                IceLogging.Error("Welp. Somehow not getting it still. Exception exit");
                return 0;
            }
        }
    }

    public static unsafe uint CurrentBait()
    {
        var manager = WKSManager.Instance();
        if (manager == null)
            return 0;

        return manager->State.FishingBait;
    }
    public static unsafe uint CurrentIndividual()
    {
        var manager = WKSManager.Instance();
        if (manager == null)
            return 0;

        return manager->State.CurrentMission.CollectedIndividual;
    }

    public static unsafe uint CurrentTotal()
    {
        var manager = WKSManager.Instance();
        if (manager == null)
            return 0;

        return manager->State.CurrentMission.CollectedTotal;
    }
    // public static unsafe uint CurrentLunarDevelopment => ExcelHelper.DevGrade.GetRow(WKSManager.Instance()->DevGrade).Unknown6;
    public static unsafe uint CurrentLunarDevelopment = 0;

    public static int MaxXpKind = 7;

    public static Dictionary<int, string> ExpDictionary = new()
    {
        { 1, "I" },
        { 2, "II" },
        { 3, "III" },
        { 4, "IV" },
        { 5, "V" },
        { 6, "VI" },
        { 7, "VII" },
    };

    public class Dronebit
    {
        public uint creditId { get; set; } = 0;
        public uint boxId { get; set; } = 0;
    }
    public class TokenInfo
    {
        public uint tokenId { get; set; } = 0;
        public uint bookletId { get; set; } = 0;
        public uint mountId { get; set; } = 0;
    }

    // General use functions used across the codebase, specifically tied to cosmic related functions
    public static void OpenStellarMission()
    {
        if (GenericHelpers.TryGetAddonMaster<AddonMaster.WKSHud>("WKSHud", out var hud) && hud.IsAddonReady)
        {
            if (GenericHelpers.TryGetAddonMaster<AddonMaster.WKSMissionInfomation>("WKSMissionInfomation", out var missionInfo) && missionInfo.IsAddonReady)
            {
                return;
            }
            else
            {
                if (IceThrottler.Throttle("Opening Stellar Missions"))
                {
                    IceLogging.Debug("Opening Mission Menu");
                    hud.Mission();
                }
            }
        }
    }

    public class ClassInfo
    {
        public int Score { get; set; } = 0;
        public int Mastery { get; set; } = 0;
        public int Stage_Current { get; set; } = 0;
        public int Stage_Next { get; set; } = 0;
        public Dictionary<int, ExpInfo> CurrentExp { get; set; } = new();
    }

    public class ExpInfo
    {
        public string Name { get; set; } = "";
        public int Current { get; set; } = 0;
        public int Needed { get; set; } = 0;
        public int Max { get; set; } = 0;
    }

    // The game only has any of this while you're on one of the planets, so no point in asking anywhere else (or while it's loading)
    private static bool CanAskGame => Player.Available && PlayerHelper.IsInCosmicZone();

    /// <summary>Everything is at 0 with no xp if you're not on a planet</summary>
    public static unsafe Dictionary<uint, ClassInfo> Cosmic_ClassInfo()
    {
        Dictionary<uint, ClassInfo> cosmicClassInfo = new()
        {
            [8] = new(),
            [9] = new(),
            [10] = new(),
            [11] = new(),
            [12] = new(),
            [13] = new(),
            [14] = new(),
            [15] = new(),
            [16] = new(),
            [17] = new(),
            [18] = new(),
        };

        if (!CanAskGame)
            return cosmicClassInfo;

        var wksManagerPtr = WKSManager.Instance();
        if (wksManagerPtr == null)
        {
            if (IceThrottler.Throttle("Throttling log message", 3000))
                IceLogging.Error("WKSManager returned null");
            return cosmicClassInfo;
        }

        var wks = wksManagerPtr;
        var researchModule = wks->ResearchModule;

        if (researchModule == null || !researchModule->IsLoaded)
        {
            if (IceThrottler.Throttle("Throttling log message", 3000))
                IceLogging.Error("Research Module has returned null");
            return cosmicClassInfo;
        }

        // Use original pointer only for member function calls
        var researchModuleFuncs = researchModule;

        for (int i = 0; i < 11; i++)
        {
            uint jobId = (uint)i + 8;
            byte toolClassId = (byte)(jobId - 7);
            byte arrayIndex = (byte)(toolClassId - 1);

            var score = wks->State.Scores[arrayIndex];
            var currentStage = researchModule->CurrentStages[arrayIndex];
            // Cap next stage by current hub (Auxesia allows higher than old flat 17).
            var maxStage = MoonRegistery.GetMaxRelicStage((uint)Svc.ClientState.TerritoryType);
            var nextStage = currentStage >= maxStage
                ? maxStage
                : (byte)(currentStage + 1);

            // Mastery Score. Because ofc it's stored as a fucking item
            var masteryScore = 0;
            if (ExcelHelper.WKSScoreListSheet.TryGetRow((uint)i, out var scoreListSheet))
            {
                // Far right column aka Unknown5
                var masteryItem = scoreListSheet.Unknown5;
                PlayerHelper.GetItemCount(masteryItem, out masteryScore);
            }

            ClassInfo entry = new()
            {
                Score = score,
                Mastery = masteryScore,
                Stage_Current = currentStage,
                Stage_Next = nextStage,
            };

            for (byte type = 1; type <= MaxXpKind; type++)
            {
                if (!researchModuleFuncs->IsTypeAvailable(toolClassId, type))
                {
                    break;
                }

                entry.CurrentExp[type] = new()
                {
                    Name = ExpDictionary.TryGetValue(type, out var expName) ? expName : "???",
                    Needed = researchModuleFuncs->GetNeededAnalysis(toolClassId, type),
                    Current = researchModuleFuncs->GetCurrentAnalysis(toolClassId, type),
                    Max = researchModuleFuncs->GetMaxAnalysis(toolClassId, type),
                };
            }

            cosmicClassInfo[jobId] = entry;
        }

        return cosmicClassInfo;
    }
    /// <summary>
    /// How badly each kind of tool xp is needed. 1 = have none of it, 0 (or less) = done <br></br>
    /// Goes off of what the next stage needs, and once that's all done it's how far off you are from the max
    /// </summary>
    public static Dictionary<int, float> RelicUrgency(ClassInfo classInfo)
    {
        static float Missing(int current, int goal) => goal > 0 ? 1f - (float)current / goal : 0f;

        if (classInfo.Stage_Current != classInfo.Stage_Next)
        {
            var needed = classInfo.CurrentExp.ToDictionary(x => x.Key, x => Missing(x.Value.Current, x.Value.Needed));
            if (needed.Any(x => x.Value > 0))
                return needed;
        }

        return classInfo.CurrentExp.ToDictionary(x => x.Key, x => Missing(x.Value.Current, x.Value.Max));
    }
    public unsafe static void Update_MissionCompletion()
    {
        // Not on a planet, so the game doesn't know. Leaves what CosmicProgress remembered instead of making it look like you did nothing
        if (!CanAskGame || WKSManager.Instance() == null)
            return;

        foreach (var (missionId, mission) in CosmicInfo.Missions)
            mission.CompletionStatus = CosmicHandler.MissionStatus(missionId);
    }

    /// <summary>Counts gold vs total for missions that are not provisional or critical on a hub/job.</summary>
    public static (int Golded, int Total) CountStandardMissionGold(uint jobId, uint territoryId)
    {
        int golded = 0, total = 0;
        foreach (var (_, info) in CosmicInfo.Missions)
        {
            if (info.MapInfo.TerritoryId != territoryId || !info.Jobs.Contains(jobId))
                continue;
            if (info.IsProvisional || info.IsCritical)
                continue;

            total++;
            if (info.CompletionStatus == Status.Gold)
                golded++;
        }

        return (golded, total);
    }

    public static bool AllStandardMissionsGolded(uint jobId, uint territoryId)
    {
        var (golded, total) = CountStandardMissionGold(jobId, territoryId);
        return total > 0 && golded == total;
    }

    public static unsafe bool Task_UpdateRelicMissionInfo()
    {
        string tag = "Task: Update Cosmic Info";

        if (PlayerHelper.IsScreenReady())
        {
            var wksManagerPtr = WKSManager.Instance();
            if (wksManagerPtr == null)
            {
                if (IceThrottler.Throttle("Update Stats"))
                    IceLogging.Verbose("Waiting for the wksManager to be loaded", tag);

                return false;
            }
            else
            {
                Update_MissionCompletion();
                // IceLogging.Verbose("Updated cosmic dictionary to have proper values", tag);
                return true;
            }
        }
        else
        {
            IceLogging.Verbose("Waiting for screen to be ready...", tag);
            return false;
        }
    }
}
