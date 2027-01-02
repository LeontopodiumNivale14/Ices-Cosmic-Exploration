using ChillCore.Gui.Settings;
using Dalamud.Interface;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using ICE.IPC;
using Lumina.Excel.Sheets;
using Pictomancy;
using System.Collections.Generic;
using static ICE.ConfigFiles.Config;

namespace ICE.Ui.MainUi.Settings.Settings_Misc;

// The pages where a character can have its own settings: mounts, crafting and gear
public static partial class SettingsUi
{
    #region Which character you're changing it for

    // null = everyone
    private static ulong? _editingCid;
    private static CharacterOverride? Editing => _editingCid is { } cid ? C.CharacterOverrides.GetValueOrDefault(cid) : null;
    private static bool ForEveryone() => Editing == null;

    private static void CharacterPicker()
    {
        // Anyone that you've opened this with shows up in the list
        if (Player.Available && Player.CID != 0 && Player.Name is { Length: > 0 } playerName && C.KnownCharacters.GetValueOrDefault((ulong)Player.CID) != playerName)
        {
            C.KnownCharacters[(ulong)Player.CID] = playerName;
            C.SaveDebounced();
        }

        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted("Settings for");
        ImGui.SameLine();
        ImGui.SetNextItemWidth(200f * ImGuiHelpers.GlobalScale);
        using (var combo = ImRaii.Combo("##character", Editing != null && C.KnownCharacters.TryGetValue(_editingCid!.Value, out var current) ? current : "Everyone"))
        {
            if (combo)
            {
                if (ImGui.Selectable("Everyone", ForEveryone()))
                    _editingCid = null;

                foreach (var (cid, name) in C.KnownCharacters)
                {
                    if (!ImGui.Selectable($"{name}##{cid}", _editingCid == cid))
                        continue;

                    _editingCid = cid;
                    if (C.CharacterOverrides.TryAdd(cid, new()))
                        C.Save();
                }
            }
        }

        if (ForEveryone())
            return;

        ImGui.SameLine();
        if (IceGui.IconButton(FontAwesomeIcon.Trash, "removeCharacter", enabled: ImGui.IsKeyDown(ImGuiKey.LeftShift)))
        {
            C.CharacterOverrides.Remove(_editingCid!.Value);
            C.KnownCharacters.Remove(_editingCid.Value);
            C.Save();
            _editingCid = null;
            return;
        }
        if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            ImGui.SetTooltip("Gets rid of everything you've set for this character\nHold Left Shift to allow it");

        using var wrap = ImRaii.TextWrapPos(0f);
        ImGui.TextDisabled("Check the box in front of anything that should be different for this character. Anything greyed out without one is the same for everyone.");
    }

    private static bool OwnCheckbox(bool hasOwn, Action<bool> setOwn)
    {
        if (ImGui.Checkbox("##own", ref hasOwn))
        {
            setOwn(hasOwn);
            C.Save();
        }
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip(hasOwn ? "This character has its own. Uncheck it to go by what's set for everyone" : "Goes by what's set for everyone. Check it to give this character its own");
        return true;
    }

    /// <summary>A setting that every character can have their own version of</summary>
    private sealed class PerCharacter<T>(Func<T> get, Action<T> set, Func<CharacterOverride, T?> getOwn, Action<CharacterOverride, T?> setOwn) where T : struct
    {
        public T Value => Editing is { } character ? getOwn(character) ?? get() : get();

        public void Set(T value)
        {
            if (Editing is not { } character)
                set(value);
            else if (getOwn(character) != null)
                setOwn(character, value);
        }

        /// <summary>Puts the checkbox in front of it, and greys it out if this character goes by the one for everyone</summary>
        public SettingEntry On(SettingEntry entry) => entry
            .InFront(() => Editing is { } character && OwnCheckbox(getOwn(character) != null, x => setOwn(character, x ? get() : null)))
            .Needs(() => Editing is not { } character || getOwn(character) != null);
    }

    private static SettingEntry Toggle(string label, PerCharacter<bool> setting, string description = "", params string[] keywords)
        => setting.On(Toggle(label, () => setting.Value, setting.Set, description, keywords));

    #endregion

    #region Mounts

    private static bool _showMountRadius;
    private static bool _showDismountRadius;
    private static readonly Dictionary<uint, string> _availableMounts = new();
    private static string _mountSearchText = "";
    private static int _mountDisplayOffset = 0;
    private const int _mountItemsPerPage = 10;

    private static SettingsPage Mounts() => new(Travel, "Mounts",
        new("Mount",
            SettingEntry.Custom("Mount", DrawMountPicker, "", "roulette")
                .InFront(() => Editing is { } character && OwnCheckbox(character.MountId != null, x =>
                {
                    character.MountId = x ? C.MountId : null;
                    character.MountName = x ? C.MountName : null;
                }))
                .Needs(() => Editing is not { } character || character.MountId != null)),
        new("When to use it",
            Toggle("Outside of missions", () => C.UseMountOutsideMission, v => C.UseMountOutsideMission = v, "", "use mount").Needs(ForEveryone),
            Toggle("During missions", () => C.UseMountInMission, v => C.UseMountInMission = v, "", "use mount").Needs(ForEveryone),
            Slider("Mount if it's further than", () => C.MountRadius, v => C.MountRadius = v, 0f, 100f, "%.0f yalms", "", "minimum mounting range", "radius").Needs(ForEveryone),
            SettingEntry.Toggle("Show it on the ground", () => _showMountRadius, v => _showMountRadius = v, "A circle around you, while this page is open", "visualize mount radius").Under(() => true),
            Slider("Dismount when it's within", () => C.DismountRadius, v => C.DismountRadius = v, 0f, 50f, "%.0f yalms", "", "dismount target range", "radius").Needs(ForEveryone),
            SettingEntry.Toggle("Show it on the ground", () => _showDismountRadius, v => _showDismountRadius = v, "", "visualize dismount radius").Under(() => true)))
    {
        Top = () =>
        {
            CharacterPicker();
            DrawMountCircles();
        },
    };

    private static void DrawMountPicker()
    {
        SettingEntry.LabelFor("Mount", 220f);
        if (ImGui.Button($"{Editing?.MountName ?? C.MountName}###pickMount", new Vector2(220f * ImGuiHelpers.GlobalScale, 0)))
            OpenMountPopup();

        if (ImGui.BeginPopup("Mount Options"))
        {
            ImGui.InputText("Search", ref _mountSearchText, 100);

            var filtered = _availableMounts
                .Where(kvp => string.IsNullOrEmpty(_mountSearchText) ||
                              kvp.Value.Contains(_mountSearchText, StringComparison.OrdinalIgnoreCase))
                .ToList();

            int total = filtered.Count;
            int maxOffset = Math.Max(0, total - _mountItemsPerPage);
            _mountDisplayOffset = Math.Min(_mountDisplayOffset, maxOffset);

            foreach (var mount in filtered.Skip(_mountDisplayOffset).Take(_mountItemsPerPage))
            {
                if (ImGui.Selectable($"{mount.Value}##{mount.Key}"))
                {
                    if (Editing is not { } ov)
                    {
                        C.MountId = mount.Key;
                        C.MountName = mount.Value;
                    }
                    else if (ov.MountId.HasValue)
                    {
                        ov.MountId = mount.Key;
                        ov.MountName = mount.Value;
                    }
                    C.Save();
                    ImGui.CloseCurrentPopup();
                }
            }

            ImGui.Separator();
            if (ImGui.Button("Previous") && _mountDisplayOffset > 0)
                _mountDisplayOffset = Math.Max(0, _mountDisplayOffset - _mountItemsPerPage);
            ImGui.SameLine();
            ImGui.Text($"{_mountDisplayOffset + 1}-{Math.Min(_mountDisplayOffset + _mountItemsPerPage, total)} of {total}");
            ImGui.SameLine();
            if (ImGui.Button("Next") && _mountDisplayOffset < maxOffset)
                _mountDisplayOffset = Math.Min(maxOffset, _mountDisplayOffset + _mountItemsPerPage);

            ImGui.EndPopup();
        }
    }

    private static unsafe void OpenMountPopup()
    {
        _availableMounts.Clear();
        _availableMounts[0] = "Mount Roulette";
        var mountSheet = Svc.Data.GetExcelSheet<Mount>();
        foreach (var mountItem in mountSheet)
        {
            if (!PlayerState.Instance()->IsMountUnlocked(mountItem.RowId)) continue;
            string name = System.Globalization.CultureInfo.CurrentCulture.TextInfo
                .ToTitleCase(mountItem.Singular.ToString().ToLower());
            _availableMounts[mountItem.RowId] = name;
        }
        _mountSearchText = "";
        _mountDisplayOffset = 0;
        ImGui.OpenPopup("Mount Options");
    }

    private static void DrawMountCircles()
    {
        if (!_showMountRadius && !_showDismountRadius)
            return;

        using (var drawList = PctService.Draw())
        {
            if (drawList == null) return;
            var playerPos = Player.Position;
            if (_showMountRadius)
                PctService.VfxRenderer.AddCircle("Mount_Radius Circle", playerPos,
                    C.MountRadius, Utils.FromUintABGR(2616716297));
            if (_showDismountRadius)
                PctService.VfxRenderer.AddCircle("Dismount_Radius Circle", playerPos,
                    C.DismountRadius, Utils.FromUintABGR(2601121571));
        }
    }

    #endregion

    #region Crafting

    private static readonly ArtisanCraftType[] StandardSolvers = [ArtisanCraftType.Default, ArtisanCraftType.ProgressOnly, ArtisanCraftType.Standard, ArtisanCraftType.Raphael];
    private static readonly ArtisanCraftType[] ExpertSolvers = [ArtisanCraftType.Default, ArtisanCraftType.Expert, ArtisanCraftType.Raphael];

    private static SettingsPage Crafting() => new(Classes, "Crafting",
        new("Plugin",
            SettingEntry.Custom("Craft with", CraftingPluginPicker, "", "artisan", "craft pivot", "crafter").ShownIf(() => P.CraftPivot.Installed).Needs(ForEveryone)),
        CraftGroup("Standard crafts", StandardSolvers, () => C.Artisan_GlobalStandard, x => x.Artisan_GlobalStandard, (x, v) => x.Artisan_GlobalStandard = v),
        CraftGroup("Expert crafts", ExpertSolvers, () => C.Artisan_GlobalExpert, x => x.Artisan_GlobalExpert, (x, v) => x.Artisan_GlobalExpert = v))
    {
        Top = CharacterPicker,
    };

    // A character either has its own for all of these, or for none of them
    private static SettingsGroup CraftGroup(string name, ArtisanCraftType[] solvers, Func<Global_Artisan> forEveryone, Func<CharacterOverride, Global_Artisan?> getOwn, Action<CharacterOverride, Global_Artisan?> setOwn)
    {
        Global_Artisan Craft() => (Editing is { } character ? getOwn(character) : null) ?? forEveryone();
        bool CanEdit() => Editing is not { } character || getOwn(character) != null;

        return new(name,
            Toggle("Give this character its own", () => Editing is { } character && getOwn(character) != null, v =>
            {
                if (Editing is { } character)
                    setOwn(character, v ? Copy(forEveryone()) : null);
            }, "Starts out with what's set for everyone").ShownIf(() => !ForEveryone()),

            // Craft pivot does its own thing for this one
            Combo("Solver", () => Math.Max(Array.IndexOf(solvers, Craft().SolverType), 0), v => Craft().SolverType = solvers[v],
                solvers.Select(SolverLabel).ToArray(), "", "artisan", "raphael").ShownIf(() => !CraftHandler.UsingCraftPivot).Needs(CanEdit),

            Item("Food", () => ConsumableInfo.CrafterFood, () => Craft().FoodId, (id, hq) => { Craft().FoodId = id; Craft().FoodHQ = hq; }),
            Item("Potion", () => ConsumableInfo.Pots, () => Craft().PotionId, (id, hq) => { Craft().PotionId = id; Craft().PotionHQ = hq; }),
            Item("Manual", () => ConsumableInfo.Manuals, () => Craft().ManualId, (id, _) => Craft().ManualId = id),
            Item("Squadron manual", () => ConsumableInfo.SquadronManuals, () => Craft().SquadronManual, (id, _) => Craft().SquadronManual = id));

        SettingEntry Item(string label, Func<(uint Id, string Name)[]> items, Func<uint> get, Action<uint, bool> set)
            => ItemPicker(label, "Default", items, get, set, "", "consumable").ShownIf(CanPickItems).Needs(CanEdit);
    }

    private static Global_Artisan Copy(Global_Artisan from) => new()
    {
        SolverType = from.SolverType,
        FoodId = from.FoodId,
        FoodHQ = from.FoodHQ,
        PotionId = from.PotionId,
        PotionHQ = from.PotionHQ,
        ManualId = from.ManualId,
        SquadronManual = from.SquadronManual,
    };

    private static string SolverLabel(ArtisanCraftType type) => type switch
    {
        ArtisanCraftType.Default => "Default",
        ArtisanCraftType.Raphael => "Raphael Solver",
        ArtisanCraftType.ProgressOnly => "Progress Only Solver",
        ArtisanCraftType.Standard => "Standard Solver",
        ArtisanCraftType.Expert => "Expert Recipe Solver",
        _ => "Unknown",
    };

    private static bool _canPickItems;
    private static long _nextItemCheck;

    // Older versions of Artisan can't be told which food to use. Checking that isn't free, and every row asks for it
    private static bool CanPickItems()
    {
        if (Environment.TickCount64 >= _nextItemCheck)
        {
            _nextItemCheck = Environment.TickCount64 + 1000;
            _canPickItems = CraftHandler.UsingCraftPivot || P.Artisan.UpdatedArtisan();
        }
        return _canPickItems;
    }

    private static void CraftingPluginPicker()
    {
        ImGui.AlignTextToFramePadding();
        ImGui.Text("Craft with");

        // Swapping in the middle of a craft would have one starting while the other is still going
        using (ImRaii.Disabled(SchedulerMain.State != IceState.Idle))
        {
            Option("Artisan", CraftingPlugin.Artisan);
            Option(CraftPivotIPC.Name, CraftingPlugin.CraftPivot, "If you set food or potions here, then clear them in Craft Pivot. Otherwise it'll use its own on top of these");
        }

        void Option(string label, CraftingPlugin plugin, string? tooltip = null)
        {
            ImGui.SameLine();
            var missing = plugin == CraftingPlugin.Artisan && !PluginList.Installed("Artisan");
            using (ImRaii.Disabled(missing))
            {
                if (ImGui.RadioButton(label, CraftHandler.InUse == plugin))
                {
                    C.CraftingPlugin = plugin;
                    C.Save();
                }
            }
            if (!ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
                return;
            if (SchedulerMain.State != IceState.Idle)
                ImGui.SetTooltip("Stop ICE first to swap this");
            else if (missing)
                ImGui.SetTooltip("Artisan isn't installed");
            else if (tooltip != null)
                ImGui.SetTooltip(tooltip);
        }

        if (CraftHandler.UsingCraftPivot && !P.CraftPivot.Available)
        {
            using var wrap = ImRaii.TextWrapPos(0f);
            ImGui.TextColored(new Vector4(1f, 0.6f, 0.2f, 1f), P.CraftPivot.Enabled
                ? "This is a version of Craft Pivot that ICE doesn't know. You need at least 0.17.0"
                : "Craft Pivot is installed, but it's not enabled");
        }
    }

    #endregion

    #region Gear & Repair

    private static readonly PerCharacter<bool> RepairAtVendor = new(() => C.RepairAtVendor, v => C.RepairAtVendor = v, x => x.RepairAtVendor, (x, v) => x.RepairAtVendor = v);
    private static readonly PerCharacter<bool> RepairGatherer = new(() => C.SelfRepairGather, v => C.SelfRepairGather = v, x => x.SelfRepairGather, (x, v) => x.SelfRepairGather = v);
    private static readonly PerCharacter<bool> RepairCrafter = new(() => C.SelfRepairCrafter, v => C.SelfRepairCrafter = v, x => x.SelfRepairCrafter, (x, v) => x.SelfRepairCrafter = v);
    private static readonly PerCharacter<bool> RepairAllGear = new(() => C.RepairAllGear, v => C.RepairAllGear = v, x => x.RepairAllGear, (x, v) => x.RepairAllGear = v);
    private static readonly PerCharacter<int> RepairPercent = new(() => C.RepairPercent, v => C.RepairPercent = v, x => x.RepairPercent, (x, v) => x.RepairPercent = v);
    private static readonly PerCharacter<int> DarkMatter = new(() => C.Minimum_DarkMatter, v => C.Minimum_DarkMatter = v, x => x.Minimum_DarkMatter, (x, v) => x.Minimum_DarkMatter = v);
    private static readonly PerCharacter<bool> RelicSwap = new(() => C.Relic_SwapJob, v => C.Relic_SwapJob = v, x => x.Relic_SwapJob, (x, v) => x.Relic_SwapJob = v);
    private static readonly PerCharacter<uint> RelicJob = new(() => C.Relic_BattleJob, v => C.Relic_BattleJob = v, x => x.Relic_BattleJob, (x, v) => x.Relic_BattleJob = v);
    private static readonly PerCharacter<bool> RelicStylist = new(() => C.Relic_Stylist, v => C.Relic_Stylist = v, x => x.Relic_Stylist, (x, v) => x.Relic_Stylist = v);

    private static SettingsPage Gear() => new(Classes, GearPage,
        new("Repair",
            RepairPercent.On(Slider("Repair below", () => RepairPercent.Value, RepairPercent.Set, 0, 99, "%d%%", "", "durability")),
            Toggle("Repair at a vendor", RepairAtVendor, "", "npc"),
            Toggle("Repair gatherer gear yourself", RepairGatherer, "", "self repair").Needs(() => !RepairAtVendor.Value),
            Toggle("Repair crafter gear yourself", RepairCrafter, "", "self repair").Needs(() => !RepairAtVendor.Value),
            Toggle("Repair all of the gear in your bags", RepairAllGear),
            Toggle("Stop when you're low on dark matter", () => C.Stop_DarkMatter, v => C.Stop_DarkMatter = v).Needs(ForEveryone),
            DarkMatter.On(Number("Grade 8 Dark Matter to have", () => DarkMatter.Value, DarkMatter.Set, "", "minimum")).Under(() => C.Stop_DarkMatter),
            SettingEntry.Custom("Dark matter you have", () =>
            {
                PlayerHelper.GetItemCount(Utils.DarkMatter_8Id, out var count);
                ImGui.TextDisabled($"You have {count:N0} right now");
            }).Under(() => true)),
        new("Materia",
            Toggle("Extract materia from gathering gear", () => C.SelfSpiritbondGather, v => C.SelfSpiritbondGather = v, "Once something is at 100% spiritbond", "spiritbond").Needs(ForEveryone)),
        new("Relic turnin",
            Toggle("Swap to another job first", RelicSwap, "You can't have the tool equipped when turning it in", "class swap", "battle"),
            RelicJob.On(SettingEntry.Labeled("Job to swap to", DrawRelicJob, "", "battle", "class swap")).Under(() => RelicSwap.Value),
            Toggle("Use Stylist to put tools back on", RelicStylist, "", "re-equip")))
    {
        Top = CharacterPicker,
    };

    private static void DrawRelicJob()
    {
        var selected = RelicJob.Value;
        using var combo = ImRaii.Combo("##relicJob", BattleJobs.FirstOrDefault(x => x.Value == selected).Key ?? "None");
        if (!combo)
            return;

        foreach (var (name, id) in BattleJobs)
        {
            if (ImGui.Selectable(name, selected == id))
            {
                RelicJob.Set(id);
                C.Save();
            }
            if (selected == id)
                ImGui.SetItemDefaultFocus();
        }
    }

    private static readonly Dictionary<string, uint> BattleJobs = new()
    {
        // Tanks
        { "Paladin",    19 }, { "Warrior",     21 }, { "Dark Knight", 32 }, { "Gunbreaker",  37 },
        // Healers
        { "White Mage", 24 }, { "Scholar",     28 }, { "Astrologian", 33 }, { "Sage",        40 },
        // Melee DPS
        { "Monk",       20 }, { "Dragoon",     22 }, { "Ninja",       30 }, { "Samurai",     34 },
        { "Reaper",     39 }, { "Viper",       41 },
        // Physical Ranged DPS
        { "Bard",       23 }, { "Machinist",   31 }, { "Dancer",      38 },
        // Magical Ranged DPS
        { "Black Mage", 25 }, { "Summoner",    27 }, { "Red Mage",    35 }, { "Pictomancer", 42 },
    };

    #endregion
}
