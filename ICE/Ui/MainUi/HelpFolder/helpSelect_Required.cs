using ChillCore.Gui.Panels;
using Dalamud.Interface;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using ICE.IPC;
using ICE.Ui.MainUi.MissionPages;
using System.Collections.Generic;

namespace ICE.Ui.MainUi.HelpFolder
{
    /// <summary>All the plugins that ICE works with: which ones you have, installing them, and picking which one does the crafting/fishing. This is the top part of the Welcome page</summary>
    internal class helpSelect_Required
    {
        private const string PunishRepo = "https://love.puni.sh/ment.json";
        private const string LimianaRepo = "https://raw.githubusercontent.com/NightmareXIV/MyDalamudPlugins/main/pluginmaster.json";

        private static readonly PluginDependency Artisan = new("Artisan", "Artisan", PunishRepo, "Crafting");
        // Only shows up for the people that have it already, so there's nothing to install it from
        private static readonly PluginDependency CraftPivot = new(CraftPivotIPC.Name, "CraftPivot", "", "Crafting",
            Probe: () => From(P.CraftPivot.Installed, P.CraftPivot.Enabled, () => P.CraftPivot.Available));
        private static readonly PluginDependency AutoHook = new(AutoHookIPC.Name, AutoHookIPC.Name, PunishRepo, "Fishing");
        private static readonly PluginDependency WahTools = new(WahToolsIPC.Name, WahToolsIPC.Name, WahToolsIPC.Repo, "Fishing",
            Probe: () => From(P.WahTools.Installed, P.WahTools.Enabled, () => P.WahTools.Ready));
        private static readonly PluginDependency MappingTheRealm = new(MappingTheRealmIPC.Name, MappingTheRealmIPC.Name, MappingTheRealmIPC.Repo, "Moving around",
            Probe: () => From(PluginList.Installed(MappingTheRealmIPC.Name), PluginList.Enabled(MappingTheRealmIPC.Name), () => P.MappingTheRealm.IsAvailable));
        private static readonly PluginDependency Stylist = new("Stylist", "Stylist", LimianaRepo, "Gear", Optional: true);

        private static DependencyState From(bool installed, bool enabled, Func<bool> works)
            => !installed ? DependencyState.NotInstalled
                : !enabled ? DependencyState.Disabled
                : works() ? DependencyState.Ready : DependencyState.NeedsUpdate;

        #region What's ready

        private static readonly Dictionary<string, DependencyState> states = [];
        private static long nextCheck;

        // The main window asks for this every frame, and some of these have to ask the other plugin
        private static DependencyState State(PluginDependency plugin)
        {
            if (Environment.TickCount64 >= nextCheck)
            {
                nextCheck = Environment.TickCount64 + 1000;
                states.Clear();
            }

            if (!states.TryGetValue(plugin.InternalName, out var state))
                states[plugin.InternalName] = state = plugin.GetState();
            return state;
        }

        private static PluginDependency Crafter => CraftHandler.UsingCraftPivot ? CraftPivot : Artisan;
        private static PluginDependency Fisher => FishingHandler.UsingWahTools ? WahTools : AutoHook;

        // vnavmesh isn't on the page, but it's still the backup. So someone that only has that one isn't missing anything
        private static bool CanMove => State(MappingTheRealm) == DependencyState.Ready || PluginList.Enabled(NavmeshIPC.Name);

        /// <summary>The things that ICE can't do yet because of a plugin, empty if it's all good</summary>
        public static string NotReady
        {
            get
            {
                List<string> missing = [];
                if (State(Crafter) != DependencyState.Ready)
                    missing.Add("crafting");
                if (State(Fisher) != DependencyState.Ready)
                    missing.Add("fishing");
                if (!CanMove)
                    missing.Add("moving around");
                return string.Join(", ", missing);
            }
        }

        #endregion

        public static void Draw()
        {
            using var table = ImRaii.Table("##WelcomePlugins", 2, ImGuiTableFlags.BordersInnerH | ImGuiTableFlags.PadOuterX);
            if (!table)
                return;

            ImGui.TableSetupColumn("For", ImGuiTableColumnFlags.WidthStretch, 1f);
            ImGui.TableSetupColumn("Plugins", ImGuiTableColumnFlags.WidthStretch, 3f);

            Row(FontAwesomeIcon.Hammer, "Crafting", "For crafter missions");
            if (P.CraftPivot.Installed)
                Tiles(Tile(Artisan, CraftingPlugin.Artisan), Tile(CraftPivot, CraftingPlugin.CraftPivot));
            else
                Tiles(new Option(Artisan));
            Note(Crafter, "You need this for crafter missions",
                CraftHandler.UsingCraftPivot ? "The skill limits and solvers are only for Artisan, so those settings are hidden" : "");

            Row(FontAwesomeIcon.Fish, "Fishing", "For fisher missions");
            Tiles(Tile(AutoHook, FishingPlugin.AutoHook), Tile(WahTools, FishingPlugin.WahTools));
            Note(Fisher, State(AutoHook) == DependencyState.NotInstalled && State(WahTools) == DependencyState.NotInstalled
                    ? "You need one of these for fisher missions"
                    : $"You're using {Fisher.Name} for fisher missions, so you need that one",
                FishingHandler.UsingWahTools ? "Knows all of the missions already. It turns AutoHook off while it's fishing, and back on after"
                    : "Uses the fishing preset that's set on each mission");

            Row(FontAwesomeIcon.Route, "Moving around", "For miner, botanist and fisher missions, and the hub activities");
            Tiles(new Option(MappingTheRealm));
            Note(MappingTheRealm, "This is what gets you to the missions, and to the other planets", "", !CanMove);

            Row(FontAwesomeIcon.Tshirt, "Gear while leveling", "Optional");
            Tiles(new Option(Stylist));
            Note(Stylist, "Puts on better gear from your armory/inventory while you're running Leveling Grind", "", false);
        }

        private static void Row(FontAwesomeIcon icon, string name, string usedFor)
        {
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            ImGui.Dummy(new Vector2(0, 2) * ImGuiHelpers.GlobalScale);
            IceGui.Icon(icon, name);
            using (ImRaii.PushColor(ImGuiCol.Text, ImGui.GetColorU32(ImGuiCol.TextDisabled)))
                ImGui.TextWrapped(usedFor);

            ImGui.TableNextColumn();
            ImGui.Dummy(new Vector2(0, 2) * ImGuiHelpers.GlobalScale);
        }

        #region Tiles

        /// <param name="Pick">Null if there's nothing to pick between</param>
        private sealed record Option(PluginDependency Plugin, bool Picked = false, Action? Pick = null);

        private static Option Tile(PluginDependency plugin, CraftingPlugin id) => new(plugin, CraftHandler.InUse == id, () => C.CraftingPlugin = id);
        private static Option Tile(PluginDependency plugin, FishingPlugin id) => new(plugin, FishingHandler.InUse == id, () => C.FishingPlugin = id);

        private static void Tiles(params Option[] options)
        {
            var gap = ImGui.GetStyle().ItemSpacing.X;
            var room = ImGui.GetContentRegionAvail().X;
            var width = (room - gap * (options.Length - 1)) / options.Length;
            // On top of each other if there's no room for the name + the button
            var stacked = width < 200f * ImGuiHelpers.GlobalScale;

            for (var i = 0; i < options.Length; i++)
            {
                if (i > 0 && !stacked)
                    ImGui.SameLine(0, gap);
                DrawTile(options[i], stacked ? room : width);
            }
        }

        private static void DrawTile(Option option, float width)
        {
            var state = State(option.Plugin);
            var installed = state != DependencyState.NotInstalled;
            var running = SchedulerMain.State != IceState.Idle;
            var picked = option.Picked && installed;
            var style = ImGui.GetStyle();
            var height = ImGui.GetTextLineHeight() * 2 + style.ItemSpacing.Y + style.WindowPadding.Y * 2;

            using var color = ImRaii.PushColor(ImGuiCol.Border, Theme_Colors.Accent, picked)
                .Push(ImGuiCol.ChildBg, ImGui.GetColorU32(ImGuiCol.Header), picked);
            using var tile = ImRaii.Child($"##{option.Plugin.InternalName}", new Vector2(width, height), true, ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse);
            if (!tile.Success)
                return;

            var top = ImGui.GetCursorPosY();
            var middle = top + (ImGui.GetContentRegionAvail().Y - ImGui.GetFrameHeight()) / 2f;

            if (option.Pick != null)
            {
                ImGui.SetCursorPosY(middle);
                // The other one would still be busy if you swap in the middle of a mission
                using (ImRaii.Disabled(!installed || running))
                {
                    if (ImGui.RadioButton("##Pick", picked))
                        PickIt();
                }
                ImGui.SameLine();
                ImGui.SetCursorPosY(top);
            }

            using (ImRaii.Group())
            {
                ImGui.TextUnformatted(option.Plugin.Name);
                var (text, textColor) = state switch
                {
                    DependencyState.Ready => ("Installed", MissionUi.Green),
                    DependencyState.Disabled => ("Installed, but turned off", MissionUi.Orange),
                    DependencyState.NeedsUpdate => ("Needs an update", MissionUi.Orange),
                    _ => ("Not installed", style.Colors[(int)ImGuiCol.TextDisabled]),
                };
                ImGui.TextColored(textColor, text);
            }

            if (!installed)
            {
                InstallButton(option.Plugin, middle);
                return;
            }

            if (option.Pick == null || !ImGui.IsWindowHovered(ImGuiHoveredFlags.AllowWhenBlockedByActiveItem))
                return;
            if (running)
                ImGui.SetTooltip("Stop ICE first to swap this");
            else if (!picked && ImGui.IsMouseClicked(ImGuiMouseButton.Left)) // Anywhere on the tile is fine, not only the small circle
                PickIt();

            void PickIt()
            {
                option.Pick();
                C.Save();
            }
        }

        private static void InstallButton(PluginDependency plugin, float y)
        {
            var installing = PluginInstaller.IsInstalling(plugin);
            var label = installing ? "Installing..." : "Install";

            ImGui.SameLine(ImGui.GetWindowContentRegionMax().X - MissionUi.ButtonWidth(label));
            ImGui.SetCursorPosY(y);
            using (ImRaii.Disabled(installing))
            {
                if (ImGui.Button($"{label}##Install"))
                    PluginInstaller.Install(plugin);
            }

            if (PluginInstaller.GetError(plugin) is { } error && ImGui.IsWindowHovered(ImGuiHoveredFlags.ChildWindows))
                ImGui.SetTooltip($"Install failed: {error}");
        }

        /// <param name="missing">For when it's not installed</param>
        /// <param name="ready">For when it's good to go</param>
        /// <param name="needed">If it being missing is a problem</param>
        private static void Note(PluginDependency plugin, string missing, string ready, bool needed = true)
        {
            var state = State(plugin);
            var text = PluginInstaller.GetError(plugin) is { } error && state == DependencyState.NotInstalled ? $"Installing {plugin.Name} failed: {error}"
                : state switch
                {
                    DependencyState.Ready => ready,
                    DependencyState.NotInstalled => missing,
                    DependencyState.Disabled => $"Turn {plugin.Name} on in /xlplugins to use it",
                    _ => $"Your version of {plugin.Name} doesn't work with ICE, update it in /xlplugins",
                };

            if (text != "")
            {
                using var color = ImRaii.PushColor(ImGuiCol.Text, needed && state != DependencyState.Ready ? MissionUi.Orange : ImGui.GetStyle().Colors[(int)ImGuiCol.TextDisabled]);
                ImGui.TextWrapped(text);
            }
            ImGui.Dummy(new Vector2(0, 2) * ImGuiHelpers.GlobalScale);
        }

        #endregion
    }
}
