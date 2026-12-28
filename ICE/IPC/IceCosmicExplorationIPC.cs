using ChillCore.IPC;
using FFXIVClientStructs.FFXIV.Client.UI.Misc;
using ICE.Utilities.Cosmic_Helper;
using ICE.Utility_Ex;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace ICE.IPC;

public class IceCosmicExplorationIPC
{
    public IceCosmicExplorationIPC()
    {
        IceIPC.Init(this);
    }

    /// <summary>
    /// Fires whenever a mission is completed.
    /// </summary>
    [IceIPCEvent("MissionCompleted")] public Action MissionCompleted = null!;

    // Function to fire off whenever I complete the mission
    public void NotifyMissionCompleted()
    {
        if (MissionCompleted == null)
        {
            IceLogging.Error("MissionCompleted IPC event was not initialized by IceIPC.Init");
            return;
        }

        try
        {
            MissionCompleted.Invoke();
        }
        catch (Exception ex)
        {
            IceLogging.Error($"A subscriber threw on MissionCompleted: {ex.Message}");
        }
    }


    [IceIPC] public bool IsRunning()
    {
        return SchedulerMain.State != IceState.Idle;
    }
    [IceIPC] public void Enable()
    {
        SchedulerMain.EnablePlugin();
    }
    [IceIPC] public void Disable()
    {
        IceLogging.Info("We were told to stop via IPC");
        SchedulerMain.DisablePlugin();
    }
    /// <summary>
    /// Adds the following missions to your mission list
    /// </summary>
    /// <param name="missionId"></param>
    [IceIPC] public void AddMissions(HashSet<uint> missionId)
    {
        foreach (var id in missionId)
        {
            C.MissionConfig[id].Enabled = true;
        }
        C.Save();
    }

    /// <summary>
    /// Disables/Removes the missions from being selected
    /// </summary>
    /// <param name="missionIds"></param>
    [IceIPC] public void RemoveMissions(HashSet<uint> missionIds)
    {
        foreach (var id in missionIds)
        {
            C.MissionConfig[id].Enabled = false;
        }
        C.Save();
    }

    /// <summary>
    /// Toggle the following missions states
    /// </summary>
    /// <param name="missionIds"></param>
    [IceIPC] public void ToggleMissions(HashSet<uint> missionIds)
    {
        foreach (var id in missionIds)
        {
            C.MissionConfig[id].Enabled = !C.MissionConfig[id].Enabled;
        }
        C.Save();
    }
    /// <summary>
    /// Sets only the missions in the hashset to enabled, everything else will be false
    /// </summary>
    /// <param name="missionIds"></param>
    [IceIPC] public void OnlyMissions(HashSet<uint> missionIds)
    {
        foreach (var mission in C.MissionConfig.Where(x => x.Value.Enabled))
        {
            mission.Value.Enabled = false;
        }

        foreach (var id in missionIds)
        {
            if (C.MissionConfig.TryGetValue(id, out var mission))
            {
                mission.Enabled = true;
            }
        }
        C.Save();
    }

    /// <summary>
    /// Clears all missions that you have enabled
    /// </summary>
    [IceIPC] public void ClearAllMissions()
    {
        foreach (var mission in C.MissionConfig)
        {
            mission.Value.Enabled = false;
        }
        C.Save();
    }

    /// <summary>
    /// Opens the map and flags/shows a radius of where the mission's gathering point is
    /// </summary>
    /// <param name="id"></param>
    [IceIPC] public void FlagMissionArea(uint id)
    {
        var info = CosmicInfo.Missions.FirstOrDefault(x => x.Key == id);
        if (info.Value == default) return;
        if (info.Value.MapInfo.MarkerId == 0) return;

        Utils.SetGatheringRing(info.Value.MapInfo.TerritoryId, (int)info.Value.MapInfo.MapPosition.X, (int)info.Value.MapInfo.MapPosition.Y, info.Value.MapInfo.Radius, info.Value.Name);
    }

    /// <summary>
    /// General way of changing settings states. 
    /// </summary>
    /// <param name="config"></param>
    /// <param name="state"></param>
    [IceIPC] public void ChangeSetting(string config, bool state)
    {
        IceLogging.Info($"Setting: {config}, state: {state}");
        switch (config)
        {
            case "OnlyGrabMission": C.OnlyGrabMission_Debug = state; break;
            case "StopAfterCurrent": Mission_Settings.StopAfterCurrent = state; break;
            case "StopOnceHitCosmoCredits": C.StopOnceHitCosmoCredits = state; break;
            case "StopOnceHitLunarCredits": C.StopOnceHitLunarCredits = state; break;
            case "XPRelicGrind": C.SelectedMode = ModeSelect.RelicMode; break;
            default: return;
        }
        C.Save();
    }

    /// <summary>
    /// Ability to change the amounts on certain things.
    /// </summary>
    /// <param name="config"></param>
    /// <param name="amount"></param>
    [IceIPC] public void ChangeSettingAmount(string config, int amount)
    {
        switch (config)
        {
            case "CosmoCreditsCap": C.CosmoCreditsCap = amount; break;
            case "LunarCreditsCap": C.LunarCreditsCap = amount; break;
            default: return;
        }
        C.Save();
    }

    /// <summary>
    /// Returns the current state(s) that ICE is currently in a string format. 
    /// </summary>
    /// <returns></returns>
    [IceIPC] public string CurrentState()
    {
        return SchedulerMain.State.ToString();
    }

    [IceIPC] public uint CurrentMission()
    {
        return CosmicHelper.CurrentLunarMission;
    }

    // Bumped when the relic-run calls below change shape.
    [IceIPC] public int ApiVersion() => 1;

    /// <summary>
    /// Runs relic mode for one class up to a tool stage, including the Researchingway turn-in with a swap to
    /// <paramref name="battleJob"/> (the tool can't be handed in while equipped). Nothing is saved: the user's
    /// agenda and settings are untouched. Call on the framework thread. Returns false (with the reason in
    /// <see cref="RelicRunStatus"/>) when the run can't start.
    /// </summary>
    [IceIPC] public bool StartRelicRun(uint job, int targetStage, uint battleJob)
    {
        var refusal = RelicRunRefusal(job, targetStage, battleJob);
        if (refusal != null)
        {
            Mission_Settings.RelicRunResult = $"Stopped: {refusal}";
            IceLogging.Info($"Relic run refused over IPC: {refusal}");
            return false;
        }

        Mission_Settings.RelicRun = new(job, targetStage, battleJob);
        Mission_Settings.RelicRunResult = "Running";
        IceLogging.Info($"Relic run started over IPC: job {job} to stage {targetStage}, turn-in swap to job {battleJob}");
        SchedulerMain.EnablePlugin(relicRun: true);
        return true;
    }

    /// <summary>
    /// "Idle", "Running", "Done" (the target stage was reached) or "Stopped: reason".
    /// </summary>
    [IceIPC] public string RelicRunStatus()
    {
        CheckRelicRunEnded();
        return Mission_Settings.RelicRunResult;
    }

    /// <summary>
    /// Stops ICE only if the current run was started by <see cref="StartRelicRun"/>.
    /// </summary>
    [IceIPC] public void StopRelicRun()
    {
        if (Mission_Settings.RelicRun == null)
        {
            return;
        }

        IceLogging.Info("Relic run stopped over IPC");
        SchedulerMain.DisablePlugin();
        EndRelicRun("Stopped: stopped by the caller");
    }

    // ICE goes idle from many places, so the end of a run is read here, from the always-running tick and the status call.
    internal static void CheckRelicRunEnded()
    {
        if (Mission_Settings.RelicRun is not { } run || SchedulerMain.State != IceState.Idle)
        {
            return;
        }

        var stage = CosmicHelper.Cosmic_ClassInfo().TryGetValue(run.Job, out var info) ? info.Stage_Current : 0;
        EndRelicRun(stage >= run.TargetStage ? "Done" : $"Stopped: ICE stopped at stage {stage} (see ICE's log)");
    }

    private static void EndRelicRun(string result)
    {
        Mission_Settings.RelicRun = null;
        Mission_Settings.RelicRunResult = result;
    }

    // Everything that would otherwise make the run loop forever is refused up front.
    private static unsafe string? RelicRunRefusal(uint job, int targetStage, uint battleJob)
    {
        if (SchedulerMain.State != IceState.Idle)
            return "ICE is already running";
        if (job is < 8 or > 18)
            return "not a crafter or gatherer";
        if (!Player.Available || (uint)Player.Job != job)
            return "the player must be on that class";
        if (!PlayerHelper.IsInCosmicZone())
            return "not in a Cosmic Exploration zone";
        if (battleJob is 0 or (>= 8 and <= 18))
            return "the turn-in needs a battle job to take the tool off";

        var gearsets = RaptureGearsetModule.Instance();
        var hasGearset = false;
        foreach (ref var gearset in gearsets->Entries)
        {
            if (gearsets->IsValidGearset(gearset.Id) && gearset.ClassJob == battleJob)
            {
                hasGearset = true;
                break;
            }
        }

        if (!hasGearset)
            return "no gearset for the battle job";
        if (!CosmicHelper.Cosmic_ClassInfo().TryGetValue(job, out var info) || info.Stage_Current < 1 || info.CurrentExp.Count == 0)
            return "the class has no cosmic tool yet, or its research hasn't loaded";
        if (targetStage <= info.Stage_Current)
            return "the class is already at that stage";
        if (targetStage > MoonRegistery.GetMaxRelicStage((uint)Svc.ClientState.TerritoryType))
            return "this zone can't take the tool that far";
        return null;
    }
}
