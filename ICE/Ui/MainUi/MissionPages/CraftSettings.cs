using Dalamud.Interface;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using ICE.Enums;
using ICE.IPC;
using ICE.Utilities.Cosmic_Helper;
using ICE.Utility_Ex;
using System.Collections.Generic;
using static ICE.ConfigFiles.Config;
using static ICE.ConfigFiles.Config.MissionSettings;

namespace ICE.Ui.MainUi.MissionPages;

/// <summary>
/// The craft settings for each item in a mission. Every item is just one line, and the ones on custom can be opened up to change them. <br></br>
/// Used by the mission details, the popped out details, and the Expedition Log
/// </summary>
internal static class CraftSettings
{
    private const uint MaterialMiracle = 41269;
    private const string ApplyLabel = "Apply to similar missions";

    private static readonly Vector4 RowColor = new(0.125f, 0.149f, 0.184f, 1f);
    private static readonly Vector4 GlobalColor = new(0.22f, 0.42f, 0.70f, 1f);
    private static readonly Vector4 CustomColor = new(0.18f, 0.48f, 0.32f, 1f);
    private static readonly Vector4 ExpertColor = new(1.0f, 0.4f, 0.0f, 1.0f);

    private static readonly List<ArtisanCraftType> StandardSolvers = [ArtisanCraftType.Default, ArtisanCraftType.Standard, ArtisanCraftType.Raphael, ArtisanCraftType.ProgressOnly, ArtisanCraftType.Macro];
    private static readonly List<ArtisanCraftType> ExpertSolvers = [ArtisanCraftType.Default, ArtisanCraftType.Expert, ArtisanCraftType.Raphael, ArtisanCraftType.Macro];

    private static readonly Dictionary<uint, ushort> OpenItems = new(); // Mission -> the item that's open
    private static List<ArtisanIPC.MacroInfo> ArtisanMacros = new();

    // "Applied to 12 missions", so you can tell that the button did something
    private static (uint MissionId, bool Similar, string Text, long Until) Result;

    /// <param name="minWidth">For popups, those are only as wide as what's in them</param>
    public static void Draw(CosmicInfo.MissionEntry mission, uint missionId, float minWidth = 0, bool showLabel = true)
    {
        if (!C.MissionConfig.TryGetValue(missionId, out var config))
            return;

        using var id = ImRaii.PushId((int)missionId);
        var width = MathF.Max(minWidth * ImGuiHelpers.GlobalScale, ImGui.GetContentRegionAvail().X);

        // The button goes on the same line as the label, unless there's no room for it there
        var buttonOnTop = false;
        if (showLabel)
        {
            ImGui.AlignTextToFramePadding();
            ImGui.TextUnformatted("Craft settings");

            var style = ImGui.GetStyle();
            var buttonWidth = ImGui.CalcTextSize(ApplyLabel).X + style.FramePadding.X * 2;
            buttonOnTop = ImGui.CalcTextSize("Craft settings").X + style.ItemSpacing.X + buttonWidth <= width;
            if (buttonOnTop)
            {
                ImGui.SameLine(ImGui.GetCursorPosX() + width - buttonWidth);
                DrawApplyToSimilar(mission, missionId, config);
            }
        }

        var items = mission.MainCrafts.Concat(mission.PreCrafts).DistinctBy(x => x.Key).ToList();
        foreach (var (recipeId, craft) in items)
        {
            if (!config.CraftSettings.TryGetValue(recipeId, out var settings))
            {
                config.CraftSettings[recipeId] = settings = new();
                C.SaveDebounced();
            }
            DrawItem(mission, missionId, config, items, recipeId, craft, settings, width);
        }

        if (!buttonOnTop)
            DrawApplyToSimilar(mission, missionId, config);
        DrawResult(missionId, true, sameLine: !buttonOnTop);
    }

    #region Item line

    private static void DrawItem(CosmicInfo.MissionEntry mission, uint missionId, MissionSettings config, List<KeyValuePair<ushort, CosmicInfo.CraftItem>> items,
        ushort recipeId, CosmicInfo.CraftItem craft, ArtisanSettings settings, float width)
    {
        using var id = ImRaii.PushId(recipeId);
        var scale = ImGuiHelpers.GlobalScale;
        var padding = 6f * scale;
        var draw = ImGui.GetWindowDrawList();
        var start = ImGui.GetCursorScreenPos();

        // The background goes behind everything, but how tall it is depends on what's in it. So that one gets drawn last
        draw.ChannelsSplit(2);
        draw.ChannelsSetCurrent(1);

        DrawLine(mission, missionId, recipeId, craft, settings, width, padding);

        if (!settings.UseGlobal && OpenItems.TryGetValue(missionId, out var open) && open == recipeId)
        {
            ImGui.Indent(padding);
            DrawSettings(mission, missionId, config, items, recipeId, craft, settings, width - padding * 2);
            ImGui.Unindent(padding);
            ImGui.Dummy(new Vector2(1, 1));
        }

        var bottom = ImGui.GetItemRectMax().Y;
        draw.ChannelsSetCurrent(0);
        draw.AddRectFilled(start, new Vector2(start.X + width, bottom), ImGui.GetColorU32(RowColor), 5f * scale);
        draw.ChannelsMerge();
    }

    private static void DrawLine(CosmicInfo.MissionEntry mission, uint missionId, ushort recipeId, CosmicInfo.CraftItem craft, ArtisanSettings settings, float width, float padding)
    {
        var scale = ImGuiHelpers.GlobalScale;
        var draw = ImGui.GetWindowDrawList();
        var pos = ImGui.GetCursorScreenPos();
        var line = ImGui.GetTextLineHeight();
        var custom = !settings.UseGlobal;
        var iconSize = 24f * scale;
        var height = MathF.Max(iconSize, custom ? line * 2 + 1f * scale : line) + 8f * scale;

        var switchSize = new Vector2(ImGui.CalcTextSize("Global").X + ImGui.CalcTextSize("Custom").X + 24f * scale, line + 6f * scale);
        var switchPos = new Vector2(pos.X + width - padding - switchSize.X, pos.Y + (height - switchSize.Y) * 0.5f);

        // Everything up to the switch opens it
        if (ImGui.InvisibleButton("##open", new Vector2(MathF.Max(1f, switchPos.X - padding - pos.X), height)) && custom)
        {
            if (OpenItems.TryGetValue(missionId, out var open) && open == recipeId)
                OpenItems.Remove(missionId);
            else
                OpenItems[missionId] = recipeId;
        }
        if (ImGui.IsItemHovered())
        {
            if (custom)
                draw.AddRectFilled(pos, pos + new Vector2(width, height), ImGui.GetColorU32(new Vector4(1f, 1f, 1f, 0.04f)), 5f * scale);
            ItemTooltip(mission, recipeId, craft, custom);
        }

        var iconPos = pos + new Vector2(padding, (height - iconSize) * 0.5f);
        if (Svc.Texture.TryGetFromGameIcon(craft.IconId, out var icon))
            draw.AddImage(icon.GetWrapOrEmpty().Handle, iconPos, iconPos + new Vector2(iconSize));

        var textX = iconPos.X + iconSize + padding;
        var textWidth = switchPos.X - padding - textX;
        var textY = pos.Y + (height - (custom ? line * 2 + 1f * scale : line)) * 0.5f;

        var diamond = craft.ExpertCraft ? line + 4f * scale : 0f;
        var name = Fit(craft.ItemName, textWidth - diamond);
        draw.AddText(new Vector2(textX, textY), ImGui.GetColorU32(ImGuiCol.Text), name);
        if (craft.ExpertCraft)
            MissionUi.PaintIconCentered(draw, FontAwesomeIcon.Diamond, new Vector2(textX + ImGui.CalcTextSize(name).X + 4f * scale, textY), new Vector2(line), ExpertColor);
        if (custom)
            draw.AddText(new Vector2(textX, textY + line + 1f * scale), ImGui.GetColorU32(MissionUi.Green), Fit(Summary(mission, settings), textWidth));

        DrawSwitch(missionId, recipeId, settings, switchPos, switchSize);

        // Those all got placed by hand, so this is what actually takes up the space
        ImGui.SetCursorScreenPos(pos);
        ImGui.Dummy(new Vector2(width, height));
    }

    private static void DrawSwitch(uint missionId, ushort recipeId, ArtisanSettings settings, Vector2 pos, Vector2 size)
    {
        var scale = ImGuiHelpers.GlobalScale;
        var draw = ImGui.GetWindowDrawList();
        var globalWidth = ImGui.CalcTextSize("Global").X + 12f * scale;

        draw.AddRectFilled(pos, pos + size, ImGui.GetColorU32(ImGuiCol.FrameBg), 4f * scale);
        if (Part("Global", pos, new Vector2(globalWidth, size.Y), settings.UseGlobal, GlobalColor, "Uses the craft settings from your character settings") && !settings.UseGlobal)
        {
            settings.UseGlobal = true;
            if (OpenItems.TryGetValue(missionId, out var open) && open == recipeId)
                OpenItems.Remove(missionId);
            C.Save();
        }
        if (Part("Custom", pos + new Vector2(globalWidth, 0), new Vector2(size.X - globalWidth, size.Y), !settings.UseGlobal, CustomColor, "Uses its own settings, just for this item") && settings.UseGlobal)
        {
            settings.UseGlobal = false;
            OpenItems[missionId] = recipeId;
            C.Save();
        }

        bool Part(string label, Vector2 partPos, Vector2 partSize, bool on, Vector4 color, string tooltip)
        {
            ImGui.SetCursorScreenPos(partPos);
            var clicked = ImGui.InvisibleButton($"##{label}", partSize);
            var hovered = ImGui.IsItemHovered();
            if (hovered)
                ImGui.SetTooltip(tooltip);

            if (on || hovered)
                draw.AddRectFilled(partPos, partPos + partSize, ImGui.GetColorU32(on ? color : color with { W = 0.35f }), 4f * scale);
            draw.AddText(partPos + (partSize - ImGui.CalcTextSize(label)) * 0.5f, ImGui.GetColorU32(on ? ImGuiCol.Text : ImGuiCol.TextDisabled), label);
            return clicked;
        }
    }

    private static void ItemTooltip(CosmicInfo.MissionEntry mission, ushort recipeId, CosmicInfo.CraftItem craft, bool custom)
    {
        using var tooltip = ImRaii.Tooltip();
        ImGui.TextUnformatted(craft.ItemName);
        if (craft.ExpertCraft)
            ImGui.TextColored(ExpertColor, "Expert Craft");
        ImGui.TextUnformatted(mission.MainCrafts.ContainsKey(recipeId)
            ? $"Main item, needs {craft.RequiredAmount}"
            : $"Pre-craft, {craft.RequiredAmount} for each craft of the main item");
        ImGui.TextUnformatted(RecipeText(craft));
        ImGui.TextDisabled($"Key / RecipeId: {recipeId}\nItemID: {craft.ItemId}");
        if (custom)
            ImGui.TextDisabled("Click to open or close its settings");
    }

    private static string RecipeText(CosmicInfo.CraftItem craft)
        => $"Durability {craft.RecipeInfo.Durability:N0}, progress {craft.RecipeInfo.Progress:N0}, quality {craft.RecipeInfo.Quality:N0}";

    /// <summary>Everything that isn't on default</summary>
    private static string Summary(CosmicInfo.MissionEntry mission, ArtisanSettings settings)
    {
        // Solver + skills only work with artisan, so craft pivot doesn't get to see those
        var usingArtisan = !CraftHandler.UsingCraftPivot;
        List<string> changed = new();
        if (usingArtisan && settings.ArtisanSolverType != ArtisanCraftType.Default)
        {
            changed.Add(settings.ArtisanSolverType switch
            {
                ArtisanCraftType.ProgressOnly => "Progress only",
                ArtisanCraftType.Macro => settings.MacroName.Length > 0 ? $"Macro ({settings.MacroName})" : "Macro (none picked)",
                _ => settings.ArtisanSolverType.ToString(),
            });
        }
        if (settings.FoodId != 0)
            changed.Add("food");
        if (settings.PotionId != 0)
            changed.Add("potion");
        if (settings.ManualId != 0)
            changed.Add("manual");
        if (settings.SquadronManualId != 0)
            changed.Add("squadron manual");
        if (usingArtisan && mission.TemporaryAction.ActionId != 0 && settings.SkillUsageAmount != -1)
            changed.Add($"{settings.SkillUsageAmount} skill use{(settings.SkillUsageAmount == 1 ? "" : "s")}");
        if (usingArtisan && mission.TemporaryAction.ActionId == MaterialMiracle && settings.MinStepsForMiracle != -1)
            changed.Add($"miracle after {settings.MinStepsForMiracle} steps");

        if (changed.Count == 0)
            return "All on default";

        var text = string.Join(", ", changed);
        return char.ToUpperInvariant(text[0]) + text[1..];
    }

    private static string Fit(string text, float width)
    {
        if (ImGui.CalcTextSize(text).X <= width)
            return text;

        var length = text.Length;
        while (length > 1 && ImGui.CalcTextSize($"{text[..length].TrimEnd()}...").X > width)
            length--;
        return $"{text[..length].TrimEnd()}...";
    }

    #endregion

    #region Opened settings

    private static void DrawSettings(CosmicInfo.MissionEntry mission, uint missionId, MissionSettings config, List<KeyValuePair<ushort, CosmicInfo.CraftItem>> items,
        ushort recipeId, CosmicInfo.CraftItem craft, ArtisanSettings settings, float width)
    {
        using (ImRaii.TextWrapPos(ImGui.GetCursorPosX() + width))
            ImGui.TextDisabled(RecipeText(craft));

        var usingPivot = CraftHandler.UsingCraftPivot;
        var supportedArtisan = usingPivot || P.Artisan.UpdatedArtisan(); // Only here to hide what an older Artisan can't do
        var skill = mission.TemporaryAction;

        // Craft pivot does its own thing for the solver + skills, so there's no point in showing those
        var hasSkill = !usingPivot && supportedArtisan && skill.ActionId != 0;

        List<(string Label, Action Draw)> cells = new();
        if (!usingPivot)
            cells.Add(("Solver", () => SolverCombo(craft, settings)));
        if (supportedArtisan)
        {
            cells.Add(("Food", () => ItemCombo("##Food", ConsumableInfo.CrafterFood, settings.FoodId, true, (item, hq) => (settings.FoodId, settings.FoodHQ) = (item, hq))));
            cells.Add(("Potion", () => ItemCombo("##Potion", ConsumableInfo.Pots, settings.PotionId, true, (item, hq) => (settings.PotionId, settings.PotionHQ) = (item, hq))));
            cells.Add(("Manual", () => ItemCombo("##Manual", ConsumableInfo.Manuals, settings.ManualId, false, (item, _) => settings.ManualId = item)));
        }
        cells.Add(("Squadron manual", () => ItemCombo("##Squadron", ConsumableInfo.SquadronManuals, settings.SquadronManualId, false, (item, _) => settings.SquadronManualId = item)));
        if (hasSkill)
        {
            cells.Add(($"{skill.Name} uses", () => Slider("##MaxSkillUsage", settings.SkillUsageAmount, (int)skill.UseAmount, x => settings.SkillUsageAmount = x,
                "The most times it'll use the skill that this mission gives you")));
            if (skill.ActionId == MaterialMiracle)
            {
                cells.Add(("Miracle steps", () => Slider("##MinMiracleSteps", settings.MinStepsForMiracle, 20, x => settings.MinStepsForMiracle = x,
                    "Use after this many steps")));
            }
        }

        var gap = 8f * ImGuiHelpers.GlobalScale;
        var perRow = width >= 320f * ImGuiHelpers.GlobalScale ? 2 : 1;
        var cellWidth = (width - gap * (perRow - 1)) / perRow;
        for (var i = 0; i < cells.Count; i++)
        {
            if (i % perRow != 0)
                ImGui.SameLine(0, gap);
            Cell(cells[i].Label, cellWidth, cells[i].Draw);

            // Right under the solver
            if (!usingPivot && i == perRow - 1 && settings.ArtisanSolverType == ArtisanCraftType.Macro)
                Cell("Macro", width, () => MacroCombo(settings));
        }

#if DEBUG
        if (hasSkill && ImGui.Button("Test Apply"))
            TestApply(recipeId, craft, settings);
#endif

        if (items.Count > 1)
        {
            if (ImGui.Button("Copy to the other items"))
                CopyToOthers(missionId, config, items, recipeId, settings);
            if (ImGui.IsItemHovered())
                ImGui.SetTooltip(usingPivot
                    ? "Puts these same settings on the other items in this mission"
                    : "Puts these same settings on the other items in this mission.\nIf one of them can't use this solver, then its solver goes to default");
            DrawResult(missionId, false);
        }
    }

    private static void Cell(string label, float width, Action draw)
    {
        using var group = ImRaii.Group();
        var shown = Fit(label, width);
        ImGui.TextDisabled(shown);
        if (shown != label && ImGui.IsItemHovered())
            ImGui.SetTooltip(label);
        ImGui.SetNextItemWidth(width);
        draw();
    }

    private static string SolverName(ArtisanCraftType type) => type switch
    {
        ArtisanCraftType.Default => "Default",
        ArtisanCraftType.Raphael => "Raphael Solver",
        ArtisanCraftType.ProgressOnly => "Progress Only Solver",
        ArtisanCraftType.Standard => "Standard Solver",
        ArtisanCraftType.Expert => "Expert Recipe Solver",
        ArtisanCraftType.Macro => "Artisan Macro",
        _ => "Unknown"
    };

    private static List<ArtisanCraftType> SolversFor(CosmicInfo.CraftItem craft) => craft.ExpertCraft ? ExpertSolvers : StandardSolvers;

    private static void SolverCombo(CosmicInfo.CraftItem craft, ArtisanSettings settings)
    {
        using var combo = ImRaii.Combo("##Solver", SolverName(settings.ArtisanSolverType));
        if (!combo.Success)
            return;

        foreach (var type in SolversFor(craft))
        {
            var selected = settings.ArtisanSolverType == type;
            if (ImGui.Selectable(SolverName(type), selected))
            {
                settings.ArtisanSolverType = type;
                C.Save();
            }
            if (selected)
                ImGui.SetItemDefaultFocus();
        }
    }

    private static void MacroCombo(ArtisanSettings settings)
    {
        using var combo = ImRaii.Combo("##MacroName", settings.MacroName, ImGuiComboFlags.HeightLargest);
        if (!combo.Success)
            return;

        var name = settings.MacroName;
        ImGui.SetNextItemWidth(200f * ImGuiHelpers.GlobalScale);
        if (ImGui.InputText("Macro Name", ref name))
        {
            settings.MacroName = name;
            C.SaveDebounced();
        }

        ImGui.Separator();
        if (ImGui.Button("Refresh Artisan Macros"))
            ArtisanMacros = P.Artisan.MacroList();
        if (ArtisanMacros.Count == 0)
            return;

        var height = ImGui.GetTextLineHeightWithSpacing() * 5 + ImGui.GetStyle().FramePadding.Y * 2;
        using var list = ImRaii.Child("Macro List: Child", new Vector2(ImGui.GetContentRegionAvail().X, height));
        if (!list.Success)
            return;

        foreach (var macro in ArtisanMacros)
        {
            var selected = settings.MacroName == macro.Name;
            if (ImGui.Selectable($"[{macro.Id}] - {macro.Name}##{macro.Id}", selected))
            {
                settings.MacroName = macro.Name;
                C.Save();
            }
            if (selected)
                ImGui.SetItemDefaultFocus();
        }
    }

    /// <summary>Default + whatever you have in your bags</summary>
    private static void ItemCombo(string id, (uint Id, string Name)[] items, uint current, bool hasHq, Action<uint, bool> set)
    {
        var label = "Default";
        var ranOut = false;
        if (current != 0)
        {
            var name = items.FirstOrDefault(x => x.Id == current).Name ?? MissionData.ItemName(current);
            var (nq, hq) = Owned(current, hasHq);
            ranOut = nq == 0 && hq == 0;
            label = ranOut ? $"{name} (x0)" : ItemLabel(name, nq, hq);
        }

        var normalText = ImGui.GetStyle().Colors[(int)ImGuiCol.Text];
        using (ImRaii.PushColor(ImGuiCol.Text, MissionUi.Orange, ranOut))
        {
            using var combo = ImRaii.Combo(id, label);
            if (combo.Success)
            {
                // The orange is only for the box itself, not everything in the list
                using var normal = ImRaii.PushColor(ImGuiCol.Text, normalText, ranOut);
                if (ImGui.Selectable("Default", current == 0))
                {
                    set(0, false);
                    C.Save();
                }
                if (current == 0)
                    ImGui.SetItemDefaultFocus();
                ImGui.Separator();

                foreach (var item in items)
                {
                    var (nq, hq) = Owned(item.Id, hasHq);
                    if (nq == 0 && hq == 0)
                        continue;

                    var selected = current == item.Id;
                    if (ImGui.Selectable($"{ItemLabel(item.Name, nq, hq)}###{item.Id}", selected))
                    {
                        set(item.Id, hq > 0);
                        C.Save();
                    }
                    if (selected)
                        ImGui.SetItemDefaultFocus();
                }
                return;
            }
        }

        // These can get cut off, so this is the full thing
        if (!ImGui.IsItemHovered())
            return;
        if (current != 0)
            ImGui.SetTooltip(ranOut ? $"{label}\nYou're out of these" : label);
        else if (CraftHandler.UsingCraftPivot)
            ImGui.SetTooltip("Goes by what you have set in Craft Pivot");
    }

    private static (int Nq, int Hq) Owned(uint itemId, bool hasHq)
    {
        PlayerHelper.GetItemCount(itemId, out var nq, includeHq: false, includeNq: true);
        var hq = 0;
        if (hasHq)
            PlayerHelper.GetItemCount(itemId, out hq, includeHq: true, includeNq: false);
        return (nq, hq);
    }

    private static string ItemLabel(string name, int nq, int hq)
    {
        List<string> parts = new();
        if (hq > 0)
            parts.Add($"{(char)0xE03C} {name} [x{hq}]");
        if (nq > 0)
            parts.Add($"{name} [x{nq}]");
        return string.Join(" / ", parts);
    }

    private static void Slider(string id, int value, int max, Action<int> set, string tooltip)
    {
        if (ImGui.SliderInt(id, ref value, -1, max, value == -1 ? "Default" : $"{value}"))
        {
            set(value);
            C.SaveDebounced();
        }
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip(tooltip);
    }

    #endregion

    #region Copying

    private static void CopyTo(ArtisanSettings settings, MissionSettings config, ushort recipeId, CosmicInfo.CraftItem craft)
    {
        if (!config.CraftSettings.TryGetValue(recipeId, out var target))
            config.CraftSettings[recipeId] = target = new();

        target.UseGlobal = settings.UseGlobal;
        target.FoodId = settings.FoodId;
        target.FoodHQ = settings.FoodHQ;
        target.PotionId = settings.PotionId;
        target.PotionHQ = settings.PotionHQ;
        target.ManualId = settings.ManualId;
        target.SquadronManualId = settings.SquadronManualId;

        // The rest is hidden with craft pivot, so don't go changing stuff that you can't even see
        if (CraftHandler.UsingCraftPivot)
            return;

        // Expert crafts have different solvers than the normal ones
        target.ArtisanSolverType = SolversFor(craft).Contains(settings.ArtisanSolverType) ? settings.ArtisanSolverType : ArtisanCraftType.Default;
        target.MacroName = settings.MacroName;
        target.SkillUsageAmount = settings.SkillUsageAmount;
        target.MinStepsForMiracle = settings.MinStepsForMiracle;
        target.ExpertProfileId = settings.ExpertProfileId;
    }

    private static void CopyToOthers(uint missionId, MissionSettings config, List<KeyValuePair<ushort, CosmicInfo.CraftItem>> items, ushort from, ArtisanSettings settings)
    {
        var copied = 0;
        foreach (var (recipeId, craft) in items)
        {
            if (recipeId == from)
                continue;
            CopyTo(settings, config, recipeId, craft);
            copied++;
        }
        C.Save();
        ShowResult(missionId, false, $"Copied to {Count(copied, "item")}");
    }

    private static void DrawApplyToSimilar(CosmicInfo.MissionEntry mission, uint missionId, MissionSettings config)
    {
        var holdingShift = ImGui.IsKeyDown(ImGuiKey.LeftShift) || ImGui.IsKeyDown(ImGuiKey.RightShift);
        using (ImRaii.Disabled(!holdingShift))
        {
            if (ImGui.Button(ApplyLabel))
                ApplyToSimilar(mission, missionId, config);
        }
        if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            ImGui.SetTooltip("Copies these settings to every other mission that has an item with the same durability, progress and quality.\nIt replaces what those items are set to right now.\n\nHold shift to click it");
    }

    private static void ApplyToSimilar(CosmicInfo.MissionEntry mission, uint missionId, MissionSettings config)
    {
        static (int, int, int) Key(CosmicInfo.CraftItem craft) => (craft.RecipeInfo.Durability, craft.RecipeInfo.Progress, craft.RecipeInfo.Quality);

        var settings = new Dictionary<(int, int, int), ArtisanSettings>();
        foreach (var (recipeId, craft) in mission.MainCrafts.Concat(mission.PreCrafts))
        {
            if (config.CraftSettings.TryGetValue(recipeId, out var recipe))
                settings[Key(craft)] = recipe;
        }

        var missions = 0;
        var crafts = 0;
        foreach (var (otherId, other) in CosmicInfo.Missions)
        {
            if (otherId == missionId || !other.Attributes.HasFlag(MissionAttributes.Craft))
                continue;

            var matches = other.MainCrafts.Concat(other.PreCrafts).Where(x => settings.ContainsKey(Key(x.Value))).ToList();
            if (matches.Count == 0)
                continue;

            if (!C.MissionConfig.TryGetValue(otherId, out var target))
                C.MissionConfig[otherId] = target = new();
            foreach (var (recipeId, craft) in matches)
                CopyTo(settings[Key(craft)], target, recipeId, craft);

            missions++;
            crafts += matches.Count;
        }

        C.Save();
        ShowResult(missionId, true, missions == 0 ? "There's no similar missions" : $"Applied to {Count(missions, "mission")}, {Count(crafts, "item")}");
        IceLogging.Info($"Amount of missions applied to: {missions}\n" +
            $"Total amount of crafts applied to: {crafts}\n" +
            $"Amount of recipies that the mission had: {settings.Count}\n" +
            $"From Mission: {missionId}");
    }

    private static string Count(int amount, string name) => $"{amount:N0} {name}{(amount == 1 ? "" : "s")}";

    private static void ShowResult(uint missionId, bool similar, string text) => Result = (missionId, similar, text, Environment.TickCount64 + 6000);

    private static void DrawResult(uint missionId, bool similar, bool sameLine = true)
    {
        if (Result.MissionId != missionId || Result.Similar != similar || Environment.TickCount64 > Result.Until)
            return;

        if (sameLine)
            MissionUi.NextItem(ImGui.CalcTextSize(Result.Text).X);
        ImGui.AlignTextToFramePadding();
        ImGui.TextColored(MissionUi.Green, Result.Text);
    }

    #endregion

#if DEBUG
    private static void TestApply(ushort key, CosmicInfo.CraftItem craft, ArtisanSettings recipeConfig)
    {
        var useAmount = recipeConfig.SkillUsageAmount;
        var miracleSteps = recipeConfig.MinStepsForMiracle;
        IceLogging.Verbose($"Was Expert: {craft.ExpertCraft}", "Test Apply Skills");
        if (craft.ExpertCraft)
        {
            if (recipeConfig.SkillUsageAmount != -1)
            {
                P.Artisan.ChangeExpertMaxSteadyUses(key, (uint)useAmount, true);
                P.Artisan.ChangeExpertMaxMaterialMiracleUses(key, (uint)useAmount, true);
            }
            else
            {
                P.Artisan.SetTempExpertMaxSteadyUsesBackToNormal(key);
                P.Artisan.SetTempExpertMaxMaterialMiracleUsesBackToNormal(key);
            }

            if (miracleSteps != -1)
                P.Artisan.ChangeExpertMinimumStepsBeforeMiracle(key, (uint)miracleSteps, true);
            else
                P.Artisan.SetTempExpertMinimumStepsBeforeMiracleBackToNormal(key);
        }
        else
        {
            if (useAmount != -1)
                P.Artisan.ChangeStandardMaxMaterialMiracleUses((uint)useAmount, true);
            else
                P.Artisan.SetTempStandardMaxMaterialMiracleUsesBackToNormal();

            if (miracleSteps != -1)
                P.Artisan.ChangeStandardMinimumStepsBeforeMiracle((uint)miracleSteps, true);
            else
                P.Artisan.SetTempStandardMinimumStepsBeforeMiracleBackToNormal();
        }
    }
#endif
}
