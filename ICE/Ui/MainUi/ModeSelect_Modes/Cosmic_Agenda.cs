using ChillCore.Gui;
using Dalamud.Interface;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using ICE.Scheduler.Tasks;
using ICE.Ui.MainUi.MissionPages;
using ICE.Utilities.Cosmic_Helper;
using ICE.Utility_Ex;
using Newtonsoft.Json;
using System.Collections.Generic;
using System.Text;
using static ICE.ConfigFiles.Config;

namespace ICE.Ui.MainUi.ModeSelect_Modes
{
    /// <summary>
    /// The Goals tab on My Missions: what's next + why on top, then the list, and the details of the one that you clicked on. The second tab has the lists that you've saved
    /// </summary>
    internal static class Cosmic_Agenda
    {
        private const string DragId = "ICE_GoalOrder";

        private enum Tab { Goals, Saved }
        private static Tab Current;

        private static AgendaGoal? Selected;
        private static AgendaProfileInfo? SelectedProfile;
        private static string profileName = "";
        private static string profileDescription = "";
        private static string importText = "";

        // From the last frame, so they get taller when stuff wraps
        private static float nextHeight = 90f;

        public static void Draw()
        {
            GoalView.Refresh();
            IceGui.SegmentedControl("##GoalTabs", ref Current, x => x == Tab.Saved ? "Saved agendas" : "Current goals");
            if (Current == Tab.Saved)
                DrawSaved();
            else
                DrawGoals();
        }

        private static void Changed()
        {
            C.SaveDebounced();
            GoalView.SetDirty();
        }

        #region Goals

        private static void DrawGoals()
        {
            // Applying a saved one swaps all of them out
            if (Selected == null || !C.Agenda_Goals.Contains(Selected))
                Selected = C.Agenda_Goals.FirstOrDefault();

            My_Missions.AutoHeightPanel("##GoalsNext", ref nextHeight, () =>
            {
                DrawUpNext();
                DrawWhy();
            });
            MissionUi.DrawSplit(DrawList, DrawDetails, 0.55f);
        }

        private static void DrawUpNext()
        {
            var next = GoalView.Next;
            ImGui.AlignTextToFramePadding();
            if (CosmicInfo.Missions.TryGetValue(next.MissionId, out var info))
            {
                ImGui.TextColored(MissionUi.Green, next.Title);
                ImGui.SameLine();
                var size = new Vector2(ImGui.GetFrameHeight());
                MissionUi.PaintTypeIcon(ImGui.GetWindowDrawList(), info, ImGui.GetCursorScreenPos(), size);
                ImGui.Dummy(size);
                foreach (var job in info.Jobs)
                {
                    ImGui.SameLine();
                    JobIcon(job, size);
                }
                ImGui.SameLine();
                ImGui.AlignTextToFramePadding();
                ImGui.TextUnformatted(info.Name);
            }
            else
            {
                ImGui.TextColored(MissionUi.Orange, next.Title);
            }

            using var wrap = ImRaii.TextWrapPos(0f);
            ImGui.TextUnformatted(next.Text);
        }

        private static void JobIcon(uint job, Vector2 size)
        {
            if (CosmicHelper.ClassInfoDict.TryGetValue(job, out var info))
                ImGui.Image(info.JobIcon.GetWrapOrEmpty().Handle, size);
        }

        private static void DrawWhy()
        {
            if (!ImGui.CollapsingHeader("Why this one?"))
                return;

            if (GoalView.Board is not { } board)
            {
                ImGui.TextDisabled("Can't see the board of the class that it needs right now. This works while the mission window is open.");
                return;
            }
            if (board.Count == 0)
            {
                ImGui.TextDisabled("There's nothing on the board.");
                return;
            }

            var goals = GoalView.Goals.Take(30).ToList(); // A table can only have so many columns
            var height = (Math.Min(board.Count, 8) + 1) * ImGui.GetTextLineHeightWithSpacing() + ImGui.GetStyle().ScrollbarSize + 8f * ImGuiHelpers.GlobalScale;
            using var table = ImRaii.Table("##WhyThisOne", goals.Count + 2,
                ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerV | ImGuiTableFlags.SizingFixedFit | ImGuiTableFlags.ScrollX | ImGuiTableFlags.ScrollY, new Vector2(0, height));
            if (!table.Success)
                return;

            ImGui.TableSetupScrollFreeze(1, 1);
            ImGui.TableSetupColumn("On the board");
            foreach (var goal in goals)
                ImGui.TableSetupColumn($"Goal {goal.Number}");
            ImGui.TableSetupColumn("Why (not)");

            ImGui.TableNextRow(ImGuiTableRowFlags.Headers);
            for (var i = 0; i < goals.Count + 2; i++)
            {
                ImGui.TableNextColumn();
                ImGui.TableHeader(ImGui.TableGetColumnName(i));
                if (i > 0 && i <= goals.Count && ImGui.IsItemHovered())
                    ImGui.SetTooltip(goals[i - 1].Title);
            }

            foreach (var row in board)
            {
                var info = CosmicInfo.Missions[row.MissionId];
                using var color = ImRaii.PushColor(ImGuiCol.Text, MissionUi.Green, row.Picked);

                ImGui.TableNextRow();
                ImGui.TableNextColumn();
                ImGui.TextUnformatted($"{info.Name} ({string.Join("/", info.Jobs.Select(CosmicHelper.GetJobName))}, {MissionUi.TypeName(info)})");
                foreach (var gain in row.Gains.Take(goals.Count))
                {
                    ImGui.TableNextColumn();
                    ImGui.TextUnformatted(gain.Length > 0 ? gain : "-");
                }
                ImGui.TableNextColumn();
                ImGui.TextUnformatted(row.Verdict);
            }
        }

        #endregion

        #region The list

        private static void DrawList(Vector2 size)
        {
            using var panel = ImRaii.Child("##GoalList", size, true);
            if (!panel.Success)
                return;

            if (C.Agenda_Goals.Count == 0)
                ImGui.TextWrapped("You don't have any goals yet. Add one down here, the one on top is what it works on first.");

            (int From, int To)? move = null;
            AgendaGoal? remove = null;

            // Something could've been added since the last check, so that one shows up in a second
            foreach (var status in GoalView.Goals.Where(x => C.Agenda_Goals.Contains(x.Goal)))
            {
                using var id = ImRaii.PushId(status.Number);
                DrawGoal(status, ref move, ref remove);
            }

            if (move is { } change && change.From != change.To && change.From >= 0 && change.From < C.Agenda_Goals.Count && change.To < C.Agenda_Goals.Count)
            {
                var goal = C.Agenda_Goals[change.From];
                C.Agenda_Goals.RemoveAt(change.From);
                C.Agenda_Goals.Insert(change.To, goal);
                Changed();
            }
            if (remove != null)
            {
                C.Agenda_Goals.Remove(remove);
                Changed();
            }

            DrawAddGoal();
        }

        /// <summary>
        /// 1. Title [classes] ... how it's going [remove] <br></br>
        /// [progress]
        /// </summary>
        private static void DrawGoal(GoalStatus status, ref (int From, int To)? move, ref AgendaGoal? remove)
        {
            var goal = status.Goal;
            var scale = ImGuiHelpers.GlobalScale;
            var line = ImGui.GetFrameHeight();
            var pad = 4f * scale;
            var buttonWidth = MissionUi.IconSize.X;
            var min = ImGui.GetCursorScreenPos();
            var width = MathF.Max(120f * scale, ImGui.GetContentRegionAvail().X - buttonWidth - pad);

            var title = $"{status.Number}. {status.Title}";
            var (state, stateColor) = GoalView.StateOf(status);
            var jobs = status.Parts.Count > 0 ? status.Parts.Select(p => p.Job).ToList() : goal.Jobs.Count > 0 ? goal.Jobs.ToList() : status.Job != 0 ? [status.Job] : [];

            // If there's no room for how it's going next to the classes, then that gets its own line
            var gap = 12f * scale;
            var chipGap = 2f * scale;
            var smallestChip = 14f * scale;
            var stateWidth = ImGui.CalcTextSize(state).X;
            var jobsLeft = pad + ImGui.CalcTextSize(title).X + gap;
            var stateBelow = jobsLeft + jobs.Count * (smallestChip + chipGap) + gap + stateWidth + pad > width;
            var height = line * 2 + pad * 3 + (stateBelow ? ImGui.GetTextLineHeight() + pad : 0f);
            var size = new Vector2(width, height);
            var index = C.Agenda_Goals.IndexOf(goal);

            if (ImGui.Selectable("##goal", Selected == goal, ImGuiSelectableFlags.None, size))
                Selected = goal;
            var hovered = ImGui.IsItemHovered();
            if (ImGui.BeginDragDropSource())
            {
                ImGuiDragDrop.SetDragDropPayload(DragId, $"{index}");
                ImGui.TextUnformatted(status.Title);
                ImGui.EndDragDropSource();
            }
            if (ImGui.BeginDragDropTarget())
            {
                if (ImGuiDragDrop.AcceptDragDropPayload(DragId, out var payload) && int.TryParse(payload, out var from))
                    move = (from, index);
                ImGui.EndDragDropTarget();
            }

            if (hovered)
            {
                using var tip = ImRaii.Tooltip();
                using var wrap = ImRaii.TextWrapPos(400f * scale);
                ImGui.TextUnformatted($"{status.Title}: {status.Text}");
                ImGui.TextUnformatted(state);
                foreach (var part in status.Parts)
                    ImGui.TextUnformatted($"{CosmicHelper.GetJobName(part.Job)}: {(part.Done ? "Done" : part.Problem ?? part.Text)}");
                if (status.Parts.Count == 0 && jobs.Count > 0)
                    ImGui.TextUnformatted($"Class: {string.Join(", ", jobs.Select(CosmicHelper.GetJobName))}");
                ImGui.TextDisabled("Drag it onto another one to move it there");
            }

            ImGui.SameLine(0, pad);
            if (MissionUi.IconButton(FontAwesomeIcon.Times, "Remove this goal"))
                remove = goal;

            // The rest is only painted on top, so the entire thing stays clickable
            var draw = ImGui.GetWindowDrawList();
            var dim = ImGui.GetStyle().Colors[(int)ImGuiCol.TextDisabled];
            var right = min.X + size.X - pad;
            var textY = min.Y + pad + (line - ImGui.GetTextLineHeight()) * 0.5f;
            draw.PushClipRect(min, new Vector2(right, min.Y + height), true);
            draw.AddText(new Vector2(min.X + pad, textY), ImGui.GetColorU32(status.Done ? dim : ImGui.GetStyle().Colors[(int)ImGuiCol.Text]), title);

            if (jobs.Count > 0)
            {
                // With a lot of them they get smaller first, and if that's still not enough then the rest turns into a "+N" (all of them are in the tooltip)
                var x = min.X + jobsLeft;
                var room = right - x - (stateBelow ? 0f : gap + stateWidth);
                var chip = Math.Clamp(room / jobs.Count - chipGap, smallestChip, line);
                var shown = jobs.Count;
                if (jobs.Count * (chip + chipGap) > room + 1f)
                {
                    shown = Math.Clamp((int)((room - ImGui.CalcTextSize($"+{jobs.Count}").X) / (chip + chipGap)), 0, jobs.Count - 1);
                    jobs = jobs.OrderBy(job => job == status.Job ? 0 : 1).ToList(); // So you can always see the one that it's on
                }

                foreach (var job in jobs.Take(shown))
                {
                    PaintClass(draw, new Vector2(x, min.Y + pad + (line - chip) * 0.5f), chip, job, status.Parts.FirstOrDefault(p => p.Job == job), status.Job == job && !status.Done);
                    x += chip + chipGap;
                }
                if (shown < jobs.Count)
                    draw.AddText(new Vector2(x, textY), ImGui.GetColorU32(dim), $"+{jobs.Count - shown}");
            }

            // On its own line it can still be too long (the skipped reasons), then the end gets cut off. All of it is in the tooltip
            draw.AddText(stateBelow ? new Vector2(min.X + pad, min.Y + pad + line) : new Vector2(right - stateWidth, textY), ImGui.GetColorU32(stateColor ?? dim), state);

            var y = min.Y + height - pad - line;
            var barMin = new Vector2(min.X + pad, y + 2f * scale);
            var barMax = new Vector2(right, y + line - 2f * scale);
            var rounding = ImGui.GetStyle().FrameRounding;
            draw.AddRectFilled(barMin, barMax, ImGui.GetColorU32(ImGuiCol.FrameBg), rounding);
            if (status.Progress > 0)
                draw.AddRectFilled(barMin, new Vector2(barMin.X + (barMax.X - barMin.X) * status.Progress, barMax.Y), ImGui.GetColorU32((status.Done ? MissionUi.Green : Theme_Colors.Accent) with { W = 0.45f }), rounding);
            var textSize = ImGui.CalcTextSize(status.Text);
            draw.AddText(barMin + (barMax - barMin - textSize) * 0.5f, ImGui.GetColorU32(ImGuiCol.Text), status.Text);
            draw.PopClipRect();
        }

        // Active = border, done = faded with a check on it, can't run = orange
        private static void PaintClass(ImDrawListPtr draw, Vector2 pos, float size, uint job, GoalPart? part, bool active)
        {
            var max = pos + new Vector2(size);
            var done = part is { Done: true };
            if (CosmicHelper.ClassInfoDict.TryGetValue(job, out var info))
                draw.AddImage(info.JobIcon.GetWrapOrEmpty().Handle, pos, max, Vector2.Zero, Vector2.One, ImGui.GetColorU32(new Vector4(1f, 1f, 1f, done ? 0.35f : 1f)));
            if (done)
                MissionUi.PaintIconCentered(draw, FontAwesomeIcon.Check, pos, new Vector2(size), MissionUi.Green);

            var border = part is { Done: false, Problem: not null } ? MissionUi.Orange : Theme_Colors.Accent;
            if (active || part is { Done: false, Problem: not null })
                draw.AddRect(pos, max, ImGui.GetColorU32(border), ImGui.GetStyle().FrameRounding, ImDrawFlags.None, 1.5f * ImGuiHelpers.GlobalScale);
        }

        private static void DrawAddGoal()
        {
            MissionUi.Section("Add goal");
            var first = true;
            foreach (var type in AgendaGoals.CanAdd)
            {
                var label = AgendaGoals.TypeName(type);
                if (!first)
                    MissionUi.NextItem(MissionUi.ButtonWidth(label));
                first = false;

                if (ImGui.Button(label))
                {
                    Selected = AgendaGoals.New(type, CosmicHelper.SupportedJobs.Contains((uint)Player.Job) ? (uint)Player.Job : 8);
                    C.Agenda_Goals.Add(Selected);
                    Changed();
                }
            }

            ImGui.Spacing();
            var cutIn = C.Agenda_CutIn;
            if (ImGui.Checkbox("Weather and timed missions can cut in for lower goals too", ref cutIn))
            {
                C.Agenda_CutIn = cutIn;
                Changed();
            }
            if (ImGui.IsItemHovered())
            {
                ImGui.SetTooltip("Weather, timed, sequence, and red alerts for the goal that it's on are always allowed.\n" +
                    "With this on, the ones for the goals below it can go first too, since those aren't always up.\nOnly on the planet that you're on");
            }

            ImGui.Spacing();
            using (ImRaii.Disabled(C.Agenda_Goals.Count == 0))
            {
                if (ImGui.Button("Save this list"))
                    ImGui.OpenPopup("Agenda Info: Profile Save");
            }
            DrawSavePopup();
        }

        private static void DrawSavePopup()
        {
            using var popup = ImRaii.Popup("Agenda Info: Profile Save");
            if (!popup.Success)
                return;

            ImGui.InputText("Name", ref profileName, 128);
            ImGui.InputTextMultiline("Description", ref profileDescription, 1024, new Vector2(0, 80f * ImGuiHelpers.GlobalScale));
            using (ImRaii.Disabled(string.IsNullOrWhiteSpace(profileName)))
            {
                if (ImGui.Button("Save"))
                {
                    C.Agenda_Profiles.Add(new()
                    {
                        Name = profileName,
                        Description = profileDescription,
                        Goals = C.Agenda_Goals.Select(x => x.Clone()).ToList(),
                    });
                    C.Save();
                    profileName = "";
                    profileDescription = "";
                    ImGui.CloseCurrentPopup();
                }
            }
        }

        #endregion

        #region Details

        private static void DrawDetails()
        {
            using var panel = ImRaii.Child("##GoalDetails", Vector2.Zero, true);
            if (!panel.Success)
                return;

            if (Selected is not { } goal)
            {
                ImGui.TextDisabled("Click on a goal to change it");
                return;
            }
            using var id = ImRaii.PushId(goal.GetHashCode());

            var status = GoalView.Goals.FirstOrDefault(x => x.Goal == goal);
            Theme_Colors.HeaderText(AgendaGoals.Title(goal));
            if (status is { Done: false, Problem: { } problem })
            {
                using var wrap = ImRaii.TextWrapPos(0f);
                ImGui.TextColored(MissionUi.Orange, problem);
            }
            if (goal.Type == GoalType.OldGoldMissions)
            {
                ImGui.TextWrapped("This was \"All Missions Golded\" on your old agenda. Goals can't do that one, so it always gets skipped. You can remove it.");
                return;
            }

            DrawTarget(goal);
            if (goal.Type == GoalType.MissionTimes)
                DrawTimesOptions(goal);
            if (goal.Type.HasPlanet())
                DrawPlanet(goal);
            DrawClasses(goal, status);
            DrawWhoPicks(goal);
        }

        private static void DrawTarget(AgendaGoal goal)
        {
            MissionUi.Section(goal.Type == GoalType.MissionTimes ? "Runs of every mission" : "Target");
            var target = goal.Target;
            var max = AgendaGoals.MaxTarget(goal.Type);
            using (ImRaii.Disabled(goal.MaxToolXp))
            {
                ImGui.SetNextItemWidth(MathF.Min(300f * ImGuiHelpers.GlobalScale, ImGui.GetContentRegionAvail().X));
                if (ImGui.SliderInt("##Target", ref target, 1, max, "%d", ImGuiSliderFlags.AlwaysClamp))
                {
                    goal.Target = target;
                    Changed();
                }
            }
            if (ImGui.IsItemHovered())
                ImGui.SetTooltip("Ctrl + click to type it in");

            if (goal.Type != GoalType.ToolLevel)
                return;

            var first = true;
            foreach (var moon in MoonRegistery.All)
            {
                var label = $"{moon.MaxRelicStage}";
                if (!first)
                    MissionUi.NextItem(MissionUi.ButtonWidth(label));
                first = false;
                if (ImGui.Button(label))
                {
                    goal.Target = moon.MaxRelicStage;
                    goal.MaxToolXp = false;
                    Changed();
                }
                if (ImGui.IsItemHovered())
                    ImGui.SetTooltip($"The highest one for {moon.DisplayName}");
            }

            var maxXp = goal.MaxToolXp;
            if (ImGui.Checkbox("Max tool xp", ref maxXp))
            {
                goal.MaxToolXp = maxXp;
                Changed();
            }
            if (ImGui.IsItemHovered())
                ImGui.SetTooltip($"Goes all the way to level {MoonRegistery.HighestMaxRelicStage}, and then fills up all of the tool xp too");
            ImGui.TextDisabled("It turns in the tool for this, even if you have that turned off.");
        }

        private static void DrawTimesOptions(AgendaGoal goal)
        {
            ImGui.TextWrapped("Does every mission this many times, so you know what's best to farm. Your old runs count, and one class is enough if it's the same mission for the other ones.");
            ImGui.AlignTextToFramePadding();
            ImGui.TextDisabled("Turn in at");
            foreach (var turnin in new[] { TurninState.Bronze, TurninState.Silver, TurninState.Gold })
            {
                MissionUi.NextItem(MissionUi.ButtonWidth($"{turnin}") + ImGui.GetFrameHeight());
                if (ImGui.RadioButton($"{turnin}", goal.Turnin == turnin))
                {
                    goal.Turnin = turnin;
                    Changed();
                }
            }

            var onlyA = goal.OnlyARanks;
            if (ImGui.Checkbox("Only A rank and up", ref onlyA))
            {
                goal.OnlyARanks = onlyA;
                Changed();
            }
        }

        private static void DrawPlanet(AgendaGoal goal)
        {
            MissionUi.Section("Planet");
            var first = true;
            foreach (var moon in MoonRegistery.All.Where(x => AgendaGoals.PlanetHas(goal.Type, x.TerritoryId)))
            {
                if (!first)
                    MissionUi.NextItem(MissionUi.ButtonWidth(moon.DisplayName) + ImGui.GetFrameHeight());
                first = false;
                if (ImGui.RadioButton(moon.DisplayName, goal.Planet == moon.TerritoryId))
                {
                    goal.Planet = moon.TerritoryId;
                    Changed();
                }
            }
            if (goal.Planet == 0)
                ImGui.TextDisabled("Not picked yet, so it turns into the planet you're on");
        }

        private static void DrawClasses(AgendaGoal goal, GoalStatus? status)
        {
            var perClass = goal.Type.IsPerClass();
            MissionUi.Section(perClass ? "Classes" : "Classes (optional)");

            var all = CosmicHelper.SupportedJobs.All(goal.Jobs.Contains);
            if (ImGui.Button(all ? "None###All" : "All###All"))
            {
                goal.Jobs = all ? [] : CosmicHelper.SupportedJobs.ToList();
                Changed();
            }

            var size = new Vector2(ImGui.GetFrameHeight());
            if (goal.Type == GoalType.MissionTimes)
            {
                foreach (var kind in Enum.GetValues<ClassKind>())
                {
                    var label = kind == ClassKind.Gatherers ? "Miner + Botanist" : kind.ToString();
                    MissionUi.NextItem(MissionUi.ButtonWidth(label));
                    if (!ImGui.Button(label))
                        continue;
                    goal.Jobs = CosmicHelper.SupportedJobs.Where(x => BestMissions.KindOf(x) == kind).ToList();
                    Changed();
                }
            }

            foreach (var job in CosmicHelper.SupportedJobs)
            {
                if (!CosmicHelper.ClassInfoDict.TryGetValue(job, out var info))
                    continue;

                var on = goal.Jobs.Contains(job);
                MissionUi.NextItem(size.X + 4f);
                if (IceGui.ImageButton(info.JobIcon.GetWrapOrEmpty(), $"Class{job}", size, on))
                {
                    if (on)
                        goal.Jobs.RemoveAll(x => x == job);
                    else
                        goal.Jobs.Add(job);
                    Changed();
                }
                if (ImGui.IsItemHovered())
                    ImGui.SetTooltip($"{info.JobName}\n{(on ? "Click to take it out" : "Click to add it")}");
            }

            using (ImRaii.PushColor(ImGuiCol.Text, ImGui.GetStyle().Colors[(int)ImGuiCol.TextDisabled]))
            {
                ImGui.TextWrapped(perClass ? "One at a time, going by your class order (down here). Once a class is done, it doesn't get picked for this goal anymore."
                    : goal.Type == GoalType.MissionTimes ? "Uses the first one of these that still has something to time. With none of them picked it can be any class."
                    : goal.Jobs.Count > 0 ? "Only uses these. With none of them picked, it goes with whatever class the goals below it need."
                    : "It goes with whatever class the goals below it need, otherwise the one that you started on.");
            }

            if ((perClass || goal.Type == GoalType.MissionTimes)
                && My_Missions.DrawClassOrder("Which class goes first. This is the same order for all of your goals, and the one that's in Provisional on the Missions tab", true))
                Changed();

            foreach (var part in status?.Parts ?? [])
            {
                JobIcon(part.Job, size);
                ImGui.SameLine();
                ImGui.AlignTextToFramePadding();
                if (part.Done)
                    ImGui.TextColored(MissionUi.Green, "Done");
                else
                    ImGui.TextUnformatted(part.Text);
                if (part.Problem != null)
                {
                    ImGui.SameLine();
                    using var orange = ImRaii.PushColor(ImGuiCol.Text, MissionUi.Orange);
                    ImGui.TextWrapped(part.Problem);
                }
            }
        }

        private static void DrawWhoPicks(AgendaGoal goal)
        {
            MissionUi.Section("Which missions");
            if (goal.Type == GoalType.MissionTimes)
            {
                ImGui.TextWrapped("ICE picks, whatever still needs runs. Red alerts + Tool Mastery aren't part of this.");
                return;
            }
            if (ImGui.RadioButton("ICE picks", !goal.OnlyMine) && goal.OnlyMine)
            {
                goal.OnlyMine = false;
                Changed();
            }
            MissionUi.NextItem(MissionUi.ButtonWidth("Only my missions") + ImGui.GetFrameHeight());
            if (ImGui.RadioButton("Only my missions", goal.OnlyMine) && !goal.OnlyMine)
            {
                goal.OnlyMine = true;
                Changed();
            }

            ImGui.TextWrapped(goal.OnlyMine ? "Only the ones that you've added on All Missions. If there's none of those for a class, then that class gets skipped."
                : goal.Type switch
                {
                    GoalType.ToolLevel => "Whatever gives the tool xp that you need the most. It also does the ones that unlock the next rank.",
                    GoalType.ClassLevel => "The hand picked leveling missions, and those get turned in as soon as they have bronze.",
                    GoalType.ToolMastery => "Any of the Tool Mastery missions, those are only on Auxesia.",
                    _ => "Whatever gives the most of it per minute (you can see those on the Best missions tab of All Missions). If one gives a lot but there's no time for it yet, it tries that a couple of times first. If everything on the board gives too little, then it rerolls.\n" +
                        "If the mission is still set to gold, it can turn in at silver or bronze when that's faster.",
                });
        }

        #endregion

        #region Saved agendas

        private static void DrawSaved()
        {
            DrawImport();
            if (C.Agenda_Profiles.Count == 0)
            {
                ImGui.TextWrapped("You don't have anything saved yet. Save your goals on the other tab, or import one that you got from someone.");
                return;
            }

            if (SelectedProfile == null || !C.Agenda_Profiles.Contains(SelectedProfile))
                SelectedProfile = C.Agenda_Profiles[0];
            MissionUi.DrawSplit(DrawProfileList, DrawProfile, 0.35f);
        }

        private static void DrawImport()
        {
            var width = MissionUi.ButtonWidth("Import") + ImGui.GetStyle().ItemSpacing.X;
            ImGui.SetNextItemWidth(MathF.Min(400f * ImGuiHelpers.GlobalScale, ImGui.GetContentRegionAvail().X - width));
            ImGui.InputTextWithHint("##ImportBox", "Paste an exported agenda here", ref importText, 50_000);
            ImGui.SameLine();
            if (!ImGui.Button("Import"))
                return;

            if (!TryImportProfile(importText, out var imported))
            {
                Notify.Error("Invalid import string.");
                return;
            }
            C.Agenda_Profiles.Add(imported);
            C.Save();
            SelectedProfile = imported;
            importText = "";
        }

        private static void DrawProfileList(Vector2 size)
        {
            using var panel = ImRaii.Child("##SavedAgendas", size, true);
            if (!panel.Success)
                return;

            for (var i = 0; i < C.Agenda_Profiles.Count; i++)
            {
                if (ImGui.Selectable($"{C.Agenda_Profiles[i].Name}##{i}", SelectedProfile == C.Agenda_Profiles[i]))
                    SelectedProfile = C.Agenda_Profiles[i];
            }
        }

        private static void DrawProfile()
        {
            using var panel = ImRaii.Child("##SavedAgenda", Vector2.Zero, true);
            if (!panel.Success || SelectedProfile is not { } profile)
                return;

            Theme_Colors.HeaderText(profile.Name);
            if (profile.Description.Length > 0)
                ImGui.TextWrapped(profile.Description);

            using (ImRaii.Disabled(!ImGui.GetIO().KeyShift))
            {
                if (ImGui.Button("Use this one"))
                {
                    C.Agenda_Goals = profile.Goals.Select(x => x.Clone()).ToList();
                    C.Save();
                    GoalView.SetDirty();
                }
            }
            if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
                ImGui.SetTooltip("Hold shift to swap your goals out for these");

            MissionUi.NextItem(MissionUi.ButtonWidth("Copy to share"));
            if (ImGui.Button("Copy to share"))
                ImGui.SetClipboardText(ExportProfile(profile));
            if (ImGui.IsItemHovered())
                ImGui.SetTooltip("Copies it to your clipboard, so someone else can import it");

            var delete = false;
            MissionUi.NextItem(MissionUi.ButtonWidth("Delete"));
            using (ImRaii.Disabled(!ImGui.GetIO().KeyCtrl))
                delete = ImGui.Button("Delete");
            if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
                ImGui.SetTooltip("Hold ctrl to delete it");

            ImGui.Separator();
            for (var i = 0; i < profile.Goals.Count; i++)
            {
                var goal = profile.Goals[i];
                ImGui.TextWrapped($"{i + 1}. {AgendaGoals.Title(goal)}");
                ImGui.TextDisabled($"    {(goal.Jobs.Count > 0 ? string.Join(", ", goal.Jobs.Select(CosmicHelper.GetJobName)) : "Any class")}, {(goal.OnlyMine ? "only my missions" : "ICE picks")}");
            }

            if (delete)
            {
                C.Agenda_Profiles.Remove(profile);
                C.Save();
                SelectedProfile = null;
            }
        }

        public static string ExportProfile(AgendaProfileInfo profile)
        {
            var json = JsonConvert.SerializeObject(profile);
            return Convert.ToBase64String(Encoding.UTF8.GetBytes(json));
        }

        /// <summary>The ones from before it was goals work too, those get converted</summary>
        public static bool TryImportProfile(string base64, out AgendaProfileInfo profile)
        {
            profile = new();
            try
            {
                var json = Encoding.UTF8.GetString(Convert.FromBase64String(base64.Trim()));
                profile = JsonConvert.DeserializeObject<AgendaProfileInfo>(json) ?? new();
                AgendaGoals.ConvertProfile(profile);
                return !string.IsNullOrEmpty(profile.Name) && profile.Goals.Count > 0;
            }
            catch
            {
                return false;
            }
        }

        #endregion
    }
}
