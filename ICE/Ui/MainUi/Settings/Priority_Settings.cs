using Dalamud.Interface;
using ICE.Utilities.Cosmic_Helper;
using ICE.Utilities.ImGuiTools;
using System.Collections.Generic;

namespace ICE.Ui.MainUi.Settings
{
    internal class Priority_Settings
    {
        public static void Draw()
        {
            if (ImGui.BeginTabBar("Mission Priority Settings"))
            {
                if (ImGui.BeginTabItem("Mission Priority Order"))
                {
                    MissionTypeOrderUi();

                    ImGui.EndTabItem();
                }

                if (ImGui.BeginTabItem("Provisional: Type Order"))
                {
                    TypePriorityUi();

                    ImGui.EndTabItem();
                }

                if (ImGui.BeginTabItem("Provisional: Job Order"))
                {
                    JobPriorityUi();

                    ImGui.EndTabItem();
                }

                ImGui.EndTabBar();
            }
        }

        private static string DragId<T>(T entry) => $"{entry}_{entry?.GetHashCode()}";

        // The drag drop only moves things around in the list, so this makes sure that the new order actually gets saved
        private static void DragHandle<T>(IceGui.RealtimeDragDrop<T> dragDrop, T entry, List<T> list, int index)
        {
            dragDrop.DrawButtonDummy(DragId(entry), draggedId =>
            {
                var before = list.ToList();
                GenericHelpers.MoveItemToPosition(list, x => DragId(x) == draggedId, index);
                if (!before.SequenceEqual(list))
                    C.SaveDebounced();
            });
        }

        private static IceGui.RealtimeDragDrop<ProvisionalTypes>? _dragDrop_ProvisionalType;

        private static void TypePriorityUi()
        {
            _dragDrop_ProvisionalType ??= new IceGui.RealtimeDragDrop<ProvisionalTypes>(
                "ProvisionalTypeDragDrop",
                DragId,
                smallButton: false
            );

            _dragDrop_ProvisionalType.Begin();

            if (ImGui.BeginTable("Type Priority Table", 3, ImGuiTableFlags.SizingFixedFit | ImGuiTableFlags.RowBg | ImGuiTableFlags.Borders))
            {
                ImGui.TableSetupColumn("ReOrder");
                ImGui.TableSetupColumn("Icon");
                ImGui.TableSetupColumn("Type");

                ImGui.TableHeadersRow();

                for (int i = 0; i < C.MissionPrio.Count; i++)
                {
                    ImGui.PushID(i);
                    var entry = C.MissionPrio[i];

                    ImGui.TableNextRow();
                    _dragDrop_ProvisionalType.NextRow();
                    _dragDrop_ProvisionalType.SetRowColor(entry);

                    ImGui.TableSetColumnIndex(0);
                    DragHandle(_dragDrop_ProvisionalType, entry, C.MissionPrio, i);

                    ImGui.TableNextColumn();
                    ImGui.AlignTextToFramePadding();
                    FontAwesomeIcon icon = entry switch
                    {
                        ProvisionalTypes.ProvisionalTimed => FontAwesomeIcon.Clock,
                        ProvisionalTypes.ProvisionalSequential => FontAwesomeIcon.ListOl,
                        ProvisionalTypes.ProvisionalWeather => FontAwesomeIcon.Cloud,
                        _ => FontAwesomeIcon.Question,
                    };

                    IceGui.Icon(icon);

                    ImGui.TableNextColumn();
                    ImGui.AlignTextToFramePadding();
                    string type = entry switch
                    {
                        ProvisionalTypes.ProvisionalTimed => "Timed",
                        ProvisionalTypes.ProvisionalSequential => "Sequence",
                        ProvisionalTypes.ProvisionalWeather => "Weather",
                        _ => entry.ToString()
                    };
                    ImGui.Text($"{type}");

                    ImGui.PopID();
                }

                ImGui.EndTable();
            }

            _dragDrop_ProvisionalType.End();
        }

        private static IceGui.RealtimeDragDrop<MissionTypes>? _dragDrop_MissionType;

        private static void MissionTypeOrderUi()
        {
            ImGui.Text("Mission Search Priority");
            IceGui.IconWithTooltip(
                FontAwesomeIcon.InfoCircle, 
                "Order you would like to do the actions. It will work from the top down.\n" +
                "So if you Have Red Arert -> Drone Search, if a red alert isn't available, it will proceed to use a drone box if it can");

            _dragDrop_MissionType ??= new IceGui.RealtimeDragDrop<MissionTypes>(
                "MissionTypeDragDrop",
                DragId,
                smallButton: false
            );

            _dragDrop_MissionType.Begin();

            if (ImGui.BeginTable("Mission Type Table", 3, ImGuiTableFlags.SizingFixedFit | ImGuiTableFlags.RowBg | ImGuiTableFlags.Borders))
            {
                ImGui.TableSetupColumn("ReOrder");
                ImGui.TableSetupColumn("Icon");
                ImGui.TableSetupColumn("Type");

                ImGui.TableHeadersRow();

                for (int i = 0; i < C.MissionTypePrio.Count; i++)
                {
                    ImGui.PushID(i);
                    var entry = C.MissionTypePrio[i];

                    ImGui.TableNextRow();
                    _dragDrop_MissionType.NextRow();
                    _dragDrop_MissionType.SetRowColor(entry);

                    ImGui.TableSetColumnIndex(0);
                    DragHandle(_dragDrop_MissionType, entry, C.MissionTypePrio, i);

                    ImGui.TableNextColumn();
                    ImGui.AlignTextToFramePadding();
                    FontAwesomeIcon icon = entry switch
                    {
                        MissionTypes.DroneSearch => FontAwesomeIcon.Satellite,
                        MissionTypes.Critical => FontAwesomeIcon.Bell,
                        MissionTypes.Provisional => FontAwesomeIcon.HourglassHalf,
                        MissionTypes.Standard => FontAwesomeIcon.Star,
                        MissionTypes.ToolMastery => FontAwesomeIcon.Meteor,
                        _ => FontAwesomeIcon.Question
                    };
                    IceGui.Icon(icon);

                    ImGui.TableNextColumn();
                    ImGui.AlignTextToFramePadding();
                    string name = entry switch
                    {
                        MissionTypes.DroneSearch => "Drone Search",
                        MissionTypes.Critical => "Red Alert",
                        MissionTypes.Provisional => "Provisional Missions [Weather/Timed/Sequence]",
                        MissionTypes.Standard => "Standard Missions [A->D]",
                        _ => $"{entry}"
                    };
                    ImGui.Text($"{name}");
                    if (entry == MissionTypes.DroneSearch && !C.Cosmodrone_Run)
                    {
                        ImGui.SameLine();
                        IceGui.IconWithTooltip(FontAwesomeIcon.ExclamationTriangle,
                            "Finding drone locations is turned off, so we're just going to ignore this. If you want to run this, please enable it");
                    }

                    ImGui.PopID();
                }

                ImGui.EndTable();
            }

            _dragDrop_MissionType.End();
        }

        private static IceGui.RealtimeDragDrop<uint>? _dragDrop_JobPrio;

        private static void JobPriorityUi()
        {
            ImGui.Text("Provisional Job Priority");
            IceGui.IconWithTooltip(FontAwesomeIcon.InfoCircle,
                "Order you would like to do the provisional mission in, if there's multiple classes that have one up");

            bool provisionalAllJobs = C.GrindAllProvisionals;
            if (ImGui_Ice.SliderButton("##Provisional_AllJobsToggle", "Allow for all Provisional Jobs", ref provisionalAllJobs))
            {
                C.GrindAllProvisionals = provisionalAllJobs;
                C.Save();
            }
            IceGui.IconWithTooltip(FontAwesomeIcon.InfoCircle, "Only for the agenda goals that are on Standard. Standard mode always does all of them, and Relic Grind + Leveling never do");

            _dragDrop_JobPrio ??= new IceGui.RealtimeDragDrop<uint>(
                "JobPrioDragDrop",
                DragId,
                smallButton: false
            );

            _dragDrop_JobPrio.Begin();

            if (ImGui.BeginTable("Job Priority Order", 3, ImGuiTableFlags.SizingFixedFit | ImGuiTableFlags.RowBg | ImGuiTableFlags.Borders))
            {
                ImGui.TableSetupColumn("ReOrder");
                ImGui.TableSetupColumn("Icon");
                ImGui.TableSetupColumn("Type");

                ImGui.TableHeadersRow();

                for (int i = 0; i < C.JobPrio.Count(); i++)
                {
                    ImGui.PushID(i);

                    var entry = C.JobPrio[i];
                    ImGui.TableNextRow();
                    _dragDrop_JobPrio.NextRow();
                    _dragDrop_JobPrio.SetRowColor(entry);

                    ImGui.TableSetColumnIndex(0);
                    DragHandle(_dragDrop_JobPrio, entry, C.JobPrio, i);

                    ImGui.TableNextColumn();
                    if (CosmicHelper.ClassInfoDict.TryGetValue(entry, out var icon))
                    {
                        ImGui.Image(icon.JobIcon.GetWrapOrEmpty().Handle, new(24, 24));
                    }

                    ImGui.TableNextColumn();
                    ImGui.AlignTextToFramePadding();
                    ImGui.Text($"{GetJobName(entry)}");

                    ImGui.PopID();
                }

                ImGui.EndTable();
            }

            _dragDrop_JobPrio.End();
        }

        // Job name helper
        private static string GetJobName(uint jobId)
        {
            return jobId switch
            {
                8 => "Carpenter",
                9 => "Blacksmith",
                10 => "Armorer",
                11 => "Goldsmith",
                12 => "Leatherworker",
                13 => "Weaver",
                14 => "Alchemist",
                15 => "Culinarian",
                16 => "Miner",
                17 => "Botanist",
                18 => "Fisher",
                _ => "Unknown Job"
            };
        }
    }
}