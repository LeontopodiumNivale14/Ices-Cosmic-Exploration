using ChillCore.Gui.ImGuiTable;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using ICE.Utilities.Cosmic_Helper;
using ICE.Utilities.GatheringHelper;
using ICE.Utilities.ImGuiTools;
using ICE.Utility_Ex;
using System.Collections.Generic;
using System.Reflection;
using static ICE.Utilities.Cosmic_Helper.CosmicHelper;

namespace ICE.Ui.MainUi.ModeSelect_Modes.CosmicTable;

public static class CosmicTables
{
    private class MissionStringColumn : ColumnString<MissionInfo>, IMeasuredColumn
    {
        public MissionStringColumn() => Flags = ImGuiTableColumnFlags.None;

        public virtual float MeasureWidth() => -1;
        protected virtual int CompareRows(MissionInfo lhs, MissionInfo rhs) => base.Compare(lhs, rhs);
        public sealed override int Compare(MissionInfo lhs, MissionInfo rhs) => MissionTableBase.ThenById(CompareRows(lhs, rhs), lhs, rhs);
    }
    /// <summary>Column without a filter on it</summary>
    private class MissionPlainColumn : Column<MissionInfo>, IMeasuredColumn
    {
        public MissionPlainColumn() => Flags = ImGuiTableColumnFlags.NoResize;

        public virtual float MeasureWidth() => -1;
        protected virtual int CompareRows(MissionInfo lhs, MissionInfo rhs) => 0;
        public sealed override int Compare(MissionInfo lhs, MissionInfo rhs) => MissionTableBase.ThenById(CompareRows(lhs, rhs), lhs, rhs);
    }
    public class Completion_Table : MissionTableBase
    {
        private readonly EnabledColumn_NF _enabledColumn = new() { Label = "Enabled" };
        private readonly NameColumn _nameColumn = new() { Label = "Name" };
        private readonly IdColumn_NF _idColumn = new() { Label = "ID" };
        private readonly JobColumn_NF _jobColumn = new() { Label = "Jobs" };
        private readonly MissionColumn_NF _missionColumn = new() { Label = "Rank" };
        private readonly CompletionColumn_NF _completionColumn = new() { Label = "Status" };
        private readonly TurninColumn_NF _turninColumn = new() { Label = "Goal" };
        private readonly ProfileColumn_NF _profileColumn = new() { Label = "Profile" };
        private readonly NotesColumn_NF _notesColumn = new() { Label = "Notes" };

        public Completion_Table(List<MissionInfo> itemList) : base("CompletionTable", itemList)
        {
            List<Column<MissionInfo>> headers =
            [
                _enabledColumn, _jobColumn, _missionColumn, _idColumn,
            _completionColumn, _nameColumn, _turninColumn, _profileColumn, _notesColumn
            ];

            Columns = headers;
        }
    }

    #region Columns

    private sealed class NameColumn : MissionStringColumn
    {
        public NameColumn() => Flags |= ImGuiTableColumnFlags.NoHide;
        public override string ToName(MissionInfo mission) => mission.SheetInfo.Name;
        public override void DrawColumn(MissionInfo mission)
        {
            if (UnsupportedMissions.Ids.Contains(mission.Id))
            {
                using (var warningPush = ImRaii.PushColor(ImGuiCol.Text, IceColor.Red))
                {
                    IceGui.Icon(FontAwesomeIcon.ExclamationTriangle);
                }
                if (ImGui.IsItemHovered())
                {
                    ImGui.BeginTooltip();
                    ImGui.Text("This mission is currently missing stuff to allow it to work. It might be planet locked, or could be just needs mapped out\n" +
                        "I'll get to it when my world gets to it o/");
                    ImGui.EndTooltip();
                }
            }
            if (mission.SheetInfo.Jobs.Contains(18) && !GatheringUtil.FishingPreset.ContainsKey(mission.Id))
            {
                using (var warningPush = ImRaii.PushColor(ImGuiCol.Text, IceColor.Yellow))
                {
                    IceGui.Icon(FontAwesomeIcon.ExclamationTriangle);
                }
                if (ImGui.IsItemHovered())
                {
                    ImGui.BeginTooltip();
                    ImGui.Text("This mission doesn't have a fishing preset yet, this is your warning for this.");
                    ImGui.EndTooltip();
                }
            }
            if (mission.SheetInfo.Attributes.HasFlag(MissionAttributes.Collectables) && !QuestCheck.CollectablesUnlocked())
            {
                IceGui.IconButton(FontAwesomeIcon.ExclamationTriangle, "Warning_Collectable");
                if (ImGui.IsItemHovered())
                {
                    using (var tooltip = ImRaii.Tooltip())
                    {
                        if (tooltip.Alive)
                        {
                            ImGui.Text("HEY! YOU DON'T HAVE COLLECTABLES UNLOCKED. YOU CAN'T DO THESE MISSIONS");
                            ImGui.Text("Go to Idyllshire and accept the quest \"Inscrutable Taste\"");
                        }
                    }
                }
                ImGui.SameLine();
            }
            if (mission.SheetInfo.Attributes.HasFlag(MissionAttributes.ReducedItems) && !QuestCheck.ReductionUnlocked())
            {
                IceGui.IconButton(FontAwesomeIcon.ExclamationTriangle, "Warning_Reduction");
                if (ImGui.IsItemHovered())
                {
                    using (var tooltip = ImRaii.Tooltip())
                    {
                        if (tooltip.Alive)
                        {
                            ImGui.Text("HEY! YOU DON'T HAVE REDUCABLES UNLOCKED. YOU CAN'T DO THESE MISSIONS");
                            ImGui.Text("Go to Mor Dhona and accept the quest \"No Longer a Collectable\"");
                        }
                    }
                }
                ImGui.SameLine();
            }

            if (ImGui.Button(mission.SheetInfo.Name))
            {
                IceLogging.Verbose("Testing... if this fires off multiple times", "DEBUG TEST");
                Window_ExternalDetails.SelectedMission = mission.Id;
                P.externalDetails.IsOpen = true;
                IceLogging.Verbose($"Collasped condition: {P.externalDetails.CollapsedCondition.ToString()}");
            }
            if (mission.SheetInfo.Attributes.HasFlag(MissionAttributes.Gather) || mission.SheetInfo.Attributes.HasFlag(MissionAttributes.Fish))
            {
                ImGui.SameLine();
                if (IceGui.IconButton(FontAwesomeIcon.Flag, $"Flag_{mission.Id}"))
                {
                    Window_ExternalDetails.SelectedMission = mission.Id;
                    Utils.SetGatheringRing(mission.SheetInfo.MapInfo.TerritoryId, (int)mission.SheetInfo.MapInfo.MapPosition.X, (int)mission.SheetInfo.MapInfo.MapPosition.Y, mission.SheetInfo.MapInfo.Radius, mission.SheetInfo.Name);
                }
                if (ImGui.IsItemHovered())
                {
                    ImGui.BeginTooltip();
                    ImGui.Text($"X: {mission.SheetInfo.MapInfo.MapPosition.X:N0}, Z: {mission.SheetInfo.MapInfo.MapPosition.Y:N0}");
                    ImGui.EndTooltip();
                }
            }
            if (GatheringUtil.CriticalSpots.TryGetValue(mission.SheetInfo.MapInfo.CriticalKey, out var criticalInfo))
            {
                ImGui.SameLine();
                if (IceGui.IconButton(FontAwesomeIcon.FlagCheckered, $"CriticalFlag_{mission.Id}"))
                {
                    Utils.SetGatheringRing(mission.SheetInfo.MapInfo.TerritoryId, criticalInfo.X, criticalInfo.Y, criticalInfo.Radius, $"Red Alert: {mission.SheetInfo.Name}", criticalInfo.IconId);
                }
#if DEBUG
                if (ImGui.IsItemHovered())
                {
                    ImGui.BeginTooltip();
                    ImGui.Text($"Critical Route: {mission.SheetInfo.MapInfo.CriticalKey}");
                    ImGui.Separator();
                    ImGui.Text($"Map Cordinates: {criticalInfo.X} | {criticalInfo.Y}");
                    ImGui.Separator();
                    ImGui.Text($"World Position: {criticalInfo.WorldCords.X:N2} | {criticalInfo.WorldCords.Y:N2} | {criticalInfo.WorldCords.Z:N2}");
                    ImGui.EndTooltip();
                }
#endif
            }
        }
    }

    private sealed class EnabledColumn_NF : MissionPlainColumn
    {
        public override float MeasureWidth() => Math.Max(
            ImGui.CalcTextSize(Label + "xxx").X + ImGui.GetStyle().CellPadding.X * 2,
            ImGui.GetFrameHeight()
        );
        public EnabledColumn_NF()
        {
            Flags = ImGuiTableColumnFlags.NoHide;
        }

        protected override int CompareRows(MissionInfo lhs, MissionInfo rhs)
            => lhs.Enabled().CompareTo(rhs.Enabled());

        public override void DrawColumn(MissionInfo item)
        {
            ImGui.PushID(item.Id);

            var mission = CosmicHelper.CurrentLunarMission;

            if (mission != 0 && mission == item.Id)
            {
                ImGui.TableSetBgColor(ImGuiTableBgTarget.RowBg1, ImGui.GetColorU32(new Vector4(0.0f, 1.0f, 0.2f, 0.25f)));
            }
            else if (CosmicHandler.All_AvailableMissions().Contains(item.Id))
            {
                ImGui.TableSetBgColor(ImGuiTableBgTarget.RowBg1, ImGui.GetColorU32(new Vector4(0.0f, 1.0f, 0.2f, 0.25f)));
            }

            bool disabled = C.SelectedMode == ModeSelect.MissionGoldMode
                         || C.SelectedMode == ModeSelect.LevelMode
                         || (C.SelectedMode == ModeSelect.RelicMode && !C.XPRelicOnlyEnabled);

            if (!disabled)
            {
                bool enabled = C.MissionConfig[item.Id].Enabled;
                if (ImGui_Ice.Table_CenterCheckbox("##EnableMission", ref enabled))
                {
                    C.MissionConfig[item.Id].Enabled = enabled;
                    if (enabled == true)
                    {
                        foreach (var prevMission in CosmicInfo.Missions[item.Id].SequenceMissions_Previous)
                        {
                            C.MissionConfig[prevMission].Enabled = true;
                        }
                    }

                    C.SaveDebounced();
                }
                if (ImGui.IsItemClicked())
                {
                    Window_ExternalDetails.SelectedMission = item.Id;
                }
            }
            ImGui.PopID();
        }
    }
    private sealed class JobColumn_NF : MissionPlainColumn
    {
        public JobColumn_NF()
        {
            Flags = ImGuiTableColumnFlags.NoResize;
        }
        protected override int CompareRows(MissionInfo lhs, MissionInfo rhs) => lhs.SheetInfo.Jobs.First().CompareTo(rhs.SheetInfo.Jobs.First());
        public override float MeasureWidth() =>
            Math.Max(
                ImGui.CalcTextSize("Jobs").X + ImGui.GetStyle().CellPadding.X * 2 + 20f,
                ImGui.GetFrameHeight()
            );

        public override void DrawColumn(MissionInfo item)
        {
            var frameHeight = ImGui.GetFrameHeight();
            var size = new Vector2(frameHeight);
            var jobs = item.SheetInfo.Jobs;

            var tightSpacing = 2f; // adjust this if I don't like how close/far they are
            var totalWidth = frameHeight * jobs.Count + tightSpacing * (jobs.Count - 1);

            var columnWidth = ImGui.GetColumnWidth();
            ImGui.SetCursorPosX(ImGui.GetCursorPosX() + (columnWidth - totalWidth) / 2);

            using var style = ImRaii.PushStyle(ImGuiStyleVar.ItemSpacing, new Vector2(tightSpacing, 0));
            foreach (var job in jobs)
            {
                var icon = CosmicHelper.ClassInfoDict[job].JobIcon;
                ImGui.Image(icon.GetWrapOrEmpty().Handle, size);
                ImGui.SameLine();
            }
        }
    }
    private sealed class MissionColumn_NF : MissionPlainColumn
    {
        public MissionColumn_NF()
        {
            Flags = ImGuiTableColumnFlags.NoResize;
        }

        private static int GetMissionPriority(CosmicInfo.MissionEntry info)
        {
            if (info.IsCritical) return 10;
            if (info.IsSequence) return 9;
            if (info.IsWeather) return 8;
            if (info.IsTimed) return 7;
            if (info.IsMaster) return 6;
            // 5 = Ex, 4 = A, 3 = B, 2 = C, 1 = D
            return (int)info.Rank;
        }
        public override float MeasureWidth() => ImGui.CalcTextSize("Type").X + ImGui.GetStyle().CellPadding.X * 2 + 10f;

        protected override int CompareRows(MissionInfo lhs, MissionInfo rhs) =>
            GetMissionPriority(lhs.SheetInfo).CompareTo(GetMissionPriority(rhs.SheetInfo));
        public override void DrawColumn(MissionInfo item)
        {
            var status = item.SheetInfo.CompletionStatus;
            var frameHeight = ImGui.GetFrameHeight();
            var size = new Vector2(frameHeight);

            var columnWidth = ImGui.GetColumnWidth();
            ImGui.SetCursorPosX(ImGui.GetCursorPosX() + (columnWidth - frameHeight) / 2);

            if (item.SheetInfo.IsCritical || item.SheetInfo.IsWeather)
            {
                var texture = item.SheetInfo.IsCritical ?
                    Svc.Texture.GetFromManifestResource(Assembly.GetExecutingAssembly(), "ICE.Resources.Red_Alert.png").GetWrapOrEmpty()
                  : CosmicHelper.WeatherIconDict[item.SheetInfo.Weather].GetWrapOrEmpty();

                ImGui.Image(texture.Handle, size);
            }
            else
            {
                ImGui.SetCursorPosX(ImGui.GetCursorPosX() + ImGui.GetStyle().FramePadding.X);
                if (item.SheetInfo.IsProvisional)
                {
                    var icon = item.SheetInfo.IsTimed ? FontAwesomeIcon.Clock : FontAwesomeIcon.ListOl;
                    IceGui.Icon(icon);
                    if (item.SheetInfo.IsTimed)
                    {
                        if (ImGui.IsItemHovered())
                        {
                            ImGui.BeginTooltip();
                            ImGui.Text("Time Slot");
                            ImGui.Text($"{item.SheetInfo.StartTime:D2}:00 - {item.SheetInfo.EndTime:D2}:00");
                            ImGui.EndTooltip();
                        }
                    }
                    else if (item.SheetInfo.IsSequence)
                    {
                        if (ImGui.IsItemHovered())
                        {
                            ImGui.BeginTooltip();
                            ImGui.Text($"Sequence Missions");
                            if (item.SheetInfo.SequenceMissions_Previous.Count() > 0)
                            {
                                ImGui.Separator();
                                ImGui.Text($"Previous Missions");
                                foreach (var mission in item.SheetInfo.SequenceMissions_Previous)
                                {
                                    IceGui.Icon(FontAwesomeIcon.ListOl, $"[{mission}] {CosmicInfo.Missions[mission].Name}");
                                }
                            }
                            if (item.SheetInfo.SequenceMissions_Next.Count() > 0)
                            {
                                ImGui.Separator();
                                ImGui.Text($"Next Missions");
                                foreach (var mission in item.SheetInfo.SequenceMissions_Next)
                                {
                                    IceGui.Icon(FontAwesomeIcon.ListOl, $"[{mission}] {CosmicInfo.Missions[mission].Name}");
                                }
                            }
                            ImGui.EndTooltip();
                        }
                    }
                }
                else
                {
                    string rank = item.SheetInfo.Rank switch
                    {
                        6 => "M",
                        5 or 4 => "A",
                        3 => "B",
                        2 => "C",
                        1 => "D",
                        _ => "???"
                    };
                    ImGui.Text(rank);
                }
            }
        }
    }
    private sealed class IdColumn_NF : MissionPlainColumn
    {
        public IdColumn_NF()
        {
            Flags = ImGuiTableColumnFlags.NoResize;
        }

        public override float MeasureWidth() =>
            Math.Max(
                ImGui.CalcTextSize("ID").X + ImGui.GetStyle().CellPadding.X * 2 + 20f,
                ImGui.CalcTextSize("9999").X + ImGui.GetStyle().CellPadding.X * 2
            );

        protected override int CompareRows(MissionInfo lhs, MissionInfo rhs) => lhs.Id.CompareTo(rhs.Id);

        public override void DrawColumn(MissionInfo item)
        {
            MissionTableBase.CenterText($"{item.Id}");
        }
    }
    private sealed class CompletionColumn_NF : MissionPlainColumn
    {
        public CompletionColumn_NF()
        {

        }
        public override float MeasureWidth() =>
            Math.Max(
                ImGui.CalcTextSize("Completed").X + ImGui.GetStyle().CellPadding.X * 2 + 20f,
                ImGui.GetFrameHeight()
            );
        protected override int CompareRows(MissionInfo lhs, MissionInfo rhs) => lhs.SheetInfo.CompletionStatus.CompareTo(rhs.SheetInfo.CompletionStatus);
        public override void DrawColumn(MissionInfo item)
        {
            var status = item.SheetInfo.CompletionStatus;
            var frameHeight = ImGui.GetFrameHeight();
            var size = new Vector2(frameHeight);

            var columnWidth = ImGui.GetColumnWidth();
            ImGui.SetCursorPosX(ImGui.GetCursorPosX() + (columnWidth - frameHeight) / 2);

            if (status is Status.Gold)
            {
                if (Svc.Texture.GetFromGame("ui/uld/WKSMission_hr1.tex") is { } tex && tex.TryGetWrap(out var wrap, out _))
                {
                    ImGui.Image(wrap.Handle, size, new Vector2(0.2347f, 0.3500f), new Vector2(0.2959f, 0.6500f));
                }
            }
            else
            {
                var icon = status is Status.None ? FontAwesomeIcon.Times : FontAwesomeIcon.Check;
                var color = status is Status.None ? IceColor.Red : IceColor.Green;

                ImGui.SetCursorPosX(ImGui.GetCursorPosX() + ImGui.GetStyle().FramePadding.X);

                using (ImRaii.PushFont(UiBuilder.IconFont))
                using (ImRaii.PushColor(ImGuiCol.Text, color))
                {
                    IceGui.Icon(icon);
                }
            }
        }
    }
    private sealed class TurninColumn_NF : MissionPlainColumn
    {
        public TurninColumn_NF()
        {
            Flags = ImGuiTableColumnFlags.NoResize;
        }
        public override float MeasureWidth()
        {
            int amount = 4;

            var iconWidth = ImGui.GetFrameHeight(); // IconButton is square, frameHeight x frameHeight
            var spacing = ImGui.GetStyle().ItemSpacing.X;
            var cellPadding = ImGui.GetStyle().CellPadding.X * 2;

            var headerWidth = ImGui.CalcTextSize(Label).X + cellPadding;
            var contentWidth = iconWidth * amount + spacing * 3 + cellPadding; // 4 icons (clock+3 trophies) worst case

            return Math.Max(headerWidth, contentWidth);
        }
        protected override int CompareRows(MissionInfo lhs, MissionInfo rhs)
        {
            if (C.MissionConfig.TryGetValue(lhs.Id, out var lhsConfig) && C.MissionConfig.TryGetValue(rhs.Id, out var rhsConfig))
            {
                return lhsConfig.TurninGoal.CompareTo(rhsConfig.TurninGoal);
            }
            else
            {
                return 0;
            }
        }
        public override void DrawColumn(MissionInfo item)
        {
            if (item.SheetInfo.Attributes.HasFlag(MissionAttributes.Score_TimeRemaining) || item.SheetInfo.IsCritical)
            {

                MissionTableBase.CenterText("Auto");
            }
            else if (item.SheetInfo.IsMaster)
            {
                string masterPopup = "Master Settings: Popup";

                ImGui.PushID($"Mission_{item.Id}");
                if (ImGui.Button("Master Settings"))
                {
                    ImGui.OpenPopup(masterPopup);
                }
                if (ImGui.BeginPopup(masterPopup))
                {
                    ImGui.Text($"[{item.Id}] - {item.SheetInfo.Name}");

                    if (C.MissionConfig.TryGetValue(item.Id, out var configInfo))
                    {
                        var selectedMode = configInfo.TurninGoal;
                        var timeExpired = selectedMode == TurninState.TimeExpired;
                        var scoreMode = selectedMode == TurninState.Master_Score;
                        var quickTurnin = selectedMode == TurninState.Gold;
                        var itemTurnin = selectedMode == TurninState.Master_Items;

                        if (ImGui.RadioButton("Timed Turnin##TurninGoalRadio", timeExpired))
                        {
                            configInfo.TurninGoal = TurninState.TimeExpired;
                            C.SaveDebounced();
                        }
                        if (ImGui.IsItemHovered())
                        {
                            ImGui.SetTooltip("Will turnin once the timer runs out\n" +
                                "Currently there isn't a way to stop artisan from crafting, it's been requested\n" +
                                "Please give it time");
                        }

                        ImGui.Separator();
                        if (ImGui.RadioButton("Score Goal##ScoreGoalRadio", scoreMode))
                        {
                            configInfo.TurninGoal = TurninState.Master_Score;
                            C.SaveDebounced();
                        }
                        if (ImGui.IsItemHovered())
                        {
                            ImGui.SetTooltip("Will turnin when 1 of the 2 things are met:\n" +
                                "1: Score that you personally have set has been met\n" +
                                "2: Timer has ran out\n" +
                                "You can set your score with this mode yourself, due to not knowing the scoring break points\n" +
                                "Yet");
                        }
                        ImGui.SameLine();
                        var masterScore = configInfo.Master_Score;
                        ImGui.SetNextItemWidth(150);
                        if (ImGui.InputUInt("Score Goal##ScoreGoalInput", ref masterScore))
                        {
                            configInfo.Master_Score = masterScore;
                            C.SaveDebounced();
                        }

                        if (item.SheetInfo.Jobs.ContainsAny(CosmicHelper.CrafterJobList))
                        {
                            ImGui.Separator();
                            if (ImGui.RadioButton("After X Crafts", itemTurnin))
                            {
                                configInfo.TurninGoal = TurninState.Master_Items;
                                C.SaveDebounced();
                            }
                            if (ImGui.IsItemHovered())
                            {
                                ImGui.SetTooltip("Will turn in after X amount of crafts have been completed\n" +
                                    "Good if you're goal is to just craft a certain amount and not worry bout score\n" +
                                    "DO NOT. SET THIS TO SOME REDICULOUS AMOUNT AND ASK WHY IT DOESN'T WORK");
                            }
                            ImGui.SameLine();
                            var itemCount = configInfo.Master_Items;
                            ImGui.SetNextItemWidth(200);
                            if (ImGui.InputUInt($"##ItemCount_{item.Id}", ref itemCount, 1))
                            {
                                configInfo.Master_Items = itemCount;
                                C.SaveDebounced();
                            }
                        }

                        ImGui.Separator();
                        if (ImGui.RadioButton("Quick Turnin##QuickTurninRadio", quickTurnin))
                        {
                            configInfo.TurninGoal = TurninState.Gold;
                            C.SaveDebounced();
                        }
                        if (ImGui.IsItemHovered())
                        {
                            ImGui.SetTooltip("Will turnin the mission as soon as it can\n" +
                                "Very useful for quick score farming, mount tokens.\n" +
                                "For BTN/MIN, this will gather the non-collectable item");
                        }
                    }

                    ImGui.EndPopup();
                }

                ImGui.PopID();
            }
            else
            {
                Vector4 BronzeColor = new Vector4(0.804f, 0.498f, 0.196f, 1.0f);
                Vector4 SilverColor = new Vector4(0.753f, 0.753f, 0.753f, 1.0f);
                Vector4 GoldColor = new Vector4(1.0f, 0.843f, 0.0f, 1.0f);
                Vector4 DisabledColor = new Vector4(0.4f, 0.4f, 0.4f, 1.0f);

                ImGui.PushID($"Mission_{item.Id}");

                if (C.MissionConfig.TryGetValue(item.Id, out var configInfo))
                {
                    var highestTurnin = configInfo.TurninGoal;
                    var goldEnabled = highestTurnin >= TurninState.Gold;
                    var silverEnabled = highestTurnin >= TurninState.Silver;
                    var bronzeEnabled = highestTurnin >= TurninState.Bronze;

                    using (ImRaii.PushColor(ImGuiCol.Text, goldEnabled ? GoldColor : DisabledColor))
                    {
                        if (IceGui.IconButton(FontAwesomeIcon.Trophy, "##Gold"))
                        {
                            configInfo.TurninGoal = TurninState.Gold;
                            C.SaveDebounced();
                        }
                    }
                    ImGui.SameLine();
                    using (ImRaii.PushColor(ImGuiCol.Text, silverEnabled ? SilverColor : DisabledColor))
                    {
                        if (IceGui.IconButton(FontAwesomeIcon.Trophy, "##Silver"))
                        {
                            configInfo.TurninGoal = TurninState.Silver;
                            C.SaveDebounced();
                        }

                    }
                    ImGui.SameLine();
                    using (ImRaii.PushColor(ImGuiCol.Text, bronzeEnabled ? BronzeColor : DisabledColor))
                    {
                        if (IceGui.IconButton(FontAwesomeIcon.Trophy, "##Bronze"))
                        {
                            configInfo.TurninGoal = TurninState.Bronze;
                            C.SaveDebounced();
                        }
                    }
                }

                ImGui.PopID();
            }
        }
    }
    private sealed class ProfileColumn_NF : MissionPlainColumn
    {
        public ProfileColumn_NF()
        {
            Flags = ImGuiTableColumnFlags.NoResize;
        }
        protected override int CompareRows(MissionInfo lhs, MissionInfo rhs) => lhs.SheetInfo.Jobs.First().CompareTo(rhs.SheetInfo.Jobs.First());
        public override void DrawColumn(MissionInfo item)
        {
            var sheetInfo = item.SheetInfo;
            bool craftProfile = sheetInfo.Attributes.HasFlag(MissionAttributes.Craft);
            bool gatherProfile = sheetInfo.Attributes.HasFlag(MissionAttributes.Gather);
            bool collectable = sheetInfo.Attributes.HasFlag(MissionAttributes.Collectables) || sheetInfo.Attributes.HasFlag(MissionAttributes.ReducedItems);
            bool fishProfile = sheetInfo.Attributes.HasFlag(MissionAttributes.Fish);
            bool master = sheetInfo.IsMaster;

            ImGui.PushID($"Mission: {item.Id}");

            var frameHeight = ImGui.GetFrameHeight();
            var jobIconSize = new Vector2(frameHeight);

            if (sheetInfo.Attributes.HasFlag(MissionAttributes.Craft))
            {
                var job = item.SheetInfo.Jobs.Where(x => CosmicHelper.CrafterJobList.Contains(x)).First();
                var icon = CosmicHelper.ClassInfoDict[job].JobIcon;

                if (IceGui.ImageButtonWithText(icon.GetWrapOrEmpty(), "Crafter Recipies", $"{item.Id}_{item.SheetInfo.Name}", jobIconSize))
                {
                    ImGui.OpenPopup("Craft Settings: Recipies");
                }

                if (ImGui.BeginPopup("Craft Settings: Recipies"))
                {
                    ImGui.TextDisabled($"{item.Id}");
                    ImGui.SameLine();
                    ImGui.Text($"Mission: {sheetInfo.Name}");

                    MissionPages.CraftSettings.Draw(sheetInfo, item.Id, minWidth: 400, showLabel: false);

                    ImGui.EndPopup();
                }
            }

            if (sheetInfo.Jobs.Count > 1)
            {
                ImGui.SameLine();
            }

            if (gatherProfile)
            {
                var job = item.SheetInfo.Jobs.Where(x => CosmicHelper.GatheringJobList.Contains(x)).First();
                var icon = CosmicHelper.ClassInfoDict[job].JobIcon;

                if (!collectable)
                {
                    string profileName = "???";
                    if (C.MissionConfig.TryGetValue(item.Id, out var config))
                    {
                        if (C.GatherProfiles.TryGetValue(config.GProfileId, out var profileSetting))
                        {
                            profileName = profileSetting.Name;
                        }

                        if (IceGui.ImageButtonWithText(icon.GetWrapOrEmpty(), "Gather Profile", $"{item.Id}_{item.SheetInfo.Name}", jobIconSize, 0.5f, 2))
                        {
                            ImGui.OpenPopup($"Select Gather Profile");
                        }
                        if (ImGui.IsItemHovered())
                        {
                            ImGui.SetTooltip("Select gathering profile");
                        }
                        if (ImGui.BeginPopup($"Select Gather Profile"))
                        {
                            ImGui.Text($"Mission: [{item.Id}] {item.SheetInfo.Name}");
                            ImGui.Text($"Currently Selected: {profileName}");
                            ImGui.Separator();

                            foreach (var profile in C.GatherProfiles)
                            {
                                var id = profile.Key;
                                bool profileSelected = config.GProfileId == id;
                                ImGui.PushID($"{id}_{profile.Value.Name}");
                                if (ImGui.RadioButton(profile.Value.Name, profileSelected))
                                {
                                    config.GProfileId = id;
                                    C.Save();
                                }
                                ImGui.PopID();
                            }

                            ImGui.EndPopup();
                        }
                    }
                }
                else
                {
                    IceGui.ImageButtonWithText(icon.GetWrapOrEmpty(), "Collectable / Auto", $"{item.Id}_{item.SheetInfo.Name}", jobIconSize);
                }
            }
            else if (fishProfile)
            {
                if (C.MissionConfig.TryGetValue(item.Id, out var config))
                {
                    var job = item.SheetInfo.Jobs.Where(x => CosmicHelper.GatheringJobList.Contains(x)).First();
                    var icon = CosmicHelper.ClassInfoDict[job].JobIcon;

                    if (IceGui.ImageButtonWithText(icon.GetWrapOrEmpty(), "Fishing Profile", $"{item.Id}_{item.SheetInfo.Name}", jobIconSize))
                    {
                        ImGui.OpenPopup("Select Fishing Profile");
                    }
                    if (ImGui.BeginPopup("Select Fishing Profile"))
                    {
                        ImGui.Text($"Fishing profile: {sheetInfo.Name}");
                        ImGui.Separator();
                        bool builtInPreset = config.Use_BuildinPreset;
                        if (ImGui.Checkbox("Use Built In Preset", ref builtInPreset))
                        {
                            config.Use_BuildinPreset = builtInPreset;
                            C.Save();
                        }
                        IceGui.HelpMarker("Having this enabled means it will use the default preset that is included with the plugin for autohook. \n" +
                                           "If you would like to use one that you already have in autohook, you can un-checkmark this and type the name of it below");
                        using (ImRaii.Disabled(builtInPreset))
                        {
                            string presetName = config.AutoHookPresetName;
                            ImGui.SetNextItemWidth(200);
                            if (ImGui.InputText("Preset Name", ref presetName))
                            {
                                config.AutoHookPresetName = presetName;
                                C.SaveDebounced();
                            }
                            if (ImGui.Button("Try and apply above profile"))
                            {
                                P.AutoHook.SetPreset(presetName);
                            }
                            if (ImGui.IsItemHovered())
                            {
                                ImGui.SetTooltip("Allows testing to make sure that you have the preset name\n" +
                                    "typed in correctly. This is *case* specific so");
                            }
                            ImGui.SameLine();
                            if (ImGui.Button("Clear Profile"))
                            {
                                config.AutoHookPresetName = string.Empty;
                                C.SaveDebounced();
                            }
                        }

                        ImGui.EndPopup();
                    }
                }
            }
        }
    }
    private sealed class NotesColumn_NF : MissionPlainColumn
    {
        public NotesColumn_NF()
        {
            Flags = ImGuiTableColumnFlags.NoResize;
        }
        public override float MeasureWidth() => Math.Max(
            ImGui.CalcTextSize(Label + "xxx").X + ImGui.GetStyle().CellPadding.X * 2,
            ImGui.GetFrameHeight() + ImGui.GetStyle().CellPadding.X * 2
        );
        public override void DrawColumn(MissionInfo item)
        {
            var sheetInfo = item.SheetInfo;
            var HasSPM = sheetInfo.BestSPM.SPM > 0;
            var HasSequence = sheetInfo.SequenceMissions_Next.Count() > 0 || sheetInfo.SequenceMissions_Previous.Count() > 0;
            var HasUnlockable = sheetInfo.MissionUnlock.Count() > 0;

            if (HasSPM)
            {
                IceGui.Icon(FontAwesomeIcon.Trophy);
                if (ImGui.IsItemHovered())
                {
                    ImGui.BeginTooltip();
                    ImGui.Text($"Average SPM: {sheetInfo.BestSPM.SPM:N2}");
                    ImGui.Text($"{sheetInfo.BestSPM.NoteInfo}");
                    ImGui.EndTooltip();
                }
            }
            if (HasSequence)
            {
                if (HasSPM)
                    ImGui.SameLine();

                IceGui.Icon(FontAwesomeIcon.ListOl);
                if (ImGui.IsItemHovered())
                {
                    ImGui.BeginTooltip();
                    if (sheetInfo.SequenceMissions_Next.Count() > 0)
                    {
                        ImGui.Text("Next Sequence:");
                        foreach (var mission in sheetInfo.SequenceMissions_Next)
                        {
                            var seqInfo = CosmicInfo.Missions[mission];
                            ImGui.Text($"[{mission}] {seqInfo.Name}");
                        }
                    }
                    if (sheetInfo.SequenceMissions_Previous.Count() > 0)
                    {
                        ImGui.Text("Previous Sequence:");
                        foreach (var mission in sheetInfo.SequenceMissions_Previous)
                        {
                            var seqInfo = CosmicInfo.Missions[mission];
                            ImGui.Text($"[{mission}] {seqInfo.Name}");
                        }
                    }
                    ImGui.EndTooltip();
                }
            }
            if (HasUnlockable)
            {
                if (HasSPM || HasSequence)
                {
                    ImGui.SameLine();
                }
                if (Svc.Texture.GetFromGame("ui/uld/WKSMission_hr1.tex") is { } tex)
                {
                    var frameHeight = ImGui.GetFrameHeight();
                    var size = new Vector2(frameHeight);
                    if (tex.TryGetWrap(out var wrap, out var exc))
                    {
                        ImGui.Image(wrap.Handle, size, new Vector2(0.2347f, 0.3500f), new Vector2(0.2959f, 0.6500f));
                    }
                }
                if (ImGui.IsItemHovered())
                {
                    ImGui.BeginTooltip();
                    ImGui.Text("The following missions are required to have gold before you can do this one");
                    foreach (var mission in sheetInfo.MissionUnlock)
                    {
                        ImGui_Ice.CompletionStatusIcon(CosmicInfo.Missions[mission]);
                        ImGui.SameLine();
                        ImGui.Text($"[{mission}] - {CosmicInfo.Missions[mission].Name}");
                    }
                    ImGui.EndTooltip();
                }
            }
        }
    }

    #endregion
}
