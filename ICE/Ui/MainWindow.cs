using ChillCore.Gui.Windows;
using Dalamud.Interface;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using ICE.Ui.MainUi;
using ICE.Ui.MainUi.HelpFolder;
using ICE.Ui.MainUi.MissionPages;
using ICE.Ui.MainUi.ModeSelect_Modes;
using ICE.Ui.MainUi.Settings;
using ICE.Ui.MainUi.Settings.Settings_Misc;
using ICE.Ui.MainUi.Settings.Settings_Table;
using ICE.Utilities.Cosmic_Helper;

namespace ICE.Ui
{
    // The sidebar, theme, and animations all come from ChillCore. This is just the tabs + the icon on top of the sidebar
    internal class MainWindow : IceTabWindow<WindowSelection>
    {
        // Mission Setup doesn't exist anymore and the agenda is a part of My Missions now, so if you had one of those open last then you get My Missions
        protected override WindowSelection SelectedTab
        {
            get => C.SelectedTab is WindowSelection.MissionSetup or WindowSelection.CosmicAgenda ? WindowSelection.MyMissions
                : Spending.OldPage(C.SelectedTab) != null ? WindowSelection.Spending
                : C.SelectedTab;
            set
            {
                if (value == WindowSelection.CosmicAgenda)
                    My_Missions.ShowGoals();
                if (Spending.OldPage(value) is { } tab)
                    C.SpendingTab = tab;
                C.SelectedTab = value == WindowSelection.CosmicAgenda ? WindowSelection.MyMissions
                    : Spending.OldPage(value) != null ? WindowSelection.Spending
                    : value;
            }
        }

        public MainWindow() :
#if DEBUG
        base($"Ice's Cosmic Exploration {P.GetType().Assembly.GetName().Version} [Debug Build] ###ICEMainWindow2")
#else
        base($"Ice's Cosmic Exploration {P.GetType().Assembly.GetName().Version} ###ICEMainWindow2")
#endif
        {
            Flags = ImGuiWindowFlags.NoScrollbar;
            SizeConstraints = new()
            {
                MinimumSize = new Vector2(500, 500),
                MaximumSize = new Vector2(4000, 4000),
            };
            AddTitleBarLink(FontAwesomeIcon.Heart, "♥ Ko-fi (Buy me an ice coffee)", "https://ko-fi.com/ice643269");

            P.windowSystem.AddWindow(this);

            AllowPinning = true;
            AllowClickthrough = true;

            // The agenda (or the shop/gamble/dronebit/mount token one) was still its own page the last time
            if (C.SelectedTab == WindowSelection.CosmicAgenda || Spending.OldPage(C.SelectedTab) != null)
                SelectedTab = C.SelectedTab;

            // Missions
            AddTab(WindowSelection.MyMissions, FontAwesomeIcon.Tasks, "My Missions", Page(My_Missions.Draw, false));
            AddTab(WindowSelection.AllMissions, FontAwesomeIcon.Search, "All Missions", Page(All_Missions.Draw, false));
            AddTab(WindowSelection.ExpeditionLogs, FontAwesomeIcon.Trophy, "Expedition Log", Page(Expedition_Log.Draw, false));

            // Hub Activities
            AddTab(WindowSelection.Spending, FontAwesomeIcon.Coins, "Spending", Page(Spending.Draw, false));

            // How it runs
            AddTab(WindowSelection.StopWhen, FontAwesomeIcon.Stop, "Stop When...", Page(StopWhen.Draw));
            AddTab(WindowSelection.GatheringProfiles, FontAwesomeIcon.Leaf, "Gathering Profile", Page(GatherSettings.Draw));
            AddTab(WindowSelection.MissionPriority, FontAwesomeIcon.SortAmountUp, "Mission Priority", Page(Priority_Settings.Draw));
            AddTab(WindowSelection.TravelSettings, FontAwesomeIcon.Route, "Travel & Pathfinding", Page(TravelSettings.Draw));
            AddTab(WindowSelection.CharacterSettings, FontAwesomeIcon.PersonBurst, "Character Settings", Page(Character_Settings.Draw));

            // Help
            AddTab(WindowSelection.Plugin_Install, FontAwesomeIcon.Wrench, "Plugin Requirements", Page(helpSelect_Required.Draw));
            AddTab(WindowSelection.Plugin_Logs, FontAwesomeIcon.Clipboard, "Plugin Logs", helpSelect_Logs.Draw_Helper);

            SetFooterTab(WindowSelection.MiscSettings, new()
            {
                Icon = FontAwesomeIcon.Cog,
                Label = "Settings",
                Draw = WithRunStatus(SettingsUi.Draw, false),
            });
        }

        public void Dispose()
        {
            P.windowSystem.RemoveWindow(this);
        }

        private void AddTab(WindowSelection id, FontAwesomeIcon icon, string label, Action draw)
            => Tabs[id] = new() { Icon = icon, Label = label, Draw = WithRunStatus(draw, id == WindowSelection.MyMissions) };

        // The sidebar only puts the very first thing next to it, so without the group the page ends up below the entire sidebar
        private static Action WithRunStatus(Action draw, bool onMyMissions) => () =>
        {
            using var group = ImRaii.Group();
            DrawRunStatus(onMyMissions);
            draw();
        };

        // Only gets cut down again if the text or the size changes
        private static (string Text, float Width, string Shown) trimmedWhy = (string.Empty, 0f, string.Empty);

        /// <summary>One line on top of every tab: what it's doing, when the next weather/timed one is, and why. All of it is in the tooltip in case it doesn't fit</summary>
        private static void DrawRunStatus(bool onMyMissions)
        {
            var status = RunStatus.Current;
            var idle = SchedulerMain.State == IceState.Idle;
            var dim = ImGui.GetStyle().Colors[(int)ImGuiCol.TextDisabled];
            var color = idle ? (status.Why == string.Empty ? dim : MissionUi.Orange)
                : SchedulerMain.State == IceState.Waiting ? MissionUi.Orange : MissionUi.Green;

            var next = string.Empty;
            if (status.Next is { } upcoming)
            {
                var left = upcoming.At - DateTime.UtcNow;
                next = $"Next weather/timed one: \"{upcoming.Name}\" on {upcoming.Planet} {(left > TimeSpan.Zero ? $"in {MissionUi.FormatTime(left)}" : "any moment now")}";
            }

            // Up next already says why on My Missions, so no need to have it twice
            var why = onMyMissions && status.MissionId != 0 && MissionPlan.Next.MissionId == status.MissionId ? string.Empty : status.Why;

            using (ImRaii.Group())
            {
                var right = ImGui.GetCursorScreenPos().X + ImGui.GetContentRegionAvail().X;
                Part(status.Text, color, right, true);
                Part(next, null, right, false);
                Part(why, dim, right, false);
            }

            if (!ImGui.IsItemHovered() || (status.Why == string.Empty && next == string.Empty))
                return;

            using var tip = ImRaii.Tooltip();
            using var wrap = ImRaii.TextWrapPos(400f * ImGuiHelpers.GlobalScale);
            ImGui.TextUnformatted(string.Join("\n", new[] { status.Text, next, status.Why }.Where(x => x != string.Empty)));
        }

        private static void Part(string text, Vector4? color, float right, bool first)
        {
            if (text == string.Empty)
                return;

            // No point in only having a letter or two of it
            var gap = 12f * ImGuiHelpers.GlobalScale;
            var room = right - (first ? ImGui.GetCursorScreenPos().X : ImGui.GetItemRectMax().X + gap);
            if (!first && room < 60f * ImGuiHelpers.GlobalScale)
                return;
            if (!first)
                ImGui.SameLine(0, gap);

            if (ImGui.CalcTextSize(text).X > room)
                text = Trim(text, room);
            using var push = ImRaii.PushColor(ImGuiCol.Text, color ?? Vector4.One, color != null);
            ImGui.TextUnformatted(text);
        }

        private static string Trim(string text, float room)
        {
            if (trimmedWhy.Text == text && trimmedWhy.Width == room)
                return trimmedWhy.Shown;

            var length = text.Length;
            while (length > 0 && ImGui.CalcTextSize($"{text[..length].TrimEnd()}...").X > room)
                length--;
            trimmedWhy = (text, room, length > 0 ? $"{text[..length].TrimEnd()}..." : string.Empty);
            return trimmedWhy.Shown;
        }

        // Gives the page its own spot to scroll in. Border is off for the ones that already have their own boxes in them
        // Don't rename the child, the saved column order/widths of the mission tables are tied to it
        private static Action Page(Action draw, bool border = true) => () =>
        {
            using var page = ImRaii.Child("mainBody_WindowV3", ImGui.GetContentRegionAvail(), border);
            if (page.Success)
                draw();
        };

        public override void Draw()
        {
            // These need to keep up while the window is open, no matter which tab you're on
            MissionAutoSelect.AutoSelectMoon(C.AutoSelectMoon);
            MissionAutoSelect.AutoSelectClass(C.AutoPickCurrentJob);
            UpdateSelectedJob();

            base.Draw();
        }

        private static void UpdateSelectedJob()
        {
            var currentJob = (uint)Player.Job;
            if (C.SelectedJob == currentJob || !CosmicHelper.ClassInfoDict.ContainsKey(currentJob))
                return;

            C.SelectedJob = currentJob;
            C.SaveDebounced();
        }

        protected override void DrawSidebarHeader(bool compact)
        {
            DrawPluginIcon("ICE.Resources.Icon.png", 0.35f, compact);
            if (ImGui.IsItemHovered())
            {
                if (Window_ExternalDetails.jokeId == -1)
                    Window_ExternalDetails.jokeId = Random.Shared.Next(0, Window_ExternalDetails.JokeList.Count);
                ImGui.SetTooltip(Window_ExternalDetails.JokeList[Window_ExternalDetails.jokeId]);
            }
            else
            {
                Window_ExternalDetails.jokeId = -1;
            }
            SidebarSeparator();
        }

        /// <param name="withAgenda">False on My Missions, since the Goals tab is what does that there</param>
        public static void ModeSelection(bool withAgenda = true)
        {
            bool standard = C.SelectedMode == ModeSelect.Standard;
            bool relicMode = C.SelectedMode == ModeSelect.RelicMode;
            bool xpLeveling = C.SelectedMode == ModeSelect.LevelMode;
            bool agendaMode = C.SelectedMode == ModeSelect.AgendaMode;

            ImGui.Text("Select Mode");
            ImGui.Separator();

            if (ImGui.RadioButton("Standard", standard))
            {
                C.SelectedMode = ModeSelect.Standard;
                C.Save();
            }
            IceGui.HelpMarker(HelpInfoText(ModeSelect.Standard));
            if (ImGui.RadioButton("Relic Grind", relicMode))
            {
                C.SelectedMode = ModeSelect.RelicMode;
                C.Save();
            }
            IceGui.HelpMarker(HelpInfoText(ModeSelect.RelicMode));

            if (ImGui.RadioButton("Leveling Grind", xpLeveling))
            {
                C.SelectedMode = ModeSelect.LevelMode;
                C.Save();
            }
            IceGui.HelpMarker(HelpInfoText(ModeSelect.LevelMode));
            if (!withAgenda)
                return;

            if (ImGui.RadioButton("Agenda Mode", agendaMode))
            {
                C.SelectedMode = ModeSelect.AgendaMode;
                C.Save();
            }
            IceGui.HelpMarker(HelpInfoText(ModeSelect.AgendaMode));
        }
        public static string HelpInfoText(ModeSelect mode)
        {
            return mode switch
            {
                ModeSelect.Standard =>
                    "Standard Mode \n" +
                    "-> Used to select which missions you want to grind. It'll priortize in the following order by default:\n" +
                    "-> Critical -> Provisional [Sequence/Timed/Weather] -> Standard [A->D] -> Mastery (if applicable)\n" +
                    "-> Select which missions you want to do, and go at it. That's for all of your classes, and on the other planets too if you have MappingTheRealm\n" +
                    "-> If you would like to change the priority, set it in Settings -> Mission Priority",
                ModeSelect.LevelMode =>
                    "Leveling Grind\n" +
                    "-> Will automatically select which mission is the best for leveling your current class based on what level bracket you're in\n" +
                    "-> These are hand picked by me, and determined by the time it takes to complete it\n" +
                    "-> For crafters it's whatever missions take the least amount of progress" +
                    "-> For gathering, it's whatever is the least pain to do w/ the minimum amount of skills\n" +
                    "**These will automatically set settings for using these modes temporarily**",
                ModeSelect.RelicMode =>
                    "Relic Grind\n" +
                    "-> Automatically select which missions that are best to finish up your relic\n" +
                    "-> These are weighed based on what is needed to complete the tool to the next step\n" +
                    "-> If you want to only do certain missions, enable the option and select which ones you want to do",
                ModeSelect.AgendaMode =>
                    "Agenda Mode (the Goals tab on My Missions)\n" +
                    "-> Give it a list of goals (tool levels, class levels, score, credits...), and it goes for the highest one that isn't done yet\n" +
                    "-> If a few missions are about as good for that one, it takes the one that also helps the goals below it\n" +
                    "-> Every goal can either let ICE pick the missions, or only use the ones that you've added\n" +
                    "-> Once a class is done with its goal, it doesn't get picked for that one anymore\n" +
                    "-> It stops once every goal is done (or can't be done), so the Stop When settings don't count for this\n" +
                    "Note. I'm not responsible if you leave this on and get banned for it. I'm not one for leaving things at their pc, but people are watching always. Keep this in mind",
                _ => "???? For some reason we're missing this. Please Report this to I"
            };
        }
    }
}
