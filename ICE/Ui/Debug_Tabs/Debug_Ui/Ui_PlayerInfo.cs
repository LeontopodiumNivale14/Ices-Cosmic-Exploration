using Dalamud.Interface.Utility.Raii;
using FFXIVClientStructs.FFXIV.Client.Game;
using ICE.ExtraUtil;
using ICE.Ui.MainUi.MissionPages;
using ICE.Utilities.Cosmic_Helper;
using ICE.Utility_Ex;
using System.Collections.Generic;
using FFXIVClientStructs.FFXIV.Client.Game.WKS;

namespace ICE.Ui.Debug_Tabs.Debug_Ui
{
    /// <summary>You, and what's around you</summary>
    internal class Ui_PlayerInfo
    {
        #region Player

        public static void DrawPlayer()
        {
            if (!Player.Available)
            {
                ImGui.Text("You're not logged in (or it's still loading)");
                return;
            }

            ImGui.AlignTextToFramePadding();
            ImGui.Text($"Player Position: X:{Player.Position.X:N2}, Y:{Player.Position.Y:N2}, Z:{Player.Position.Z:N2}");
            ImGui.SameLine();
            if (ImGui.Button("Copy Vector2"))
            {
                ImGui.SetClipboardText($"{Player.Position.X:N2}f, {Player.Position.Z:N2}f");
            }
            ImGui.SameLine();
            if (ImGui.Button("Copy Vector3"))
            {
                ImGui.SetClipboardText($"{Player.Position.X:N2}f, {Player.Position.Y:N2}f, {Player.Position.Z:N2}f");
            }
            ImGui.Text($"Rotation: {Player.Rotation}");
            ImGui.Text($"Job: {Player.Job} [{(uint)Player.Job}]");
            ImGui.Text($"Current Territory/ZoneId: {Player.Territory.RowId}");
            ImGui.Text($"World Stage: {WorldProgress()}");

            ImGui.Separator();
            var currentTarget = Svc.Targets.Target;
            if (currentTarget == null)
            {
                ImGui.TextDisabled("Target something to see it here");
                return;
            }

            ImGui.TextDisabled("Target (click to copy)");
            if (ImGui.Button($"Name: {currentTarget.Name}"))
            {
                ImGui.SetClipboardText(currentTarget.Name.ToString());
            }
            if (ImGui.Button($"Id: {currentTarget.BaseId}"))
            {
                ImGui.SetClipboardText(currentTarget.BaseId.ToString());
            }
            if (ImGui.Button($"Position: X: {currentTarget.Position.X:N2}, Y: {currentTarget.Position.Y:N2}, Z: {currentTarget.Position.Z:N2}"))
            {
                ImGui.SetClipboardText($"{currentTarget.Position.X:N2}f, {currentTarget.Position.Y:N2}f, {currentTarget.Position.Z:N2}f");
            }
            ImGui.Text($"Distance: {Player.DistanceTo(currentTarget):N2}");
        }

        private static unsafe uint WorldProgress()
        {
            var wks = WKSManager.Instance();
            if (wks == null)
                return 0;

            return wks->State.DevGrade;
        }

        #endregion

        #region Nearby

        private static string objectSearch = string.Empty;

        public static void DrawNearby()
        {
            if (!Player.Available)
            {
                ImGui.Text("You're not logged in (or it's still loading)");
                return;
            }

            var gameObject = Utils.TryGetObjectNearestEventObject();
            using (ImRaii.Disabled(gameObject == null))
            {
                if (ImGui.Button("Click Nearest EventObject"))
                {
                    Utils.TargetgameObjectTask(gameObject);
                    Utils.InteractWithObject(gameObject);
                }
            }
            ImGui.SameLine();
            ImGui.Text(gameObject == null ? "None around" : $"{Player.DistanceTo(gameObject):N2} away");

            var collectionPoint = Utils.TryGetObjectCollectionPoint();
            using (ImRaii.Disabled(collectionPoint == null))
            {
                if (ImGui.Button("Click Nearest Collection Point"))
                {
                    Utils.TargetgameObjectTask(collectionPoint);
                    Utils.InteractWithObject(collectionPoint);
                }
            }
            ImGui.SameLine();
            ImGui.Text(collectionPoint == null ? "None around" : $"{Player.DistanceTo(collectionPoint):N2} away");

            if (ImGui.Button("Print GatheringPoint Info"))
                PrintGatheringPoint();

            ImGui.Separator();
            ImGui.SetNextItemWidth(250);
            ImGui.InputTextWithHint("##ObjectSearch", "Name or id", ref objectSearch, 100);

            using var table = ImRaii.Table("Nearby Objects", 4, ImGuiTableFlags.SizingFixedFit | ImGuiTableFlags.RowBg | ImGuiTableFlags.Borders);
            if (!table.Success)
                return;
            ImGui.TableSetupColumn("Name");
            ImGui.TableSetupColumn("ID");
            ImGui.TableSetupColumn("Type");
            ImGui.TableSetupColumn("Distance");
            ImGui.TableHeadersRow();

            foreach (var obj in Svc.Objects.OrderBy(x => Player.DistanceTo(x.Position)))
            {
                var name = obj.Name.ToString();
                var id = obj.BaseId.ToString();
                if (objectSearch != string.Empty && !name.Contains(objectSearch, StringComparison.OrdinalIgnoreCase) && !id.Contains(objectSearch))
                    continue;

                // These two are the collection points
                var isCollectionPoint = obj.BaseId is 2014616 or 2014618;
                using var color = ImRaii.PushColor(ImGuiCol.Text, MissionUi.Green, isCollectionPoint);
                ImGui.TableNextRow();
                ImGui.TableNextColumn();
                ImGui.TextUnformatted(name);
                ImGui.TableNextColumn();
                ImGui.TextUnformatted(id);
                ImGui.TableNextColumn();
                ImGui.TextUnformatted($"{obj.ObjectKind}");
                ImGui.TableNextColumn();
                ImGui.TextUnformatted($"{Player.DistanceTo(obj.Position):N2}");
            }
        }

        private static void PrintGatheringPoint()
        {
            var gatheringPoint = Player.Object?.TargetObject;
            if (gatheringPoint is null)
            {
                Svc.Chat.Print("No GatheringPoint targeted.");
                return;
            }

            var nodeId = gatheringPoint.BaseId;
            var position = gatheringPoint.Position;
            var gatheringType = Player.Job == Job.MIN ? 2 : 3;
            var nodeSet = CosmicInfo.Missions.TryGetValue(CosmicHelper.CurrentLunarMission, out var mission) ? mission.MapInfo.MapPosition : Vector2.Zero;

            // In cosmic zone use where you are; otherwise Sinus so clipboard export still works.
            var zoneId = PlayerHelper.IsInCosmicZone()
                ? Player.Territory.RowId
                : MoonRegistery.Sinus.TerritoryId;
            string info = $"new GathNodeInfo\n{{\n    ZoneId = {zoneId},\n    NodeId = {nodeId},\n    Position = new Vector3({position.X}f, {position.Y}f, {position.Z}f),\n    LandZone = new Vector3({position.X}f, {position.Y}f, {position.Z}f),\n    GatheringType = {gatheringType},\n    NodeSet = {nodeSet}\n}}";

            ImGui.SetClipboardText(info);
            Svc.Chat.Print(info);
        }

        #endregion

        #region Unlocks

        private static readonly Dictionary<uint, uint> ManipClassInfo = new()
        {
            [8] = 4574,
            [9] = 4575,
            [10] = 4576,
            [11] = 4577,
            [12] = 4578,
            [13] = 4579,
            [14] = 4580,
            [15] = 4581,
        };

        public static unsafe void DrawUnlocks()
        {
            if (!Player.Available)
            {
                ImGui.Text("You're not logged in (or it's still loading)");
                return;
            }

            ImGui.Text($"Collectables unlocked on this character: {QuestCheck.CollectablesUnlocked()}");
            ImGui.Text($"Reduction unlocked: {QuestCheck.ReductionUnlocked()}");

            ImGui.Separator();
            ImGui.Text("Manipulation");
            PlayerHelper.UpdateHasManip();
            using (var table = ImRaii.Table("Manipulation", 4, ImGuiTableFlags.SizingFixedFit | ImGuiTableFlags.RowBg | ImGuiTableFlags.Borders))
            {
                if (table.Success)
                {
                    ImGui.TableSetupColumn("JobId");
                    ImGui.TableSetupColumn("Action Status");
                    ImGui.TableSetupColumn("Unlocked");
                    ImGui.TableSetupColumn("What ICE thinks");
                    ImGui.TableHeadersRow();

                    foreach (var job in ManipClassInfo)
                    {
                        // 573 | Not unlocked???
                        // 574 | Is unlocked
                        // 586 | Is unlocked for current class/ready to use
                        var status = ActionManager.Instance()->GetActionStatus(ActionType.Action, job.Value, checkRecastActive: false, checkCastingActive: false);
                        ImGui.TableNextRow();
                        ImGui.TableNextColumn();
                        ImGui.Text($"{job.Key}");
                        ImGui.TableNextColumn();
                        ImGui.Text($"{status}");
                        ImGui.TableNextColumn();
                        ImGui.Text($"{status is 574 or 586}");
                        ImGui.TableNextColumn();
                        ImGui.Text(PlayerHelper.ManipClassInfo.TryGetValue(job.Key, out var known) ? $"{known.HasUnlocked}" : "-");
                    }
                }
            }

            var canUseSkill = ActionManager.Instance()->GetActionStatus(ActionType.Action, 272, checkRecastActive: false, checkCastingActive: false);
            ImGui.Text($"Skill Status [272]: {canUseSkill}");
        }

        #endregion
    }
}
