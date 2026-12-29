using Dalamud.Game.ClientState.Conditions;
using ChillCore.Automation;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.System.Framework;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using FFXIVClientStructs.FFXIV.Component.GUI;
using System.Collections.Generic;
using Callback = ChillCore.Automation.Callback;
using Time = (int start, int end);

namespace ICE.Scheduler.Handlers;

internal static unsafe class PlayerHandlers
{
    private static readonly uint stellarSprintID = 4398;

    public static unsafe bool IsMoving()
    {
        return AgentMap.Instance()->IsPlayerMoving;
    }
    public static bool PlayerFirstCosmicZone = false;
    public static uint lastTerritory = 0;

    internal static unsafe void Tick()
    {
        var playerTerritory = Player.Territory.RowId;
        /*
        if (lastTerritory != playerTerritory)
        {
            lastTerritory = playerTerritory;
            if (PlayerHelper.IsInCosmicZone())
            {
                if (C.ShowOverlay && !P.overlayWindow.IsOpen)
                    P.overlayWindow.IsOpen = true;
            }
        }
        */

        if (C.MoonSprint 
            && PlayerHelper.IsInCosmicZone()
            && !PlayerHelper.HasStatusId(stellarSprintID) 
            && Svc.Condition[ConditionFlag.NormalConditions]
            && IsMoving() 
            && PlayerHelper.UsingSupportedJob())
        {
            UseSprint();
        }

        if ((!PlayerHelper.IsInCosmicZone()) && SchedulerMain.State != IceState.Idle && !Task_Travel.ChangingPlanet)
        {
            DisablePlugin();
        }

        if (PlayerHelper.HasStatusId(4409) && C.RemoveStellarStatus)
        {
            if (IceThrottler.Throttle("Turning off Stellar Buff"))
                StatusManager.ExecuteStatusOff(4409);
        }

        if (GenericHelpers.TryGetAddonByName<AtkUnitBase>("WKSReward", out var addon) && GenericHelpers.IsAddonReady(addon))
        {
            if (C.HideRewardWindow)
            {
                if (IceThrottler.Throttle("Closing the reward popup"))
                {
                    GenericHandlers.FireCallback("WKSReward", true, -1);
                }
            }
        }

        if (C.StartUponEnterMoon)
        {
            if (PlayerHelper.IsInCosmicZone() && !PlayerFirstCosmicZone)
            {
                PlayerFirstCosmicZone = true;

                // Already running means that we traveled here ourselves, and pressing start again would reset that run
                if (SchedulerMain.State == IceState.Idle && Task_Travel.Status != TravelStatus.Traveling)
                {
                    P.TaskManager.EnqueueDelay(1000);
                    P.TaskManager.Enqueue(() => InitiateFirstCosmic(), "Waiting for player to be available");
                }
            }
            if (PlayerFirstCosmicZone && !PlayerHelper.IsInCosmicZone())
                PlayerFirstCosmicZone = false;
        }

    }

    private static bool? InitiateFirstCosmic()
    {
        if (Player.Interactable && Player.Available)
        {
            if (SchedulerMain.State == IceState.Idle)
                SchedulerMain.EnablePlugin();
            return true;
        }

        return false;
    }

    internal static void DisablePlugin()
    {
        if (SchedulerMain.State != IceState.Idle)
        {
            P.TaskManager.Abort();
            SchedulerMain.DisablePlugin();
            RunStatus.Stopped("You left the planet, or there was a loading screen that I didn't expect");
        }
        PlayerFirstCosmicZone = false;
    }

    private static void UseSprint()
    {
        var am = ActionManager.Instance();
        var isSprintReady = am->GetActionStatus(ActionType.GeneralAction, 4) == 0;

        if (isSprintReady) am->UseAction(ActionType.GeneralAction, 4);
    }

    /// <summary>
    ///
    /// </summary>
    /// <returns>Hours[long], Minutes[long]</returns>
    private static (long, long) GetEorzeaTime()
    {
        var eorzeaTime = Framework.Instance()->ClientTime.EorzeaTime;
        long hours = eorzeaTime / 3600 % 24;
        long minutes = eorzeaTime / 60 % 60;
        return (hours, minutes);
    }
}
