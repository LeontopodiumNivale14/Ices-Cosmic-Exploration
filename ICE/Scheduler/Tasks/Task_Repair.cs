using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.Types;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Component.GUI;
using ICE.Utilities.Cosmic_Helper;
using ICE.Utility_Ex;

namespace ICE.Scheduler.Tasks
{
    internal static class Task_Repair
    {
        public static void Enqueue()
        {
            if (PlayerHelper.AnyNeedsRepair(Char_Info.RepairPercent) && Char_Info.RepairAllGear)
            {
                P.TaskManager.EnqueueMulti
                (
                    new(OpenSelfRepair, "Opening the self repair window"),
                    new(SelfRepair_All, "Executing the self repair"),
                    new(CloseRepair, "Closing Self Repair"),
                    new(() => SchedulerMain.State = IceState.GrabMission)
                );
            }
            else if (PlayerHelper.NeedsRepair(Char_Info.RepairPercent))
            {
                var currentJob = (uint)Player.Job;

                P.TaskManager.EnqueueMulti
                (
                    new(OpenSelfRepair, "Opening the self repair window"),
                    new(SelfRepair, "Executing the self repair"),
                    new(CloseRepair, "Closing Self Repair"),
                    new(() =>  SchedulerMain.State = IceState.GrabMission)
                );
            }
        }
        public static unsafe bool? RepairAtNpc()
        {
            var zoneId = Player.Territory;
            IGameObject? gameObject = null;

            if (NpcData.TryGetNpc(Player.Territory.RowId, NpcData.NpcType.Repair, out var npcEntry))
            {
                Utils.TryGetObjectByDataId(npcEntry.NpcId, out gameObject);
            }

            var currentTarget = Svc.Targets.Target;
            var repairAmount = Char_Info.RepairPercent;

            IceLogging.Debug($"{!PlayerHelper.NeedsRepair(99.9f)} | {!(PlayerHelper.AnyNeedsRepair(99.9f) && Char_Info.RepairAllGear)}");

            if (!PlayerHelper.NeedsRepair(99.9f) && !(PlayerHelper.AnyNeedsRepair(99.9f) && Char_Info.RepairAllGear))
            {
                IceLogging.Debug("Repair Complete! Finishing task and closing window");
                return true;
            }
            else if (GenericHelpers.TryGetAddonMaster<AddonMaster.Repair>("Repair", out var repair) && repair.IsAddonReady)
            {
                if (PlayerHelper.NeedsRepair(repairAmount) || (PlayerHelper.AnyNeedsRepair(99.9f) && Char_Info.RepairAllGear))
                {
                    if (GenericHelpers.TryGetAddonMaster<SelectYesno>("SelectYesno", out var Yesno) && Yesno.IsAddonReady)
                    {
                        if (IceFrameThrottler.Throttle("Saying yes to the gil"))
                            Yesno.Yes();
                    }
                    else if (IceThrottler.Throttle("Sending Repair Request", 2000))
                    {
                        if (C.RepairAllGear)
                        {
                            IceLogging.Debug("Firing off callbacl to repair all", "Self Repair Task: All");
                            GenericHandlers.FireCallback("Repair", true, 1);
                        }
                        else
                        {
                            IceLogging.Debug("Repair Callback", "[Self Repair Task]");
                            repair.RepairAll();
                        }
                    }
                }
            }
            else if (GenericHelpers.TryGetAddonByName<AtkUnitBase>("SelectIconString", out var iconString) && GenericHelpers.IsAddonReady(iconString))
            {
                if (IceFrameThrottler.Throttle("Firing off repair string"))
                {
                    IceLogging.Debug("Selecting repair from vendor", "[Self Repair Task]");
                    ChillCore.Automation.Callback.Fire(iconString, true, 6);
                }
            }
            else
            {
                if (IceThrottler.Throttle("Attempting to target the repair NPC + Interact"))
                {
                    Utils.TargetgameObject(gameObject);
                    Utils.InteractWithObject(gameObject);
                }
            }

            return false;
        }
        public unsafe static bool? OpenSelfRepair()
        {
            if (C.Stop_DarkMatter && PlayerHelper.GetItemCount(Utils.DarkMatter_8Id, out var dmCount) && dmCount < Char_Info.Minimum_DarkMatter)
            {
                IceLogging.ChatInfo("We've ran below the amount of dark matter we want to have, and we can't repair. So we're just hard stopping", "[I.C.E.] Task: Self Repair");
                SchedulerMain.State = IceState.Idle;
                RunStatus.Stopped("You have less dark matter than you want to keep, so it can't repair");
                P.TaskManager.Tasks.Clear();
                return true;
            }

            if (GenericHelpers.TryGetAddonByName<AtkUnitBase>("Repair", out var x) && GenericHelpers.IsAddonReady(x))
            {
                return true;
            }

            if (IceThrottler.Throttle("Opening Self Repair", 1000))
                ActionManager.Instance()->UseAction(ActionType.GeneralAction, 6);
            return false;
        }
        public unsafe static bool? SelfRepair()
        {
            if (!PlayerHelper.NeedsRepair(Char_Info.RepairPercent))
            {
                return true;
            }
            else if (Svc.Condition[ConditionFlag.Mounted])
            {
                if (IceThrottler.Throttle("Attempting to dismount for repairing"))
                {
                    IceLogging.Debug("Dismounting for self repair", "[Self Repair Task]");
                    ActionManager.Instance()->UseAction(ActionType.GeneralAction, 9);
                }
            }
            else if (GenericHelpers.TryGetAddonByName<AtkUnitBase>("SelectYesno", out var addon) && GenericHelpers.IsAddonReady(addon))
            {
                if (IceFrameThrottler.Throttle("SelectYesnoThrottle", 300))
                {
                    IceLogging.Debug("SelectYesno Callback", "Self Repair Task");
                    ChillCore.Automation.Callback.Fire(addon, true, 0);
                }
            }
            else if (GenericHelpers.TryGetAddonByName<AtkUnitBase>("Repair", out var addon2) && GenericHelpers.IsAddonReady(addon2))
            {
                if (IceFrameThrottler.Throttle("Firing off repair request", 300))
                {
                    IceLogging.Debug("Repair Callback", "[Self Repair Task]");
                    ChillCore.Automation.Callback.Fire(addon2, true, 0);
                }
            }
            return false;
        }
        public unsafe static bool? SelfRepair_All()
        {
            string tag = "Self Repair: All";

            if (!PlayerHelper.AnyNeedsRepair(Char_Info.RepairPercent))
            {
                if (Svc.Condition[ConditionFlag.Occupied39])
                {
                    if (IceThrottler.Throttle("Waiting for repair"))
                        IceLogging.Verbose("Waiting for us to finish repairs", tag);

                    return false;
                }
                else
                {
                    IceLogging.Debug("All gear has been repaired, continuing", tag);
                    return true;
                }
            }
            else if (Svc.Condition[ConditionFlag.Mounted])
            {
                if (IceThrottler.Throttle("Attempting to dismount for repairing"))
                {
                    IceLogging.Debug("Dismounting for self repair", tag);
                    ActionManager.Instance()->UseAction(ActionType.GeneralAction, 9);
                }
            }
            else if (Svc.Condition[ConditionFlag.Occupied39])
            {
                if (IceThrottler.Throttle("Waiting for repair"))
                    IceLogging.Verbose("Waiting for us to finish repairs", tag);
            }
            else if (GenericHelpers.TryGetAddonByName<AtkUnitBase>("SelectYesno", out var addon) && GenericHelpers.IsAddonReady(addon))
            {
                if (IceFrameThrottler.Throttle("SelectYesnoThrottle", 300))
                {
                    IceLogging.Debug("SelectYesno Callback", tag);
                    ChillCore.Automation.Callback.Fire(addon, true, 0);
                }
            }
            else if (GenericHelpers.TryGetAddonByName<AtkUnitBase>("Repair", out var addon2) && GenericHelpers.IsAddonReady(addon2))
            {
                if (IceFrameThrottler.Throttle("Firing off repair request", 300))
                {
                    IceLogging.Debug("Repair Callback", tag);
                    ChillCore.Automation.Callback.Fire(addon2, true, 1);
                }
            }
            return false;
        }
        public unsafe static bool? CloseRepair()
        {
            if (GenericHelpers.TryGetAddonMaster<SelectYesno>("SelectYesno", out var Yesno) && Yesno.IsAddonReady)
            {
                if (IceFrameThrottler.Throttle("Closing surprise repair window"))
                {
                    ChillCore.Automation.Callback.Fire(Yesno.Base, true, -1);
                }
            }
            // else if (GenericHelpers.TryGetAddonMaster<>)
            else if (GenericHelpers.TryGetAddonByName<AtkUnitBase>("Repair", out var repairWindow))
            {
                if (GenericHelpers.IsAddonReady(repairWindow))
                {
                    if (IceThrottler.Throttle("Attempting to close out the repair window", 300))
                    {
                        IceLogging.Debug("Closing the repair window", "[Repair Task]");
                        ChillCore.Automation.Callback.Fire(repairWindow, true, -1);
                    }
                }
                else
                {
                    return true;
                }
            }

            return false;
        }


    }
}
