using Dalamud.Interface;
using Dalamud.Interface.Textures.TextureWraps;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using ICE.Ui.MainUi;
using ICE.Ui.MainUi.MissionPages;
using ICE.Ui.MainUi.Settings.Settings_Misc;
using ICE.Utilities.Cosmic_Helper;
using ICE.Utilities.ImGuiTools;
using ICE.Utility_Ex;
using ICE.Utility_Ex.Sheets;
using System.Collections.Generic;
using MissionRank = FFXIVClientStructs.FFXIV.Client.Game.WKS.WKSMissionModule.MissionRank;

namespace ICE.Ui
{
    /// <summary>Buttons + what it's doing on top, then the mission, the weather/timed timeline (Overlay_Planets), scores, and the relic xp</summary>
    internal class OverlayWindow : ThemedWindow
    {
        private const int MaxScore = 500_000;

        private Dictionary<uint, CosmicHelper.ClassInfo> classInfo = new();
        private long nextClassRefresh;

        public OverlayWindow() : base("ICE Overlay")
        {
            Flags = ImGuiWindowFlags.None;
            RespectCloseHotkey = false;

            P.windowSystem.AddWindow(this);
            TitleBarButtons.Add(
                new()
                {
                    ShowTooltip = () => ImGui.SetTooltip("Overlay Settings"),
                    Icon = FontAwesomeIcon.Cog,
                    IconOffset = new(1, 1),
                    Click = _ => ImGui.OpenPopup("OverlaySettingsPopup")
                });
        }

        // Can't use the space that's left with auto resize on. The bars would keep the window open that wide, so it'd never shrink again
        private static float Width => C.Overlay_AutoResize ? Overlay_Planets.MinWidth : MathF.Max(1f, ImGui.GetContentRegionAvail().X);

        public override void PreDraw()
        {
            base.PreDraw();

            Flags = C.Overlay_AutoResize
                ? ImGuiWindowFlags.AlwaysAutoResize
                : ImGuiWindowFlags.None;

            if (C.Overlay_AutoResize)
                ImGui.SetNextWindowSizeConstraints(new Vector2(Overlay_Planets.MinWidth + ImGui.GetStyle().WindowPadding.X * 2, 0), new Vector2(float.MaxValue, float.MaxValue));
        }

        public void Dispose()
        {
            P.windowSystem.RemoveWindow(this);
        }

        public override void Draw()
        {
            if (ImGui.BeginPopup("OverlaySettingsPopup"))
            {
                SettingsUi.OverlaySettings();
                ImGui.EndPopup();
            }

            MissionAutoSelect.AutoSelectClass(C.AutoPickCurrentJob);
            MissionAutoSelect.AutoSelectMoon(C.AutoSelectMoon);

            if (Environment.TickCount64 >= nextClassRefresh)
            {
                nextClassRefresh = Environment.TickCount64 + 1000;
                classInfo = CosmicHelper.Cosmic_ClassInfo();
            }

            DrawButtons();
            DrawMission();

            ImGui.Separator();
            if (Overlay_Planets.Draw(Width))
                ImGui.Separator();

            DrawScores();
            DrawRelic();
        }

        #region Top

        private static void DrawButtons()
        {
            var left = ImGui.GetCursorScreenPos().X;
            var width = Width;
            using var spacing = ImRaii.PushStyle(ImGuiStyleVar.ItemSpacing, new Vector2(4f * ImGuiHelpers.GlobalScale, ImGui.GetStyle().ItemSpacing.Y));

            if (SchedulerMain.State == IceState.Idle)
            {
                // Same check as the main window
                var problem = My_Missions.StartProblem();
                using (ImRaii.Disabled(problem != null))
                {
                    if (MissionUi.IconButton(FontAwesomeIcon.Play, "Start"))
                        SchedulerMain.EnablePlugin();
                }
                if (problem != null && ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
                    ImGui.SetTooltip(problem);
            }
            else
            {
                using (ImRaii.PushColor(ImGuiCol.Button, new Vector4(0.16f, 0.45f, 0.30f, 1.0f)))
                using (ImRaii.PushColor(ImGuiCol.ButtonHovered, new Vector4(0.20f, 0.55f, 0.37f, 1.0f)))
                using (ImRaii.PushColor(ImGuiCol.ButtonActive, new Vector4(0.12f, 0.36f, 0.24f, 1.0f)))
                {
                    if (MissionUi.IconButton(FontAwesomeIcon.Stop, "Stop", "It's running right now"))
                        SchedulerMain.DisablePlugin();
                }
            }

            if (MissionUi.IconToggle(FontAwesomeIcon.StepForward, "Stop after this mission", "Finishes the mission that it's on, and then stops", Mission_Settings.StopAfterCurrent))
                Mission_Settings.StopAfterCurrent = !Mission_Settings.StopAfterCurrent;

            var (modeIcon, modeName) = My_Missions.ModeInfo(C.SelectedMode);
            MissionUi.NextItem(MissionUi.IconSize.X);
            if (MissionUi.IconButton(modeIcon, $"Mode: {modeName}", "Click to change the mode"))
                ImGui.OpenPopup("Overlay Mode Select");
            using (var popup = ImRaii.Popup("Overlay Mode Select"))
            {
                if (popup.Success)
                    MainWindow.ModeSelection();
            }

            // Any hub that has a cosmodrome (Oizys, Auxesia)
            if (MoonRegistery.TryGetMoon(Player.Territory.RowId, out var hubMoon) && hubMoon.HasCosmodrome)
            {
                var searching = SchedulerMain.State == IceState.ArtifactSearch;
                if (MissionUi.IconToggle(FontAwesomeIcon.SearchLocation, "Drone finder", searching ? "Click to stop it" : "Click to run it", searching))
                {
                    if (searching)
                        SchedulerMain.DisablePlugin();
                    else
                        SchedulerMain.State = IceState.ArtifactSearch;
                }
            }

            MissionUi.NextItem(MissionUi.IconSize.X);
            if (MissionUi.IconButton(C.Overlay_UseCogsIcon ? FontAwesomeIcon.Cogs : FontAwesomeIcon.Home, "Open ICE"))
                P.mainWindow.IsOpen = true;

            // Next to the buttons, unless you made the window too small for that
            var gap = 8f * ImGuiHelpers.GlobalScale;
            var room = left + width - ImGui.GetItemRectMax().X - gap;
            if (room >= 60f * ImGuiHelpers.GlobalScale)
                ImGui.SameLine(0, gap);
            else
                room = width;
            DrawStatus(room);
        }

        private static void DrawStatus(float room)
        {
            var state = StateName(SchedulerMain.State);
            var color = SchedulerMain.State == IceState.Idle ? ImGui.GetStyle().Colors[(int)ImGuiCol.TextDisabled] : MissionUi.Green;

            var text = $"{ShortMode(C.SelectedMode)}, {state}";
            ImGui.SetCursorPosX(ImGui.GetCursorPosX() + MathF.Max(0f, room - ImGui.CalcTextSize(text).X));
            ImGui.AlignTextToFramePadding();
            TrimmedText(text, room, $"{My_Missions.ModeInfo(C.SelectedMode).Name}, {state}", color);
        }

        private static string ShortMode(ModeSelect mode) => mode switch
        {
            ModeSelect.RelicMode => "Relic",
            ModeSelect.LevelMode => "Leveling",
            ModeSelect.AgendaMode => "Agenda",
            _ => My_Missions.ModeInfo(mode).Name,
        };

        // There's not a lot of room next to the buttons, so keep these short
        private static string StateName(IceState state) => state switch
        {
            IceState.Idle => "idle",
            IceState.Start => "checking",
            IceState.GrabMission => "picking",
            IceState.ExecutingMission => "starting",
            IceState.AbandonMission => "abandoning",
            IceState.ForceTurnin or IceState.TurninMission => "turning in",
            IceState.ScoreCheck or IceState.ScoringMission => "scoring",
            IceState.ManualMode => "manual",
            IceState.Waiting => "waiting",
            IceState.HubReturn => "going to hub",
            IceState.Repair => "repairing",
            IceState.Gambling => "gambling",
            IceState.RelicTurnin => "relic turnin",
            IceState.Spiritbond => "materia",
            IceState.Shopping => "shopping",
            IceState.ArtifactSearch => "drone search",
            IceState.Craft => "crafting",
            IceState.Gather => "gathering",
            IceState.Fish => "fishing",
            IceState.DualClass => "gather + craft",
            IceState.AnimationLock => "animation lock",
            _ => state.ToString(),
        };

        private void DrawMission()
        {
            var current = CosmicHelper.CurrentLunarMission;
            if (CosmicInfo.Missions.TryGetValue(current, out var info) && SchedulerMain.State != IceState.AbandonMission)
            {
                var picked = Mission_Settings.LastPick is { } pick && pick.MissionId == current ? $"\n{pick.Reason}" : string.Empty;
                GoalView.Refresh();
                DrawGoal();
                MissionName(string.Empty, info, $"[{current}] {info.Name}\n{MissionUi.TypeName(info)}{picked}");
                var needs = GetNeeds(current, info);
                DrawMissionScore(current, info, needs);
                DrawNeeds(needs);
            }
            else if (SchedulerMain.State == IceState.ArtifactSearch)
            {
                if (MoonRegistery.TryGetDronebit(Player.Territory.RowId, out var dronebit))
                {
                    PlayerHelper.GetItemCount(dronebit.boxId, out var count);
                    ImGui.AlignTextToFramePadding();
                    ImGui.TextUnformatted($"Dronebox Count: {count:N0}");
                }
            }
            else
            {
                DrawUpNext();
            }

#if DEBUG
            if (C.ShowDebugGatherInfo)
            {
                ImGui.Text($"Total Node: {Mission_Settings.nodeTotal}");
                ImGui.Text($"Node Counter: {Mission_Settings.nodeCounter}");
            }
#endif
        }

        private static readonly Vector4 Bronze = new(0.82f, 0.54f, 0.32f, 1f);
        private static readonly Vector4 Silver = new(0.95f, 0.97f, 1f, 1f);
        private static readonly Vector4 Gold = new(1f, 0.82f, 0.29f, 1f);

        /// <summary>How far along the score is, with a line on the bar for each medal</summary>
        private static void DrawMissionScore(uint missionId, CosmicInfo.MissionEntry info, List<Need> needs)
        {
            // Time attack goes off of how much time is left, and gathering criticals are just about having the items. So a score bar wouldn't mean anything there
            if (info.Attributes.HasFlag(MissionAttributes.Score_TimeRemaining) || (info.IsCritical && !info.Attributes.HasFlag(MissionAttributes.Craft)))
                return;

            // Criticals only have the one score that you need to hit
            var medals = new (string Name, uint Score, Vector4 Color, MissionRank Rank)[]
            {
                ("Bronze", info.ScoreInfo.Bronze, Bronze, MissionRank.Bronze),
                ("Silver", info.ScoreInfo.Silver, Silver, MissionRank.Silver),
                ("Gold", info.ScoreInfo.Gold, Gold, MissionRank.Gold),
            }.Where(x => x.Score > 0).ToArray();
            if (medals.Length == 0)
                return;

            var score = CosmicHandler.GetScore();
            var top = medals[^1];
            var itemsToGo = needs.Where(x => !x.PreCraft).Sum(x => x.Missing);

            // Score by itself doesn't get you a medal if you're still missing items, so this goes by what the game says you have.
            // Criticals don't really have a rank, those are just score + items
            var rank = Task_CheckScore.CurrentRank();
            var reached = medals.LastOrDefault(x => info.IsCritical ? score >= x.Score && itemsToGo == 0 : rank != MissionRank.Failed && rank >= x.Rank);

            // Master missions can keep going past gold, if that's what you set it to
            var goal = 0u;
            if (info.IsMaster && C.MissionConfig.TryGetValue(missionId, out var config) && config.TurninGoal == TurninState.Master_Score && config.Master_Score > top.Score)
                goal = config.Master_Score;

            var scale = ImGuiHelpers.GlobalScale;
            var width = Width;
            var barHeight = 8f * scale;
            var full = MathF.Max(top.Score, goal) * 1.08f;
            var pos = ImGui.GetCursorScreenPos();
            ImGui.Dummy(new Vector2(width, barHeight + 2f * scale + ImGui.GetTextLineHeight()));
            var hovered = ImGui.IsItemHovered();

            var draw = ImGui.GetWindowDrawList();
            PaintBar(draw, pos, pos + new Vector2(width, barHeight), score / full, reached.Score > 0 ? reached.Color : Theme_Colors.Accent);
            foreach (var medal in medals)
                Tick(medal.Score, medal.Color);
            if (goal > 0)
                Tick(goal, MissionUi.Green);

            var left = $"{reached.Name ?? "No medal yet"}, {score:N0}";
            var right = itemsToGo > 0 ? $"{itemsToGo:N0} {(itemsToGo == 1 ? "item" : "items")} to go"
                : score < top.Score ? $"{top.Score - score:N0} to {top.Name.ToLowerInvariant()}"
                : score < goal ? $"{goal - score:N0} to your goal"
                : string.Empty;
            var textY = pos.Y + barHeight + 2f * scale;
            draw.AddText(new Vector2(pos.X, textY), ImGui.GetColorU32(reached.Score > 0 ? reached.Color : ImGui.GetStyle().Colors[(int)ImGuiCol.TextDisabled]), left);
            draw.AddText(new Vector2(pos.X + width - ImGui.CalcTextSize(right).X, textY), ImGui.GetColorU32(ImGuiCol.TextDisabled), right);

            if (hovered)
                ImGui.SetTooltip(string.Join("\n", medals.Select(x => $"{x.Name}: {x.Score:N0}")) + (goal > 0 ? $"\nYour goal: {goal:N0}" : string.Empty));

            void Tick(uint at, Vector4 color)
            {
                var x = pos.X + width * (at / full);
                // Dark behind it, otherwise you can't see it once the bar is that same color
                draw.AddRectFilled(new Vector2(x - 2f * scale, pos.Y - 1f * scale), new Vector2(x + 2f * scale, pos.Y + barHeight + 1f * scale), ImGui.GetColorU32(new Vector4(0.08f, 0.08f, 0.08f, 1f)));
                draw.AddRectFilled(new Vector2(x - 1f * scale, pos.Y - 1f * scale), new Vector2(x + 1f * scale, pos.Y + barHeight + 1f * scale), ImGui.GetColorU32(color));
            }
        }

        private class Need
        {
            public uint ItemId;
            public uint Icon;
            public string Name = string.Empty;
            public int Have;
            public int Amount;
            public bool PreCraft;
            public int Missing => Math.Max(0, Amount - Have);
        }

        private static List<Need> currentNeeds = new();
        private static uint needsMission;
        private static long nextNeedsCheck;

        /// <summary>The items that you need to have before it even counts as a bronze. Empty once you have all of them</summary>
        private static List<Need> GetNeeds(uint missionId, CosmicInfo.MissionEntry info)
        {
            // Counting goes through the entire inventory, so a few times a second is enough
            if (needsMission == missionId && Environment.TickCount64 < nextNeedsCheck)
                return currentNeeds;

            needsMission = missionId;
            nextNeedsCheck = Environment.TickCount64 + 250;
            currentNeeds = FindNeeds(info);
            return currentNeeds;
        }

        private static List<Need> FindNeeds(CosmicInfo.MissionEntry info)
        {
            // Already has a medal, so the game is happy with what you have
            if (!info.IsCritical && Task_CheckScore.CurrentRank() is MissionRank.Bronze or MissionRank.Silver or MissionRank.Gold)
                return [];

            List<Need> needs = new();
            foreach (var craft in info.MainCrafts.Values)
                Add(craft.ItemId, craft.RequiredAmount, false, craft.ItemName, (uint)craft.IconId);

            foreach (var (itemId, amount) in info.GatherItems)
            {
                if (ExcelHelper.ItemSheet.TryGetRow(itemId, out var item))
                    Add(itemId, amount, false, item.Name.ToString(), item.Icon);
            }

            if (needs.All(x => x.Missing == 0))
                return [];

            // These get used up by the main item, so it's only what the ones that are left still need
            foreach (var pre in info.PreCrafts.Values)
            {
                var amount = info.MainCrafts.Values.Sum(main => main.RequiredItems.TryGetValue(pre.ItemId, out var each)
                    ? each * (needs.FirstOrDefault(x => x.ItemId == main.ItemId)?.Missing ?? 0)
                    : 0);
                Add(pre.ItemId, amount, true, pre.ItemName, (uint)pre.IconId);
            }
            return needs;

            void Add(uint itemId, int amount, bool preCraft, string name, uint icon)
            {
                if (itemId == 0 || amount <= 0 || needs.Any(x => x.ItemId == itemId))
                    return;
                PlayerHelper.GetItemCount(itemId, out var have);
                needs.Add(new() { ItemId = itemId, Icon = icon, Name = name, Have = have, Amount = amount, PreCraft = preCraft });
            }
        }

        /// <summary>Icon + 1 / 3 with a thin bar under it, same idea as the relic xp</summary>
        private static void DrawNeeds(List<Need> needs)
        {
            if (needs.Count == 0)
                return;

            var scale = ImGuiHelpers.GlobalScale;
            var width = Width;
            var gap = 8f * scale;
            var iconSize = MathF.Max(18f * scale, ImGui.GetTextLineHeight());
            var textX = iconSize + 4f * scale;
            var check = FontAwesomeIcon.Check.ToIconString();
            float checkWidth;
            using (ImRaii.PushFont(UiBuilder.IconFont))
                checkWidth = ImGui.CalcTextSize(check).X;

            var needed = needs.Max(x => textX + ImGui.CalcTextSize(NeedText(x)).X + 4f * scale + MathF.Max(checkWidth, x.PreCraft ? ImGui.CalcTextSize("pre").X : 0));
            var perRow = Math.Clamp((int)((width + gap) / (needed + gap)), 1, 3);
            var cell = (width - (perRow - 1) * gap) / perRow;
            var rowHeight = iconSize + 2f * scale + 4f * scale;
            var rowGap = 5f * scale;
            var rows = (needs.Count + perRow - 1) / perRow;

            var start = ImGui.GetCursorScreenPos();
            ImGui.Dummy(new Vector2(width, rows * rowHeight + (rows - 1) * rowGap));
            var hovered = ImGui.IsItemHovered();
            var draw = ImGui.GetWindowDrawList();

            for (var i = 0; i < needs.Count; i++)
            {
                var need = needs[i];
                var pos = start + new Vector2(i % perRow * (cell + gap), i / perRow * (rowHeight + rowGap));
                var end = pos + new Vector2(cell, rowHeight);
                var done = need.Missing == 0;

                if (Svc.Texture.GetFromGameIcon((int)need.Icon).GetWrapOrDefault() is { } icon)
                    draw.AddImage(icon.Handle, pos, pos + new Vector2(iconSize));

                var text = NeedText(need);
                var textY = pos.Y + (iconSize - ImGui.GetTextLineHeight()) * 0.5f;
                draw.AddText(new Vector2(pos.X + textX, textY), ImGui.GetColorU32(done ? MissionUi.Green : ImGui.GetStyle().Colors[(int)ImGuiCol.Text]), text);

                var afterText = pos.X + textX + ImGui.CalcTextSize(text).X + 4f * scale;
                if (done)
                {
                    using (ImRaii.PushFont(UiBuilder.IconFont))
                        draw.AddText(new Vector2(afterText, textY), ImGui.GetColorU32(MissionUi.Green), check);
                }
                else if (need.PreCraft)
                    draw.AddText(new Vector2(afterText, textY), ImGui.GetColorU32(ImGuiCol.TextDisabled), "pre");

                PaintBar(draw, pos + new Vector2(0, iconSize + 2f * scale), end, (float)need.Have / need.Amount, done ? MissionUi.Green : Theme_Colors.Accent);

                if (hovered && ImGui.IsMouseHoveringRect(pos, end))
                    ImGui.SetTooltip($"{need.Name}\nHave: {need.Have:N0}\nNeed: {need.Amount:N0}" + (need.PreCraft ? "\nPre-craft, for the main items that you still have to make" : string.Empty));
            }
        }

        private static string NeedText(Need need) => $"{need.Have:N0} / {need.Amount:N0}";

        // Same thing that's on My Missions
        private void DrawUpNext()
        {
            MissionData.Refresh();
            MissionPlan.Refresh();
            var next = MissionPlan.Next;
            DrawGoal();

            if (CosmicInfo.Missions.TryGetValue(next.MissionId, out var info))
            {
                MissionName(next.Title, info, $"[{next.MissionId}] {info.Name}\n{next.Text}");
                return;
            }

            // Not running + can't see the list is just the normal "you're standing around", so no need to make that stand out
            var quiet = SchedulerMain.State == IceState.Idle && !MissionData.CanSeeBoard;
            ImGui.AlignTextToFramePadding();
            TrimmedText(quiet ? "No mission" : next.Title, Width, next.Text, quiet ? ImGui.GetStyle().Colors[(int)ImGuiCol.TextDisabled] : MissionUi.Orange);
        }

        private static void DrawGoal()
        {
            if (C.SelectedMode != ModeSelect.AgendaMode || Mission_Settings.RelicRun != null || GoalView.Working is not { } goal)
                return;

            var text = $"Goal {goal.Number}: {goal.Title} ({CosmicHelper.GetJobName(goal.Job)}), {goal.Text}";
            TrimmedText(text, Width, text, ImGui.GetStyle().Colors[(int)ImGuiCol.TextDisabled]);
        }

        private void MissionName(string title, CosmicInfo.MissionEntry info, string tooltip)
        {
            var left = ImGui.GetCursorScreenPos().X;
            if (title.Length > 0)
            {
                ImGui.AlignTextToFramePadding();
                ImGui.TextColored(MissionUi.Green, title);
                ImGui.SameLine();
            }
            JobIcons(info);
            ImGui.AlignTextToFramePadding();
            TrimmedText(info.Name, Width - (ImGui.GetCursorScreenPos().X - left), tooltip);
        }

        #endregion

        #region Scores

        private void DrawScores()
        {
            var job = (uint)Player.Job;

            if (C.ShowCurrentScore)
            {
                // Missions with two classes give score to both of them
                var jobs = CosmicInfo.Missions.TryGetValue(CosmicHelper.CurrentLunarMission, out var mission) ? mission.Jobs.ToList() : [job];
                foreach (var scoreJob in jobs)
                {
                    if (classInfo.TryGetValue(scoreJob, out var info))
                        ScoreBar(JobIcon(scoreJob), "Class score", "Score", $"{info.Score:N0} / {MaxScore:N0}", info.Score, MaxScore);
                }
            }

            if (C.ShowMasteryScore && classInfo.TryGetValue(job, out var current))
                ScoreBar(JobIcon(job), "Mastery score", "Mastery", $"{current.Mastery:N0} / {MaxScore:N0}", current.Mastery, MaxScore);

            if (C.ShowTotalScore)
                DrawTotalScore();
        }

        private void DrawTotalScore()
        {
            const int classes = 11;
            const int max = MaxScore * classes;
            var finished = classInfo.Values.Count(x => x.Score >= MaxScore);
            var capped = classInfo.Values.Sum(x => Math.Min(x.Score, MaxScore));

            // Once they're all done there's nothing left to go for, so then it's just the actual total
            var hovered = finished == classes
                ? ScoreBar(null, "Total score", "Total", $"{classInfo.Values.Sum(x => x.Score):N0}", max, max)
                : ScoreBar(null, $"Total score, {finished} / {classes} classes", $"Total, {finished} / {classes}", $"{capped:N0} / {max:N0}", capped, max);
            if (!hovered)
                return;

            using var tooltip = ImRaii.Tooltip();
            foreach (var (jobId, info) in classInfo)
            {
                if (JobIcon(jobId) is { } jobIcon)
                {
                    ImGui.Image(jobIcon.Handle, new Vector2(ImGui.GetFrameHeight()));
                    ImGui.SameLine();
                }
                ImGui.AlignTextToFramePadding();
                ImGui.TextUnformatted($"Score: {info.Score:N0}");
            }
        }

        /// <summary>Name on the left + the numbers on the right, with a thin bar under it</summary>
        /// <param name="shortLabel">For when the normal one doesn't fit next to the numbers</param>
        /// <returns>If you're hovering over it</returns>
        private static bool ScoreBar(IDalamudTextureWrap? icon, string label, string shortLabel, string value, float current, float max)
        {
            var scale = ImGuiHelpers.GlobalScale;
            var width = Width;
            var line = ImGui.GetTextLineHeight();
            var barHeight = 4f * scale;
            var pos = ImGui.GetCursorScreenPos();
            ImGui.Dummy(new Vector2(width, line + 2f * scale + barHeight));
            var hovered = ImGui.IsItemHovered();

            var draw = ImGui.GetWindowDrawList();
            var left = pos.X;
            if (icon != null)
            {
                draw.AddImage(icon.Handle, pos, pos + new Vector2(line));
                left += line + 4f * scale;
            }

            var valueX = pos.X + width - ImGui.CalcTextSize(value).X;
            if (left + ImGui.CalcTextSize(label).X + 8f * scale > valueX)
                label = shortLabel;
            draw.AddText(new Vector2(left, pos.Y), ImGui.GetColorU32(ImGuiCol.TextDisabled), label);
            draw.AddText(new Vector2(valueX, pos.Y), ImGui.GetColorU32(ImGuiCol.Text), value);

            var bar = new Vector2(pos.X, pos.Y + line + 2f * scale);
            PaintBar(draw, bar, bar + new Vector2(width, barHeight), max > 0 ? current / max : 0, current >= max ? Gold : Theme_Colors.Accent);
            return hovered;
        }

        #endregion

        #region Relic xp

        private void DrawRelic()
        {
            if (!C.ShowExpBars)
                return;

            var hasTool = classInfo.TryGetValue((uint)Player.Job, out var tool);
            if (C.ShowExpBars_HideWhenMaxed && hasTool && tool!.CurrentExp.Count > 0 && tool.CurrentExp.Values.All(x => x.Current >= x.Needed))
                return;

            var title = hasTool ? $"Relic Tool XP  ·  stage {tool!.Stage_Current} / 20" : "Relic Tool XP";
            var open = ImGui.CollapsingHeader($"{title}###RelicXp", C.Overlay_RelicXpExpanded ? ImGuiTreeNodeFlags.DefaultOpen : ImGuiTreeNodeFlags.None);
            if (open != C.Overlay_RelicXpExpanded)
            {
                C.Overlay_RelicXpExpanded = open;
                C.Save();
            }
            if (!open)
                return;

            var left = ImGui.GetCursorScreenPos().X;
            var width = Width;
            var stopAt = C.StopAtRelicLv;
            if (ImGui.Checkbox("Stop at stage", ref stopAt))
            {
                C.StopAtRelicLv = stopAt;
                C.Save();
            }
            ImGui.SameLine();
            var stage = C.RelicLv;
            ImGui.SetNextItemWidth(MathF.Max(60f * ImGuiHelpers.GlobalScale, width - (ImGui.GetCursorScreenPos().X - left)));
            if (ImGui.SliderInt("##RelicLvSlider", ref stage, 1, 20))
            {
                C.RelicLv = stage;
                C.SaveDebounced();
            }

            if (!hasTool)
                return;
            DrawXp(tool!.CurrentExp, width);
        }

        /// <summary>[I] 120 / 400 with a thin bar under it, 3 in a row. Once it has enough for the next stage, the gold on top is how far along it is to the max</summary>
        private static void DrawXp(Dictionary<int, CosmicHelper.ExpInfo> kinds, float width)
        {
            if (kinds.Count == 0)
                return;

            var scale = ImGuiHelpers.GlobalScale;
            var gap = 8f * scale;
            var line = ImGui.GetTextLineHeight();
            var pillWidth = kinds.Values.Max(x => ImGui.CalcTextSize(x.Name).X) + 6f * scale;

            // The later stages have way bigger numbers, so it drops to 2 in a row if 3 don't fit
            var needed = pillWidth + 4f * scale + kinds.Values.Max(x => ImGui.CalcTextSize(XpText(x)).X);
            var perRow = Math.Clamp((int)((width + gap) / (needed + gap)), 1, 3);
            var cell = (width - (perRow - 1) * gap) / perRow;
            var rowHeight = line + 2f * scale + 4f * scale;
            var rowGap = 5f * scale;
            var rows = (kinds.Count + perRow - 1) / perRow;

            var start = ImGui.GetCursorScreenPos();
            ImGui.Dummy(new Vector2(width, rows * rowHeight + (rows - 1) * rowGap));
            var hovered = ImGui.IsItemHovered();
            var draw = ImGui.GetWindowDrawList();

            var index = 0;
            foreach (var (tier, exp) in kinds)
            {
                var pos = start + new Vector2(index % perRow * (cell + gap), index / perRow * (rowHeight + rowGap));
                index++;

                var color = MissionUi.PillColor(tier);
                var enough = exp.Current >= exp.Needed;
                draw.AddRectFilled(pos, pos + new Vector2(pillWidth, line), ImGui.GetColorU32(color), 4f * scale);
                var textColor = tier is 1 or 6 or 7 ? new Vector4(0.08f, 0.08f, 0.08f, 1f) : Vector4.One;
                draw.AddText(pos + new Vector2((pillWidth - ImGui.CalcTextSize(exp.Name).X) * 0.5f, 0), ImGui.GetColorU32(textColor), exp.Name);
                draw.AddText(pos + new Vector2(pillWidth + 4f * scale, 0), ImGui.GetColorU32(enough ? MissionUi.Green : ImGui.GetStyle().Colors[(int)ImGuiCol.Text]), XpText(exp));

                var min = pos + new Vector2(0, line + 2f * scale);
                var max = pos + new Vector2(cell, rowHeight);
                PaintBar(draw, min, max, exp.Needed > 0 ? (float)exp.Current / exp.Needed : 0, color);
                if (exp.Needed > 0 && enough)
                {
                    var extra = exp.Max > exp.Needed ? (float)(exp.Current - exp.Needed) / (exp.Max - exp.Needed) : 1f;
                    PaintFill(draw, min, max, extra, Gold);
                }

                if (hovered && ImGui.IsMouseHoveringRect(pos, max))
                    ImGui.SetTooltip($"Type: {exp.Name}\nCurrent: {exp.Current:N0}\nNeed: {exp.Needed:N0}\nMax: {exp.Max:N0}");
            }
        }

        private static string XpText(CosmicHelper.ExpInfo exp) => $"{exp.Current} / {exp.Needed}";

        private static void PaintBar(ImDrawListPtr draw, Vector2 min, Vector2 max, float fraction, Vector4 color)
        {
            draw.AddRectFilled(min, max, ImGui.GetColorU32(new Vector4(0.15f, 0.15f, 0.15f, 1f)), (max.Y - min.Y) * 0.5f);
            PaintFill(draw, min, max, fraction, color);
        }

        private static void PaintFill(ImDrawListPtr draw, Vector2 min, Vector2 max, float fraction, Vector4 color)
        {
            var filled = (max.X - min.X) * Math.Clamp(fraction, 0f, 1f);
            if (filled >= 1f)
                draw.AddRectFilled(min, new Vector2(min.X + filled, max.Y), ImGui.GetColorU32(color), (max.Y - min.Y) * 0.5f);
        }

        #endregion

        #region Small stuff

        private static IDalamudTextureWrap? JobIcon(uint job)
            => CosmicHelper.ClassInfoDict.TryGetValue(job, out var info) ? info.JobIcon.GetWrapOrEmpty() : null;

        /// <summary>Icon for each class on the mission, whatever comes next stays on the same line</summary>
        internal static void JobIcons(CosmicInfo.MissionEntry info)
        {
            foreach (var job in info.Jobs)
            {
                if (JobIcon(job) is not { } icon)
                    continue;

                ImGui.Image(icon.Handle, new Vector2(ImGui.GetFrameHeight()));
                ImGui.SameLine(0, 4f * ImGuiHelpers.GlobalScale);
            }
        }

        /// <summary>Cuts it off with ... if it doesn't fit. If there's no tooltip then you get the full text there when it's cut off</summary>
        private static void TrimmedText(string text, float width, string? tooltip = null, Vector4? color = null)
        {
            var shown = text;
            if (ImGui.CalcTextSize(text).X > width)
            {
                var length = text.Length;
                while (length > 1 && ImGui.CalcTextSize($"{text[..length].TrimEnd()}...").X > width)
                    length--;
                shown = $"{text[..length].TrimEnd()}...";
                tooltip ??= text;
            }

            // Only the text itself, otherwise the tooltip ends up in that color too
            using (ImRaii.PushColor(ImGuiCol.Text, color ?? Vector4.One, color != null))
                ImGui.TextUnformatted(shown);
            if (tooltip == null || !ImGui.IsItemHovered())
                return;

            using var tip = ImRaii.Tooltip();
            using var wrap = ImRaii.TextWrapPos(400f * ImGuiHelpers.GlobalScale);
            ImGui.TextUnformatted(tooltip);
        }

        #endregion
    }
}
