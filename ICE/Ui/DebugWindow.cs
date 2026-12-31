using Dalamud.Interface;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using ICE.Ui.Debug_Tabs.Debug_CS;
using ICE.Ui.Debug_Tabs.Debug_Hud;
using ICE.Ui.Debug_Tabs.Debug_Tables;
using ICE.Ui.Debug_Tabs.Debug_Ui;
using ICE.Ui.DebugWindowTabs;
using ICE.Ui.MainUi.HelpFolder;
using ICE.Ui.MainUi.MissionPages;
using ICE.Ui.MainUi.Settings.Settings_Table;
using System.Collections.Generic;

namespace ICE.Ui;

/// <summary>
/// Pages are on the left, and most of them have a few tabs on top. <br></br>
/// To add something new: put a new DebugTab in <see cref="Sections"/>. The words at the end are only for the search, so put anything in there that you'd look for
/// </summary>
internal class DebugWindow : ThemedWindow
{
    /// <param name="Words">What else the search finds it by (buttons that are on it, what it used to be called...)</param>
    /// <param name="IsOpen">Only for the ones that need a game window. Puts a dot on it</param>
    /// <param name="Fills">For the ones that take up all of the space and scroll on their own. Without it they fight with the tab's scrollbars, and those end up flashing</param>
    private sealed record DebugTab(string Name, Action Draw, string Words = "", Func<bool>? IsOpen = null, bool Fills = false);
    private sealed record DebugPage(string Name, FontAwesomeIcon Icon, params DebugTab[] Tabs);
    private sealed record DebugSection(string Name, params DebugPage[] Pages);

    public const string GatherRoutes = "Gathering Routes";
    private const string GameWindows = "Game Windows";
    private const string MainHud = "Main Hud";

    private static readonly DebugSection[] Sections =
    [
        new("Right now",
            new("Status", FontAwesomeIcon.Heartbeat,
                new("Status", Ui_TaskManagerInfo.Draw, "state idle current task queue travel stop clear mission taskmanager"),
                new("Player", Ui_PlayerInfo.DrawPlayer, "position vector2 vector3 copy job territory zone target world stage"),
                new("Nearby Objects", Ui_PlayerInfo.DrawNearby, "object baseid event collection point gathering point click interact"),
                new("Timers", CS_TimerInfo.Draw, "cs world red alert event mission timer"),
                new("Unlocks", Ui_PlayerInfo.DrawUnlocks, "manipulation collectables reduction quest skill status"),
                new("Gearsets", Ui_Gearsets.Draw, "player job")),
            new(GameWindows, FontAwesomeIcon.WindowRestore,
                new(MainHud, Hud_MainMoon.Draw, "wkshud moon mech stellar infrastructure research class tracker", Open("WKSHud")),
                new("Mission List", Hud_Mission.Draw, "wksmission dummy xp best relic mission initiate select basic provisional critical", Open("WKSMission")),
                new("Mission Info", Hud_MissionInfo.Draw, "wksmissioninfomation score report abandon pouch stellar reduction bait", Open("WKSMissionInfomation")),
                new("Recipe", Hud_MoonRecipe.Draw, "wksrecipenotebook moon craft nq hq synthesize", Open("WKSRecipeNotebook")),
                new("Collectable", Hud_CollectableGathering.Draw, "gather gathering masterpiece collectability integrity scour", Open("GatheringMasterpiece", "Gathering")),
                new("Cosmic Fortune", Hud_WheelofFortune.Draw, "wkslottery wheel of fortune gamba gamble", Open("WKSLottery")),
                new("Item Exchange", Hud_ItemExchange.Draw, "inclusionshop shopexchangecurrency copy item list buy max credits", Open("InclusionShop", "ShopExchangeCurrency", "Shop")),
                new("Token Exchange", Hud_ShopExchange.Draw, "shopexchangeitem merge booklet mount", Open("ShopExchangeItem")),
                new("Gil Shop", Hud_Shop.Draw, "update shop handler price own stack", Open("Shop")),
                new("Select List", Ui_RedAlertString.Draw, "selectstring select string red alert", Open("SelectString"))),
            new("Tool XP", FontAwesomeIcon.Hammer,
                new("All Classes", Ui_RelicInfo.Draw, "relic info stage score analysis"),
                new("One Class", Ui_ClassInfo.Draw, "relic info v2 class stage")),
            new("Log", FontAwesomeIcon.Clipboard,
                new DebugTab("Log", helpSelect_Logs.Draw_Debug, "log viewer", Fills: true))),

        new("Data",
            new DebugPage("Missions", FontAwesomeIcon.Table,
                new("All", Table_MissionInfo.Draw, "mission info scores csv export copy clear stored completion flag", Fills: true),
                new("Gathering", Table_GatheringInfo.Draw, "gather items radius critical location"),
                new("Fishing", Table_FishInfo.Draw, "fish info variety"),
                new("Recipes", Table_MoonRecipies.Draw, "main craft pre craft expert"),
                new("Rewards", Sheet_MissionRewards.Draw, "sheet cosmocredits planet credits dronebits", Fills: true),
                new("Weather & Time", Table_TimeWeather.Draw, "special missions timed hour"),
                new("Text", Table_MissionText.Draw, "mission text ids", Fills: true),
                new("Leveling", Table_LevelingMissions.Draw, "leveling missions set all best mission level"),
                new("On the Board", CS_Missions.Draw, "cs available missions selected tab filter"),
                new("Pick & Copy", Table_MissionSelect.Draw, "mission select copy ids", Fills: true))),

        new("Editors",
            new(GatherRoutes, FontAwesomeIcon.Leaf,
                new DebugTab(GatherRoutes, Ui_GatherEditor.Draw, "gather editor node fan route", Fills: true)),
            new("Fishing", FontAwesomeIcon.Fish,
                new("Fishing Holes", Ui_Fish_HoleEditor.Draw, "fishing hole editor raycast spot", Fills: true),
                new("Presets", Ui_FishPresets.Draw, "fishing presets autohook export wiki", Fills: true)),
            new("NPC Spots", FontAwesomeIcon.UserTag,
                new DebugTab("NPC Spots", Ui_NpcViewer.Draw, "npc box viewer location circle")),
            new("Drones", FontAwesomeIcon.Helicopter,
#if DEBUG
                new("Locations", Ui_DroneLocations.Draw, "drone map possible spots search game files"),
#endif
                new DebugTab("Drone Tests", Ui_TestButtons.DrawDrones, "drone buy use ready pathing box artifact"))),

        new("Try something",
            new("Tasks", FontAwesomeIcon.PlayCircle,
                new("Tasks", Ui_TestButtons.DrawTasks, "repair abandon craft gather relic turnin switch class crp min recipenote shop"),
                new("Items", Ui_TestButtons.DrawItems, "food cordial move item"),
                new("Debug Switches", DebugTab_Settings, "force oom only grab mission highlight visible gather info weather forecast")),
            new("Movement", FontAwesomeIcon.Route,
                new("Travel & Path", Ui_NavmeshTesting.Draw, "navmesh testing planet waypoint destination"),
                new("Map Markers", Ui_OyzinMap.Draw, "oizys oizyr map stuff event markers"),
                new("Map Ring", Ui_MapTesting.Draw, "map test radius flag marker coords"),
                new("Aetherytes", Hud_Aethernet.Draw, "aethernet unlocked"),
                new("Teleports", Ui_Aethernet.Draw, "aethernet test active list telepo")),
            new("Other Plugins", FontAwesomeIcon.Plug,
                new("Artisan", Ipc_Artisan.Draw, "ipc food potion manual macro recipe"),
                new("Artisan Solvers", Ui_IPCTesting.DrawArtisan, "ipc raphael progress only material miracle endurance craft"),
                new("Craft Pivot", Ipc_CraftPivot.Draw, "ipc"),
                new("WahTools", Ipc_WahTools.Draw, "ipc fishing feesh"),
                new("AutoHook", Ui_IPCTesting.DrawAutoHook, "ipc bait preset import swap"),
                new("ICE's Own", Ui_IPCTesting.DrawIce, "ipc only missions change setting gamba"),
                new("The Rest", Ui_IPCTesting.DrawOthers, "ipc pandora glamourer clown hat visor")),
            new("Drawing", FontAwesomeIcon.PaintBrush,
                new("Shapes & Bars", Ui_Drawing.Draw, "xp bar picto icon toast world marker"),
                new("Game Font Icons", Ui_Drawing.DrawFont, "square custom font test se unicode dictionary", Fills: true),
                new("Scratch", UI_Test.Draw, "imgui testing empty"))),
    ];

    // Same name as the record up there, so it needs the whole thing
    private static void DebugTab_Settings() => global::ICE.Ui.MainUi.Settings.Settings_Table.DebugTab.Draw();

    private static Func<bool> Open(params string[] addons) => () => addons.Any(AddonHelper.IsAddonActive);

    private bool showSidebar = true;
    private string search = string.Empty;
    private DebugPage page;
    // Which tab you had open last on each of the pages
    private readonly Dictionary<string, DebugTab> lastTabs = new();
    private readonly HashSet<string> openWindows = new();

    public DebugWindow() :
        base($"ICE {P.GetType().Assembly.GetName().Version} Debugger ###IceCosmicDebug1")
    {
        SizeConstraints = new WindowSizeConstraints
        {
            MinimumSize = new Vector2(100, 100),
            MaximumSize = new Vector2(3000, 3000)
        };

        // Title-bar toggle for the left page list, so the window can be shrunk down to just the content.
        TitleBarButtons.Add(new TitleBarButton
        {
            Icon = FontAwesomeIcon.Bars,
            IconOffset = new Vector2(2, 1),
            Click = _ => showSidebar = !showSidebar,
            ShowTooltip = () => ImGui.SetTooltip(showSidebar ? "Hide page list" : "Show page list"),
        });

        page = Sections[0].Pages[0];
        GoToSaved();

        P.windowSystem.AddWindow(this);
    }

    public void Dispose()
    {
        P.windowSystem.RemoveWindow(this);
    }

    /// <summary>Opens the window on one of the pages (or a tab on it)</summary>
    public void OpenPage(string pageName, string? tabName = null)
    {
        if (FindPage(pageName) is { } found)
            GoTo(found, found.Tabs.FirstOrDefault(x => x.Name == tabName) ?? TabOf(found));
        IsOpen = true;
    }

    private static DebugPage? FindPage(string name) => Sections.SelectMany(x => x.Pages).FirstOrDefault(x => x.Name == name);

    private DebugTab TabOf(DebugPage from) => lastTabs.GetValueOrDefault(from.Name, from.Tabs[0]);

    private void GoTo(DebugPage newPage, DebugTab tab)
    {
        page = newPage;
        lastTabs[newPage.Name] = tab;

        var saved = $"{newPage.Name}/{tab.Name}";
        if (C.DebugPage == saved)
            return;
        C.DebugPage = saved;
        C.SaveDebounced();
    }

    // Nothing happens if the page got renamed since then, so you just get the first one
    private void GoToSaved()
    {
        var parts = C.DebugPage.Split('/', 2);
        if (parts.Length != 2 || FindPage(parts[0]) is not { } found)
            return;

        page = found;
        if (found.Tabs.FirstOrDefault(x => x.Name == parts[1]) is { } tab)
            lastTabs[found.Name] = tab;
    }

    public override void Draw()
    {
        FollowGameWindows();

        if (showSidebar)
        {
            DrawSidebar();
            ImGui.SameLine();
        }

        using var content = ImRaii.Child("DebugContent", ImGui.GetContentRegionAvail(), true);
        if (!content.Success)
            return;

        var tab = TabOf(page);
        if (page.Tabs.Length > 1)
        {
            DrawTabs(tab);
            if (page.Name == GameWindows)
                DrawFollowToggle();
            ImGui.Separator();
        }

        // Only this part scrolls, the tabs always stay on top
        var flags = tab.Fills ? ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse : ImGuiWindowFlags.HorizontalScrollbar;
        using var view = ImRaii.Child($"DebugTab{tab.Name}", ImGui.GetContentRegionAvail(), false, flags);
        if (view.Success)
            tab.Draw();
    }

    /// <summary>For splitting up a tab that has a few different things on it</summary>
    public static void Header(string text)
    {
        ImGui.Spacing();
        ImGui.Separator();
        Theme_Colors.HeaderText(text);
    }

    #region Game windows

    // Main Hud doesn't count, since that one is always open
    private void FollowGameWindows()
    {
        var gameWindows = FindPage(GameWindows)!;
        foreach (var tab in gameWindows.Tabs)
        {
            if (tab.IsOpen == null || !tab.IsOpen())
                openWindows.Remove(tab.Name);
            else if (openWindows.Add(tab.Name) && tab.Name != MainHud && C.DebugFollowWindows && page == gameWindows)
                GoTo(page, tab);
        }
    }

    private static void DrawFollowToggle()
    {
        var follow = C.DebugFollowWindows;
        if (ImGui.Checkbox("Go to whichever one I open in game", ref follow))
        {
            C.DebugFollowWindows = follow;
            C.Save();
        }
    }

    private bool IsOpenInGame(DebugPage check) => check.Name == GameWindows && openWindows.Any(x => x != MainHud);

    #endregion

    #region Page list

    private void DrawSidebar()
    {
        var width = 190f * ImGuiHelpers.GlobalScale;
        using var child = ImRaii.Child("DebugPages", new Vector2(width, ImGui.GetContentRegionAvail().Y), true);
        if (!child.Success)
            return;

        ImGui.SetNextItemWidth(-1);
        ImGui.InputTextWithHint("##DebugSearch", "Search...", ref search, 100);
        var enter = ImGui.IsItemDeactivated() && (ImGui.IsKeyPressed(ImGuiKey.Enter) || ImGui.IsKeyPressed(ImGuiKey.KeypadEnter));
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("Also finds the buttons that are on the pages, and what they used to be called.\nEnter opens the first one");

        if (string.IsNullOrWhiteSpace(search))
            DrawPages();
        else
            DrawResults(enter);
    }

    private void DrawPages()
    {
        foreach (var section in Sections)
        {
            ImGui.Spacing();
            ImGui.TextDisabled(section.Name);
            foreach (var item in section.Pages)
            {
                if (DrawPageRow(item))
                    GoTo(item, TabOf(item));
            }
        }
    }

    private bool DrawPageRow(DebugPage item)
    {
        var start = ImGui.GetCursorScreenPos();
        var clicked = ImGui.Selectable($"##{item.Name}", item == page, ImGuiSelectableFlags.None, new Vector2(0, ImGui.GetTextLineHeight()));
        var end = ImGui.GetItemRectMax();
        if (ImGui.IsItemHovered() && item.Tabs.Length > 1)
            ImGui.SetTooltip(string.Join("\n", item.Tabs.Select(x => x.Name)));

        // Icons aren't all the same width, so they get centered in their own spot
        var draw = ImGui.GetWindowDrawList();
        var color = ImGui.GetColorU32(ImGuiCol.Text);
        var iconRoom = 22f * ImGuiHelpers.GlobalScale;
        using (ImRaii.PushFont(UiBuilder.IconFont))
        {
            var icon = item.Icon.ToIconString();
            draw.AddText(start + new Vector2((iconRoom - ImGui.CalcTextSize(icon).X) * 0.5f, 0), color, icon);
        }
        draw.AddText(start + new Vector2(iconRoom + ImGui.GetStyle().ItemInnerSpacing.X, 0), color, item.Name);

        if (IsOpenInGame(item))
        {
            var radius = 4f * ImGuiHelpers.GlobalScale;
            var center = new Vector2(end.X - radius * 2.5f, start.Y + ImGui.GetTextLineHeight() * 0.5f);
            draw.AddCircleFilled(center, radius, ImGui.GetColorU32(MissionUi.Green));
        }

        return clicked;
    }

    private void DrawResults(bool openFirst)
    {
        var words = search.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var results = Sections.SelectMany(x => x.Pages)
            .SelectMany(x => x.Tabs.Select(tab => (Page: x, Tab: tab)))
            .Where(x => words.All(word => Matches(x.Page, x.Tab, word)))
            // The ones that are actually called that go first
            .OrderByDescending(x => words.All(word => x.Tab.Name.Contains(word, StringComparison.OrdinalIgnoreCase)))
            .ToList();

        if (results.Count == 0)
        {
            ImGui.TextDisabled("Nothing found");
            return;
        }

        if (openFirst)
        {
            GoTo(results[0].Page, results[0].Tab);
            search = string.Empty;
            return;
        }

        foreach (var (item, tab) in results)
        {
            if (ImGui.Selectable($"{tab.Name}##{item.Name}", item == page && tab == TabOf(page)))
                GoTo(item, tab);
            if (item.Tabs.Length > 1)
            {
                using var indent = ImRaii.PushIndent();
                ImGui.TextDisabled(item.Name);
            }
        }
    }

    private static bool Matches(DebugPage item, DebugTab tab, string word)
        => item.Name.Contains(word, StringComparison.OrdinalIgnoreCase)
        || tab.Name.Contains(word, StringComparison.OrdinalIgnoreCase)
        || tab.Words.Contains(word, StringComparison.OrdinalIgnoreCase);

    #endregion

    /// <summary>Goes to the next line when the window is too small for all of them, so none of them can end up hidden</summary>
    private void DrawTabs(DebugTab selected)
    {
        var scale = ImGuiHelpers.GlobalScale;
        var padding = 10f * scale;
        var gap = 4f * scale;
        var radius = 3.5f * scale;
        var height = ImGui.GetFrameHeight();
        var rounding = ImGui.GetStyle().FrameRounding;
        var right = ImGui.GetCursorScreenPos().X + ImGui.GetContentRegionAvail().X;
        var draw = ImGui.GetWindowDrawList();

        using var spacing = ImRaii.PushStyle(ImGuiStyleVar.ItemSpacing, new Vector2(gap));
        for (var i = 0; i < page.Tabs.Length; i++)
        {
            var tab = page.Tabs[i];
            var dot = tab.IsOpen == null ? 0f : radius * 2f + gap;
            var text = ImGui.CalcTextSize(tab.Name);
            var size = new Vector2(text.X + dot + padding * 2f, height);
            if (i > 0 && ImGui.GetItemRectMax().X + gap + size.X <= right)
                ImGui.SameLine();

            var min = ImGui.GetCursorScreenPos();
            if (ImGui.InvisibleButton($"##Tab{tab.Name}", size))
                GoTo(page, tab);
            var isSelected = tab == selected;
            var hovered = ImGui.IsItemHovered();

            draw.AddRectFilled(min, min + size, ImGui.GetColorU32(isSelected ? ImGuiCol.Header : hovered ? ImGuiCol.HeaderHovered : ImGuiCol.FrameBg), rounding);
            if (isSelected)
                draw.AddRect(min, min + size, ImGui.GetColorU32(Theme_Colors.Accent), rounding);
            if (dot > 0f)
            {
                var center = new Vector2(min.X + padding + radius, min.Y + height * 0.5f);
                if (openWindows.Contains(tab.Name))
                    draw.AddCircleFilled(center, radius, ImGui.GetColorU32(MissionUi.Green));
                else
                    draw.AddCircle(center, radius, ImGui.GetColorU32(ImGuiCol.TextDisabled));
            }
            draw.AddText(min + new Vector2(padding + dot, (height - text.Y) * 0.5f), ImGui.GetColorU32(ImGuiCol.Text), tab.Name);
        }
    }
}
