using Dalamud.Interface;
using Dalamud.Interface.Textures.TextureWraps;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using ICE.Ui.MainUi.MissionPages;
using ICE.Utilities.Cosmic_Helper;
using ICE.Utilities.ImGuiTools;
using ICE.Utility_Ex;
using System.Collections.Generic;
using System.Reflection;

namespace ICE.Ui.MainUi.ModeSelect_Modes
{
    /// <summary>
    /// What's done and what's left, for every class on every planet at once. Click on something in the grid to see more about it on the right. <br></br>
    /// Everything about the missions themselves (settings, rewards...) is on All Missions
    /// </summary>
    internal static class Expedition_Log
    {
        private const int ScoreCap = 500_000;

        private enum View { Missions, Class, Planet }

        private readonly record struct Count(int Done, int Total)
        {
            public int Left => Total - Done;
            public bool AllDone => Total > 0 && Done >= Total;
            public float Fraction => Total > 0 ? (float)Done / Total : 0f;
        }

        // ---- What you picked ----
        private static View Current = View.Missions;
        private static uint Job;
        private static uint Planet;
        private static bool CountCompleted; // Off = only gold counts
        private static string TypeFilter = string.Empty; // Empty = all of them

        // ---- What's being shown ----
        private static readonly Dictionary<(uint Job, uint Planet), Count> Counts = new();
        private static readonly Dictionary<uint, Count> PlanetCounts = new(); // Missions with two classes only count once in here
        private static Count Everything;
        private static List<MissionRow> Left = new();
        private static bool Dirty = true;
        private static long NextRefresh;

        private static float topHeight = 50f; // From the last frame, so it gets taller when stuff wraps

        private static bool Known => CosmicProgress.Current != null;
        private static Vector4 Dim => ImGui.GetStyle().Colors[(int)ImGuiCol.TextDisabled];

        public static void Draw()
        {
            using var colors = Theme_Colors.PushChildBg();

            MissionData.Refresh();
            if (MissionData.Rows.Count == 0)
            {
                ImGui.TextDisabled("Loading missions...");
                return;
            }

            if (Job == 0)
            {
                Job = CosmicHelper.ClassInfoDict.ContainsKey(MissionData.Who.Job) ? MissionData.Who.Job : 8;
                Planet = MoonRegistery.TryGetMoon(Svc.ClientState.TerritoryType, out var here) ? here.TerritoryId : MoonRegistery.All[0].TerritoryId;
            }

            Refresh();
            My_Missions.AutoHeightPanel("##ExpeditionTop", ref topHeight, DrawTop);

            // The grid only takes what it needs and the details get the rest. They go below it if there's not enough room next to it
            var scale = ImGuiHelpers.GlobalScale;
            var avail = ImGui.GetContentRegionAvail();
            var spacing = ImGui.GetStyle().ItemSpacing;
            var widths = ColumnWidths();
            // Always leaves room for the scrollbar, that way it doesn't matter if it's there or not and this can't flip back and forth
            // (+1 because the panel gets rounded down, and then it'd be just barely too small)
            var gridWidth = MathF.Ceiling(TableWidth(widths) + ImGui.GetStyle().ScrollbarSize + ImGui.GetStyle().WindowPadding.X * 2) + 1f;
            var sideBySide = avail.X - gridWidth - spacing.X >= 280f * scale;
            var gridHeight = MathF.Min(GridHeight(), MathF.Max(avail.Y * 0.6f, 160f * scale));

            DrawGrid(sideBySide ? new Vector2(gridWidth, 0) : new Vector2(0, gridHeight), widths);
            if (sideBySide)
                ImGui.SameLine();
            DrawDetails();
        }

        #region Counting

        private static bool IsDone(CosmicInfo.MissionEntry info)
            => info.CompletionStatus == CosmicHelper.Status.Gold || (CountCompleted && info.CompletionStatus == CosmicHelper.Status.Completed);

        private static void Refresh()
        {
            // You can gold something while you're looking at this, so it checks again every second
            var now = Environment.TickCount64;
            if (!Dirty && now < NextRefresh)
                return;
            Dirty = false;
            NextRefresh = now + 1000;

            Counts.Clear();
            PlanetCounts.Clear();
            Everything = default;
            foreach (var row in MissionData.Rows)
            {
                var info = row.Info;
                var planet = info.MapInfo.TerritoryId;
                if (!MoonRegistery.IsKnownCosmicTerritory(planet))
                    continue;

                var done = IsDone(info) ? 1 : 0;
                Everything = Add(Everything, done);
                PlanetCounts[planet] = Add(PlanetCounts.GetValueOrDefault(planet), done);
                foreach (var job in info.Jobs)
                    Counts[(job, planet)] = Add(Counts.GetValueOrDefault((job, planet)), done);
            }

            Left = MissionData.Rows
                .Where(x => x.Info.MapInfo.TerritoryId == Planet && x.Info.Jobs.Contains(Job) && !IsDone(x.Info))
                .Select(x => (Row: x, Window: MissionData.GetWindow(x.Info)))
                .OrderBy(x => All_Missions.WindowRank(x.Row, x.Window))
                .ThenBy(x => x.Window.Remaining ?? TimeSpan.MaxValue)
                .ThenByDescending(x => All_Missions.TypeOrder(x.Row.Info))
                .ThenBy(x => x.Row.Id)
                .Select(x => x.Row)
                .ToList();

            // You could've just finished the last one of these
            if (TypeFilter.Length > 0 && Left.All(x => MissionUi.TypeName(x.Info) != TypeFilter))
                TypeFilter = string.Empty;

            static Count Add(Count count, int done) => new(count.Done + done, count.Total + 1);
        }

        private static Count CountOf(uint job, uint planet) => Counts.GetValueOrDefault((job, planet));

        private static void Show(View view, uint job, uint planet)
        {
            Current = view;
            Job = job;
            Planet = planet;
            TypeFilter = string.Empty;
            Dirty = true;
        }

        #endregion

        #region Top

        private static void DrawTop()
        {
            var scale = ImGuiHelpers.GlobalScale;

            ImGui.AlignTextToFramePadding();
            ImGui.TextColored(MissionDetails.GoldColor, Known ? $"{Everything.Done:N0} / {Everything.Total:N0}" : $"? / {Everything.Total:N0}");
            ImGui.SameLine();
            ImGui.TextUnformatted(CountCompleted ? "missions completed" : "missions golded");

            var barSize = new Vector2(180f, 8f) * scale;
            MissionUi.NextItem(barSize.X);
            var pos = ImGui.GetCursorScreenPos() + new Vector2(0, (ImGui.GetFrameHeight() - barSize.Y) * 0.5f);
            PaintBar(pos, barSize, Known ? Everything.Fraction : 0f, true);
            ImGui.Dummy(new Vector2(barSize.X, ImGui.GetFrameHeight()));

            CountButton("Gold", false, "Only counts the ones that you have gold on");
            CountButton("Completed", true, "Counts everything that you've done at least once");

            if (CosmicProgress.IsLive)
                return;

            var text = CosmicProgress.Current is { } saved
                ? $"Not on a planet right now, this is from {TimeAgo(saved.When)}"
                : "Go to one of the planets once, so ICE can see what you've done on this character";
            MissionUi.NextItem(ImGui.CalcTextSize(text).X);
            ImGui.AlignTextToFramePadding();
            using var wrap = ImRaii.TextWrapPos(0f);
            using var color = ImRaii.PushColor(ImGuiCol.Text, MissionUi.Orange);
            ImGui.TextUnformatted(text);
        }

        private static void CountButton(string label, bool completed, string tooltip)
        {
            var on = CountCompleted == completed;
            if (MissionUi.Chip(label, ref on, tooltip) && CountCompleted != completed)
            {
                CountCompleted = completed;
                Dirty = true;
            }
        }

        private static string TimeAgo(DateTime when)
        {
            var time = DateTime.UtcNow - when;
            return time.TotalMinutes < 1 ? "just now"
                 : time.TotalHours < 1 ? $"{(int)time.TotalMinutes}m ago"
                 : time.TotalDays < 1 ? $"{(int)time.TotalHours}h ago"
                 : $"{(int)time.TotalDays}d ago";
        }

        #endregion

        #region Grid

        private static float CellHeight => ImGui.GetTextLineHeight() + 15f * ImGuiHelpers.GlobalScale;

        private static float GridHeight()
        {
            var style = ImGui.GetStyle();
            var rows = CosmicHelper.ClassInfoDict.Count + 2; // Header + all classes
            return rows * (CellHeight + style.CellPadding.Y * 2) + style.WindowPadding.Y * 2 + style.ScrollbarSize;
        }

        // Same spacing that IconRow uses
        private static float IconTextWidth(string text) => ImGui.GetTextLineHeight() * 1.25f + ImGui.CalcTextSize(text).X + 14f * ImGuiHelpers.GlobalScale;

        /// <summary>How much room every column needs, so that nothing in it gets cut off. Same order as the grid</summary>
        private static List<float> ColumnWidths()
        {
            var padding = 12f * ImGuiHelpers.GlobalScale;

            List<float> widths = [MathF.Max(CosmicHelper.ClassInfoDict.Keys.Max(x => IconTextWidth(CosmicHelper.GetJobName(x))), Text("All classes"))];
            widths.AddRange(MoonRegistery.All.Select(x => MathF.Max(IconTextWidth(x.DisplayName), Text("999 / 999"))));
            widths.Add(Text("Tool", "20 / 20"));
            widths.Add(Text("Class score", "9,999,999"));
            widths.Add(Text("Mastery", "999,999"));
            return widths;

            float Text(params string[] texts) => texts.Max(x => ImGui.CalcTextSize(x).X) + padding;
        }

        // Rounded up, since the table rounds every column down
        private static float TableWidth(List<float> widths) => widths.Sum(x => MathF.Ceiling(x) + 1f + ImGui.GetStyle().CellPadding.X * 2);

        private static void DrawGrid(Vector2 panelSize, List<float> widths)
        {
            using var panel = ImRaii.Child("##ExpeditionGridPanel", panelSize, true);
            if (!panel.Success)
                return;

            var moons = MoonRegistery.All;
            var size = ImGui.GetContentRegionAvail();
            // Only scrolls sideways once there's not enough room for the names. Otherwise the columns split up whatever is there, even with the other scrollbar
            var minWidth = TableWidth(widths);
            var tooSmall = size.X - ImGui.GetStyle().ScrollbarSize < minWidth;
            var flags = ImGuiTableFlags.ScrollY | ImGuiTableFlags.BordersInnerH | ImGuiTableFlags.SizingStretchProp;
            if (tooSmall)
                flags |= ImGuiTableFlags.ScrollX;
            // The width is in the id because it only looks at the column sizes the first time, so a different font size needs a new one
            using var table = ImRaii.Table($"##ExpeditionGrid{(tooSmall ? "Small" : "")}{(int)minWidth}", moons.Length + 4, flags, size, tooSmall ? minWidth : 0f);
            if (!table.Success)
                return;

            ImGui.TableSetupScrollFreeze(1, 1);
            ImGui.TableSetupColumn("Class", ImGuiTableColumnFlags.WidthStretch, widths[0]);
            for (var i = 0; i < moons.Length; i++)
                ImGui.TableSetupColumn(moons[i].DisplayName, ImGuiTableColumnFlags.WidthStretch, widths[i + 1]);
            ImGui.TableSetupColumn("Tool", ImGuiTableColumnFlags.WidthStretch, widths[^3]);
            ImGui.TableSetupColumn("Class score", ImGuiTableColumnFlags.WidthStretch, widths[^2]);
            ImGui.TableSetupColumn("Mastery", ImGuiTableColumnFlags.WidthStretch, widths[^1]);

            DrawGridHeader();
            foreach (var (jobId, job) in CosmicHelper.ClassInfoDict)
                DrawGridRow(jobId, job.JobIcon.GetWrapOrEmpty());
            DrawGridTotals();
        }

        private static void DrawGridHeader()
        {
            ImGui.TableNextRow(ImGuiTableRowFlags.Headers);
            HeaderText("Class");
            foreach (var moon in MoonRegistery.All)
            {
                ImGui.TableNextColumn();
                using var id = ImRaii.PushId((int)moon.TerritoryId);
                if (IconRow(PlanetIcon(moon), moon.DisplayName, Current == View.Planet && Planet == moon.TerritoryId))
                    Show(View.Planet, Job, moon.TerritoryId);
                if (ImGui.IsItemHovered())
                    ImGui.SetTooltip($"{moon.DisplayName}\nClick to see which classes are the closest to being done here");
            }
            HeaderText("Tool");
            HeaderText("Class score");
            HeaderText("Mastery");

            static void HeaderText(string text)
            {
                ImGui.TableNextColumn();
                PaintText(ImGui.GetCursorScreenPos(), text, null);
                ImGui.Dummy(new Vector2(1, CellHeight));
            }
        }

        private static void DrawGridRow(uint jobId, IDalamudTextureWrap icon)
        {
            using var id = ImRaii.PushId((int)jobId);
            var name = CosmicHelper.GetJobName(jobId);

            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            if (IconRow(icon, name, Current == View.Class && Job == jobId))
                Show(View.Class, jobId, Planet);
            if (ImGui.IsItemHovered())
                ImGui.SetTooltip($"{name}\nClick to see the tool xp and scores");

            foreach (var moon in MoonRegistery.All)
            {
                var count = CountOf(jobId, moon.TerritoryId);
                var selected = Current == View.Missions && Job == jobId && Planet == moon.TerritoryId;
                var lit = Current == View.Planet && Planet == moon.TerritoryId;
                if (Cell($"##planet{moon.TerritoryId}", Known ? $"{count.Done} / {count.Total}" : $"? / {count.Total}", Known ? count.Fraction : 0f, selected, lit))
                    Show(View.Missions, jobId, moon.TerritoryId);
                if (ImGui.IsItemHovered())
                    ImGui.SetTooltip($"{name} on {moon.DisplayName}: {LeftText(count)}\nClick to see which ones");
            }

            var info = CosmicProgress.Current?.Classes.GetValueOrDefault(jobId);
            var maxStage = MoonRegistery.HighestMaxRelicStage;
            StatCell("##tool", info == null ? "?" : $"{info.Stage_Current} / {maxStage}", (float)(info?.Stage_Current ?? 0) / maxStage, jobId);
            StatCell("##score", info == null ? "?" : $"{info.Score:N0}", (float)(info?.Score ?? 0) / ScoreCap, jobId);
            StatCell("##mastery", info == null ? "?" : $"{info.Mastery:N0}", (float)(info?.Mastery ?? 0) / ScoreCap, jobId);
        }

        private static void StatCell(string id, string text, float fraction, uint jobId)
        {
            if (Cell(id, text, fraction, false, false))
                Show(View.Class, jobId, Planet);
        }

        private static void DrawGridTotals()
        {
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            PaintText(ImGui.GetCursorScreenPos(), "All classes", Dim);
            ImGui.Dummy(new Vector2(1, CellHeight));
            foreach (var moon in MoonRegistery.All)
            {
                var count = PlanetCounts.GetValueOrDefault(moon.TerritoryId);
                Total(Known ? $"{count.Done:N0} / {count.Total:N0}" : $"? / {count.Total:N0}", Known ? count.Fraction : 0f);
                if (ImGui.IsItemHovered())
                    ImGui.SetTooltip("Missions that need two classes only count once here");
            }

            var classes = CosmicProgress.Current?.Classes.Values;
            var jobs = CosmicHelper.ClassInfoDict.Count;
            var maxStage = MoonRegistery.HighestMaxRelicStage;
            ClassTotal(x => x.Stage_Current >= maxStage);
            ClassTotal(x => x.Score >= ScoreCap);
            ClassTotal(x => x.Mastery >= ScoreCap);

            void ClassTotal(Func<CosmicHelper.ClassInfo, bool> isDone)
            {
                var done = classes?.Count(isDone) ?? 0;
                Total(classes == null ? "?" : $"{done} / {jobs}", (float)done / jobs);
            }

            // Looks the same as the ones above it, just not clickable
            static void Total(string text, float fraction)
            {
                ImGui.TableNextColumn();
                var pos = ImGui.GetCursorScreenPos();
                var size = new Vector2(MathF.Max(ImGui.GetContentRegionAvail().X, 1f), CellHeight);
                PaintCell(pos, size, text, fraction);
                ImGui.Dummy(size);
            }
        }

        /// <summary>Number with a bar under it, the entire thing is clickable</summary>
        private static bool Cell(string id, string text, float fraction, bool selected, bool lit)
        {
            ImGui.TableNextColumn();

            var pos = ImGui.GetCursorScreenPos();
            var size = new Vector2(MathF.Max(ImGui.GetContentRegionAvail().X, 1f), CellHeight);
            var clicked = ImGui.InvisibleButton(id, size);
            PaintBackground(pos, size, selected, lit, ImGui.IsItemHovered());
            PaintCell(pos, size, text, fraction);
            return clicked;
        }

        private static void PaintCell(Vector2 pos, Vector2 size, string text, float fraction)
        {
            var scale = ImGuiHelpers.GlobalScale;
            var done = fraction >= 1f;
            var padding = 6f * scale;
            var color = done ? MissionDetails.GoldColor : fraction <= 0f ? Dim : (Vector4?)null;
            var draw = ImGui.GetWindowDrawList();
            draw.AddText(pos + new Vector2(padding, 3f * scale), ImGui.GetColorU32(color ?? ImGui.GetStyle().Colors[(int)ImGuiCol.Text]), text);
            PaintBar(pos + new Vector2(padding, size.Y - 8f * scale), new Vector2(MathF.Max(size.X - padding * 2, 1f), 4f * scale), fraction, done);
        }

        private static bool IconRow(IDalamudTextureWrap icon, string text, bool selected)
        {
            var scale = ImGuiHelpers.GlobalScale;
            var pos = ImGui.GetCursorScreenPos();
            var size = new Vector2(MathF.Max(ImGui.GetContentRegionAvail().X, 1f), CellHeight);
            var clicked = ImGui.InvisibleButton("##name", size);
            PaintBackground(pos, size, selected, false, ImGui.IsItemHovered());

            var iconSize = new Vector2(ImGui.GetTextLineHeight() * 1.25f);
            var iconPos = pos + new Vector2(4f * scale, (size.Y - iconSize.Y) * 0.5f);
            var draw = ImGui.GetWindowDrawList();
            draw.AddImage(icon.Handle, iconPos, iconPos + iconSize);
            draw.PushClipRect(pos, pos + size, true);
            PaintText(pos + new Vector2(iconSize.X + 4f * scale, 0), text, null);
            draw.PopClipRect();
            return clicked;
        }

        private static void PaintText(Vector2 pos, string text, Vector4? color)
        {
            var offset = new Vector2(6f * ImGuiHelpers.GlobalScale, (CellHeight - ImGui.GetTextLineHeight()) * 0.5f);
            ImGui.GetWindowDrawList().AddText(pos + offset, ImGui.GetColorU32(color ?? ImGui.GetStyle().Colors[(int)ImGuiCol.Text]), text);
        }

        private static void PaintBackground(Vector2 pos, Vector2 size, bool selected, bool lit, bool hovered)
        {
            if (!selected && !lit && !hovered)
                return;

            var draw = ImGui.GetWindowDrawList();
            var rounding = ImGui.GetStyle().FrameRounding;
            draw.AddRectFilled(pos, pos + size, ImGui.GetColorU32(Theme_Colors.Accent with { W = selected ? 0.35f : hovered ? 0.25f : 0.15f }), rounding);
            if (selected)
                draw.AddRect(pos, pos + size, ImGui.GetColorU32(Theme_Colors.Accent), rounding);
        }

        private static void PaintBar(Vector2 pos, Vector2 size, float fraction, bool gold)
        {
            var draw = ImGui.GetWindowDrawList();
            var rounding = size.Y * 0.5f;
            draw.AddRectFilled(pos, pos + size, ImGui.GetColorU32(new Vector4(1f, 1f, 1f, 0.12f)), rounding);
            if (fraction <= 0f)
                return;

            // Always at least a bit of it, so you can tell that it's not nothing
            var width = MathF.Max(size.X * MathF.Min(fraction, 1f), size.Y);
            draw.AddRectFilled(pos, pos + size with { X = width }, ImGui.GetColorU32(gold ? MissionDetails.GoldColor : Theme_Colors.Accent), rounding);
        }

        private static IDalamudTextureWrap PlanetIcon(CosmicMoonDefinition moon)
            => Svc.Texture.GetFromManifestResource(Assembly.GetExecutingAssembly(), moon.IconResource).GetWrapOrEmpty();

        private static string LeftText(Count count)
            => !Known ? "don't know yet" : count.Total == 0 ? "nothing here" : count.AllDone ? "all done" : $"{count.Left:N0} left";

        #endregion

        #region Details

        private static void DrawDetails()
        {
            using var panel = ImRaii.Child("##ExpeditionDetails", Vector2.Zero, true);
            if (!panel.Success)
                return;

            using var id = ImRaii.PushId($"{Current}{Job}{Planet}");
            switch (Current)
            {
                case View.Class:
                    DrawClass();
                    break;
                case View.Planet:
                    DrawPlanet();
                    break;
                default:
                    DrawMissions();
                    break;
            }
        }

        private static void DrawMissions()
        {
            Theme_Colors.HeaderText($"{CosmicHelper.GetJobName(Job)} on {MoonRegistery.GetDisplayName(Planet)}");

            var count = CountOf(Job, Planet);
            if (!Known)
            {
                ImGui.TextWrapped("ICE hasn't seen this character on a planet yet, so it doesn't know what you've done.");
                return;
            }

            var notGold = Left.Count(x => x.Info.CompletionStatus == CosmicHelper.Status.Completed);
            var summary = $"{count.Done} of {count.Total} {(CountCompleted ? "completed" : "golded")}, {LeftText(count)}";
            if (notGold > 0)
                summary += $" ({notGold} done, but not gold yet)";
            using (ImRaii.TextWrapPos(0f))
                ImGui.TextDisabled(summary);

            if (Left.Count == 0)
            {
                ImGui.Spacing();
                ImGui.TextColored(MissionDetails.GoldColor, "Nothing left here");
                return;
            }

            // First, so the buttons already go by the type that you just clicked on
            var shown = TypeFilter.Length == 0 ? Left : Left.Where(x => MissionUi.TypeName(x.Info) == TypeFilter).ToList();
            DrawMissionButtons(shown);
            DrawTypes();
            ImGui.Separator();
            DrawMissionList(shown);
        }

        private static void DrawMissionButtons(List<MissionRow> shown)
        {
            var canAdd = shown.Count(x => MissionData.CanAdd(x.Id));
            using (ImRaii.Disabled(canAdd == 0))
            {
                if (ImGui.Button($"{(canAdd == 0 ? "All added" : $"Add all {canAdd} to My Missions")}###AddLeft"))
                    MissionData.AddAll(shown.Select(x => x.Id));
            }
            if (canAdd > 0 && ImGui.IsItemHovered())
                ImGui.SetTooltip("Adds everything in this list.\nIf one is part of a sequence, the ones before it get added too");

            if (MissionData.UndoCount is > 0 and var undo)
            {
                MissionUi.NextItem(MissionUi.IconSize.X);
                if (MissionUi.IconButton(FontAwesomeIcon.Undo, "Undo add all", $"Takes the {undo:N0} missions from the last time back out. Leaves everything else alone"))
                    MissionData.UndoAddAll();
            }

            MissionUi.NextItem(MissionUi.ButtonWidth("Open in All Missions"));
            if (ImGui.Button("Open in All Missions"))
            {
                All_Missions.ShowLeft(Job, Planet, CountCompleted);
                P.mainWindow.OpenTab(WindowSelection.AllMissions);
            }
        }

        private static void DrawTypes()
        {
            var types = Left
                .GroupBy(x => MissionUi.TypeName(x.Info))
                .OrderByDescending(x => x.Max(row => All_Missions.TypeOrder(row.Info)))
                .ToList();
            if (types.Count < 2)
                return;

            var all = TypeFilter.Length == 0;
            // The first one always starts on its own line
            if (IceGui.ToggleChip($"All ({Left.Count})", ref all, null))
                TypeFilter = string.Empty;
            foreach (var type in types)
            {
                var on = TypeFilter == type.Key;
                if (MissionUi.Chip($"{type.Key} ({type.Count()})", ref on))
                    TypeFilter = on ? type.Key : string.Empty;
            }
        }

        private static void DrawMissionList(List<MissionRow> shown)
        {
            // If there's barely any room then the entire panel scrolls instead
            var listHeight = MathF.Max(ImGui.GetContentRegionAvail().Y, 150f * ImGuiHelpers.GlobalScale);
            using var list = ImRaii.Child("##ExpeditionLeft", new Vector2(0, listHeight));
            if (!list.Success)
                return;

            var height = ImGui.GetFrameHeight();
            foreach (var row in shown)
            {
                if (!MissionUi.DrawRow(row, GetValue(row), false, height))
                    continue;

                All_Missions.ShowMission(row.Id);
                P.mainWindow.OpenTab(WindowSelection.AllMissions);
            }
        }

        private static RowValue GetValue(MissionRow row)
        {
            if (row.Info.IsCritical && MissionData.IsOnBoard(row.Id))
                return new("Up", MissionUi.Green);

            var window = MissionUi.WindowValue(row.Info);
            return window.Text.Length == 0 && row.Info.CompletionStatus == CosmicHelper.Status.Completed ? new("Not gold yet") : window;
        }

        private static void DrawClass()
        {
            Theme_Colors.HeaderText(CosmicHelper.GetJobName(Job));

            var progress = CosmicProgress.Current?.Classes.GetValueOrDefault(Job);
            if (progress == null)
            {
                ImGui.TextWrapped("ICE hasn't seen this character on a planet yet, so it doesn't know the tool xp or scores.");
            }
            else
            {
                MissionUi.Section("Tool");
                DrawTool(progress);
                MissionUi.Section("Scores");
                BarRow("Class score", progress.Score, ScoreCap, ScoreCap);
                BarRow("Mastery", progress.Mastery, ScoreCap, ScoreCap);
            }

            MissionUi.Section("Missions left");
            foreach (var moon in MoonRegistery.All)
            {
                if (LeftRow(PlanetIcon(moon), moon.DisplayName, CountOf(Job, moon.TerritoryId)))
                    Show(View.Missions, Job, moon.TerritoryId);
            }
        }

        private static void DrawTool(CosmicHelper.ClassInfo progress)
        {
            var maxStage = MoonRegistery.HighestMaxRelicStage;
            using (ImRaii.TextWrapPos(0f))
            {
                ImGui.TextUnformatted($"Level {progress.Stage_Current} / {maxStage}");
                if (progress.Stage_Current >= maxStage)
                    ImGui.TextColored(MissionDetails.GoldColor, "All done");
                // The game only goes up to what the planet you're on allows
                else if (progress.Stage_Next <= progress.Stage_Current)
                    ImGui.TextDisabled("This is as high as it goes on the planet you were on, you need a later one to keep going");
                else if (progress.CurrentExp.Count > 0)
                    ImGui.TextDisabled($"What you need for level {progress.Stage_Next}:");
            }

            foreach (var (tier, exp) in progress.CurrentExp.OrderBy(x => x.Key))
                BarRow($"Tool XP {exp.Name}", exp.Current, exp.Needed, exp.Max);
        }

        /// <summary>Name on the left, number on the right, and the bar below them</summary>
        private static void BarRow(string label, int current, int needed, int max)
        {
            var text = needed > 0 ? $"{current:N0} / {needed:N0}" : $"{current:N0} / {max:N0}";
            ImGui.TextUnformatted(label);
            ImGui.SameLine(MathF.Max(0, ImGui.GetContentRegionMax().X - ImGui.CalcTextSize(text).X));
            if (current >= max && max > 0)
                ImGui.TextColored(MissionDetails.GoldColor, text);
            else
                ImGui.TextUnformatted(text);

            ImGui_Ice.Draw_XPBar(current, needed, max, size: new Vector2(ImGui.GetContentRegionAvail().X, 8f * ImGuiHelpers.GlobalScale));
            if (max > needed && ImGui.IsItemHovered())
                ImGui.SetTooltip($"You can hold up to {max:N0}");
        }

        private static void DrawPlanet()
        {
            Theme_Colors.HeaderText(MoonRegistery.GetDisplayName(Planet));
            ImGui.TextDisabled(LeftText(PlanetCounts.GetValueOrDefault(Planet)));
            ImGui.Separator();

            // The ones that are already done go to the bottom
            var jobs = CosmicHelper.ClassInfoDict
                .Select(x => (Id: x.Key, Icon: x.Value.JobIcon, Count: CountOf(x.Key, Planet)))
                .OrderBy(x => x.Count.Left == 0)
                .ThenBy(x => x.Count.Left)
                .ToList();
            foreach (var job in jobs)
            {
                if (LeftRow(job.Icon.GetWrapOrEmpty(), CosmicHelper.GetJobName(job.Id), job.Count))
                    Show(View.Missions, job.Id, Planet);
            }
        }

        private static bool LeftRow(IDalamudTextureWrap icon, string name, Count count)
        {
            using var id = ImRaii.PushId(name);
            var pos = ImGui.GetCursorScreenPos();
            var width = ImGui.GetContentRegionAvail().X;
            var clicked = IconRow(icon, name, false);

            var text = LeftText(count);
            var color = Known && count.AllDone ? MissionDetails.GoldColor : Dim;
            PaintText(pos + new Vector2(width - ImGui.CalcTextSize(text).X - 12f * ImGuiHelpers.GlobalScale, 0), text, color);
            return clicked;
        }

        #endregion
    }
}
