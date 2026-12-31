using Dalamud.Game.ClientState.Conditions;
using FFXIVClientStructs.FFXIV.Client.Game;
using ICE.Scheduler.Handlers.PictoStuff;
using ICE.Utilities.Cosmic_Helper;
using ICE.Utilities.GatheringHelper;
using ICE.Utilities.GatheringHelper.RouteLoader;

namespace ICE.Scheduler.Tasks
{
    /// <summary>
    /// The steps that get you to a spot, mounts and getting unstuck included. Call these every tick, inside of a task. <br></br>
    /// To queue up a whole trip (or go to another planet) use <see cref="Task_Travel"/>
    /// </summary>
    internal static class Task_NavmeshMove
    {
        private const float navmeshTolerance = 0.25f;
        private const float distanceToBeStuck = 1.0f;
        private const int mountGiveUpMs = 5000;

        private static Vector3 lastPosition = Vector3.Zero;
        private static DateTime whenStarted = DateTime.Now;
        private static DateTime lastTimeTracked = DateTime.Now;
        private static bool isJumpInProgress = false;
        private static long mountGiveUpAt = 0;

        /// <summary>
        /// Walks to a spot. Call it every tick, true once we're there
        /// </summary>
        /// <param name="waitForBusy">true = walk the whole route, false = stop as soon as we're within <paramref name="distance"/></param>
        /// <param name="npcLoc">What the distance gets measured to, if that's not the spot we're walking to</param>
        /// <param name="stayOnSpot">true = if the route stops too far from <paramref name="npcLoc"/>, get closer to the spot instead of to that</param>
        /// <param name="travel">true = MappingTheRealm gets to pick how we get there (aethernet and so on), false = only walk. vnavmesh always walks</param>
        public static bool Task_NavTo(Vector3 pos, bool waitForBusy = true, float distance = 2.0f, bool stayMounted = false, Vector3? npcLoc = null, bool travel = false, bool stayOnSpot = false)
        {
            const string tag = "Navmesh: Walk To";

            if (!Movement.Installed)
            {
                IceLogging.Info("We seem to be missing MappingTheRealm and navmesh... so we're just going to exit here", tag);
                return true;
            }

            // Loading screen, so there's nothing to do or measure yet
            if (!Player.Available)
                return false;

            if (!Movement.IsReady())
            {
                Utils.VnavBuildInfo();
                return false;
            }

            CloseExtraWindows();

            // MappingTheRealm handles the whole trip itself then, mounting included
            bool handsOff = travel && Movement.UsesMappingTheRealm;

            var target = npcLoc ?? pos;
            float distanceToTarget = Player.DistanceTo(target);

            if (C.CrazyTaxiArrow)
                PictoManager.DrawArrowToward(target);

            // The cosmoliner is doing the moving, so stay out of its way
            if (!handsOff && Svc.Condition[ConditionFlag.Unknown101])
            {
                if (Movement.IsRunning())
                    Movement.Stop();

                ResetInfo();
                return false;
            }

            if (Movement.IsRunning())
            {
                WhileWalking(distanceToTarget, waitForBusy, distance, stayMounted);
                return false;
            }

            if (Player.IsJumping)
                return false;

            if (distanceToTarget < distance)
                return HasArrived(stayMounted, distanceToTarget, distance);

            // It can stop up to 1.5 short of the spot, and going there again won't get us any closer
            if (Movement.UsesMappingTheRealm && Movement.FinishedAt(pos))
            {
                if (npcLoc == null)
                    return HasArrived(stayMounted, distanceToTarget, distance);

                if (IceThrottler.Throttle("Telling navmesh to start"))
                {
                    IceLogging.Debug($"Route is done but we're still {distanceToTarget:N2} away, moving closer", tag);

                    // Anywhere this close to the spot is still within range of the target
                    float around = distance - Vector3.Distance(pos, npcLoc.Value);
                    if (stayOnSpot && around > 0)
                        Movement.StartNear(pos, MathF.Max(around, 0.5f));
                    else
                        Movement.StartNear(npcLoc.Value, distance);
                }
                return false;
            }

            if (!handsOff && NeedsMountFirst(distanceToTarget))
                return false;

            if (IceThrottler.Throttle("Telling navmesh to start"))
            {
                IceLogging.Debug("Telling navmesh to start pathfinding", tag);
                if (handsOff ? Movement.StartTravel(pos) : Movement.Start(pos, navmeshTolerance))
                {
                    whenStarted = DateTime.Now;
                    ResetInfo();
                    IceLogging.DestinationLogs.Log(pos);
                }
            }

            return false;
        }

        // The node we've picked a spot for. Has to be remembered, or we'd be walking to a new random spot every tick
        private static (uint NodeId, Vector3 Spot)? gatherSpot;

        public static void ResetGatherMove() => gatherSpot = null;

        /// <summary>Walks to a random spot in the node's fan, close enough to gather from it. Call it every tick, true once we're there</summary>
        public static bool Task_GatherMove(NodeInfo node, bool waitForBusy = true, float distance = 3.5f, bool stayMounted = false)
        {
            // Finding the ground needs the mesh, so let that load before we pick a spot
            if (gatherSpot?.NodeId != node.NodeId && Movement.Installed && (!Player.Available || !Movement.IsReady()))
                return Task_NavTo(node.Position, waitForBusy, distance, stayMounted);

            if (gatherSpot?.NodeId != node.NodeId)
                gatherSpot = (node.NodeId, GatherFan.RandomPosition(node));

            if (!Task_NavTo(gatherSpot.Value.Spot, waitForBusy, distance, stayMounted, node.Position, stayOnSpot: true))
                return false;

            gatherSpot = null;
            return true;
        }

        /// <summary>Goes to one of the npc's on the planet that we're on, from anywhere on it. Call it every tick, true once we're close enough to talk to them</summary>
        public static bool Task_NavToNpc(NpcData.NpcType type, float distance = 5)
        {
            string tag = $"Navmesh: Walk To {type} NPC";

            if (!NpcData.TryGetNpc(Player.Territory.RowId, type, out var npc))
            {
                if (IceThrottler.Throttle("Error message: NPC", 5000))
                    IceLogging.Error("Hey! We don't have this npc coded yet, which means I forgot bout it, could you let me know\n" +
                                     $"Planet Territory ID: {Player.Territory.RowId}", tag);
                return false;
            }

            if (!Task_NavTo(NpcData.GetRandomPointInCircle(npc.Location_Circle, 0.5f), distance: distance, npcLoc: npc.Location_Npc, travel: true))
            {
                if (IceThrottler.Throttle("NPC move message", 1000))
                    IceLogging.Verbose($"On our way. Current distance: {Player.DistanceTo(npc.Location_Npc):N2}", tag);
                return false;
            }

            IceLogging.Debug("We're close enough to the npc! Continuing on", tag);
            return true;
        }

        private static void WhileWalking(float distanceToTarget, bool waitForBusy, float distance, bool stayMounted)
        {
            // Done with our unstuck jump, so start over from here
            if (isJumpInProgress && !Player.IsJumping)
            {
                Movement.Stop();
                isJumpInProgress = false;
                return;
            }

            if (IceThrottler.Throttle("Logging last position", 500))
                lastPosition = Player.Position;

            // MappingTheRealm notices it's stuck and re-paths by itself, and stopping or jumping would only get in its way.
            // Mounting up halfway can end its route early too, so that's done before it starts (NeedsMountFirst)
            if (!Movement.UsesMappingTheRealm)
            {
                CheckIfIsStuck();

                if (Movement.UseMount && !Player.Mounted && distanceToTarget > C.MountRadius && IceThrottler.Throttle("Using mount"))
                    Utils.MountAction();
            }

            if (!stayMounted && distanceToTarget <= C.DismountRadius && IceThrottler.Throttle("Dismounting the mount"))
                Utils.Dismount();

            if (!waitForBusy && distanceToTarget <= distance)
            {
                if (IceThrottler.Throttle("Distance stop throttle"))
                    IceLogging.Debug("We're within stopping distance, so stopping navmesh", "Navmesh: Walk To");
                Movement.Stop();
            }
        }

        // True while we should hold off on the route to get on the mount
        private static bool NeedsMountFirst(float distanceToTarget)
        {
            // vnavmesh is fine with mounting on the way
            if (!Movement.UsesMappingTheRealm || Player.Mounted || !Movement.UseMount)
                return false;

            if (distanceToTarget <= C.MountRadius || distanceToTarget <= C.DismountRadius)
                return false;

            // Gives up after a bit, so we walk if mounting isn't working
            if (mountGiveUpAt == 0)
                mountGiveUpAt = Environment.TickCount64 + mountGiveUpMs;

            if (Environment.TickCount64 >= mountGiveUpAt)
                return false;

            if (IceThrottler.Throttle("Using mount"))
                Utils.MountAction();

            return true;
        }

        private static bool HasArrived(bool stayMounted, float distanceToTarget, float requiredDistance)
        {
            if (Player.Mounted && !stayMounted)
            {
                if (IceThrottler.Throttle("Dismounting the mount"))
                    Utils.Dismount();
                return false;
            }

            if (IceThrottler.Throttle("Met Location throttle", 5000))
                IceLogging.Debug($"We're there. Distance: {distanceToTarget:N2}, needed: {requiredDistance:N2}", "Navmesh: Walk To");

            ResetInfo();
            return true;
        }

        private static void ResetInfo()
        {
            lastPosition = Vector3.Zero;
            lastTimeTracked = DateTime.Now;
            isJumpInProgress = false;
            mountGiveUpAt = 0;
        }

        private static unsafe void CheckIfIsStuck()
        {
            // Moved enough, so we're not stuck
            if (Vector3.Distance(Player.Position, lastPosition) > distanceToBeStuck)
            {
                ResetInfo();
                return;
            }

            if ((DateTime.Now - lastTimeTracked).TotalMilliseconds < C.StuckDelayMs || (DateTime.Now - whenStarted).TotalMilliseconds < C.StuckDelayMs)
                return;

            if (C.RetargetIfStuck && IceThrottler.Throttle("Retarget if stuck", 1000))
            {
                IceLogging.Debug("Stuck detected - stopping navmesh to trigger retarget");
                Movement.Stop();
                ResetInfo();
                return;
            }

            if (C.JumpIfStuck_V2 && IceThrottler.Throttle("Using jump action"))
            {
                isJumpInProgress = true;
                ActionManager.Instance()->UseAction(ActionType.GeneralAction, 2);
            }
        }

        private static void CloseExtraWindows()
        {
            if (IceThrottler.Throttle("Closing Extra Windows"))
            {
                if (GenericHelpers.TryGetAddonMaster<AddonMaster.ShopExchangeCurrency>("ShopExchangeCurrency", out var shopExchange) && shopExchange.IsAddonReady)
                {
                    GenericHandlers.FireCallback("ShopExchangeCurrency", true, -1);
                }
            }
        }
    }
}
