using ChillCore.Gui;
using Dalamud.Interface;
using Dalamud.Interface.Textures.TextureWraps;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using ICE.Utilities.Cosmic_Helper;
using ICE.Utilities.GatheringHelper;
using ICE.Utility_Ex;
using System.Collections.Generic;
using System.Reflection;
using static ICE.ConfigFiles.Config;

namespace ICE.Ui.MainUi.MissionPages;

/// <summary>What the right side of a row shows. Pills = the tool xp ones, those go in front of the text. The goal goes in front of the text if there is one</summary>
/// <param name="XpNeeds">If this is set, the kinds of tool xp that aren't needed get faded out</param>
/// <param name="Planet">Shows the icon of this planet in front of the name, for the ones that aren't on yours. 0 = nothing</param>
/// <param name="Tags">Short labels that go right after the name</param>
internal sealed record RowValue(string Text, Vector4? Color = null, List<KeyValuePair<int, int>>? Pills = null, string Goal = "", Dictionary<int, float>? XpNeeds = null, uint Planet = 0, List<string>? Tags = null)
{
    public static readonly RowValue Empty = new(string.Empty);
}

/// <summary>The button in front of a row. Remove is for lists that only have added missions in them</summary>
internal enum RowButton { Add, Remove, None }

/// <summary>The pieces that the mission pages share: the rows, the xp pills, and the small layout helpers</summary>
internal static class MissionUi
{
    public static readonly Vector4 Green = new(0.50f, 0.88f, 0.63f, 1f);
    public static readonly Vector4 Orange = new(0.94f, 0.75f, 0.48f, 1f);
    public static readonly Vector4 Red = new(0.95f, 0.45f, 0.45f, 1f);
    public static readonly Vector4 BoardColor = new(0.55f, 0.80f, 1f, 1f);

    private static readonly Vector2 GoldIconMin = new(0.2347f, 0.3500f);
    private static readonly Vector2 GoldIconMax = new(0.2959f, 0.6500f);

    #region Rows

    /// <summary>
    /// [add] [type] [done?] [class] name [on the board] ... value <br></br>
    /// Only the add button and the row itself are real items. The rest is painted on top so the entire row stays clickable
    /// </summary>
    /// <returns>True if the row got clicked on (not the add button)</returns>
    public static bool DrawRow(MissionRow row, RowValue value, bool selected, float height, RowButton button = RowButton.Add)
    {
        using var id = ImRaii.PushId((int)row.Id);

        var scale = ImGuiHelpers.GlobalScale;
        var info = row.Info;

        if (button != RowButton.None)
        {
            AddButton(row.Id, height, button == RowButton.Remove);
            ImGui.SameLine(0, 4f * scale);
        }

        var min = ImGui.GetCursorScreenPos();
        var width = ImGui.GetContentRegionAvail().X;
        var max = min + new Vector2(width, height);

        var clicked = ImGui.Selectable("##row", selected, ImGuiSelectableFlags.None, new Vector2(width, height));
        var hovered = ImGui.IsItemHovered();
        DrawRowMenu(row);

        var draw = ImGui.GetWindowDrawList();
        var textY = min.Y + (height - ImGui.GetTextLineHeight()) * 0.5f;
        var iconSize = new Vector2(height - 4f * scale);
        var iconY = min.Y + 2f * scale;
        var gap = 4f * scale;
        var x = min.X;

        PaintTypeIcon(draw, info, new Vector2(x, iconY), iconSize);
        x += iconSize.X + gap;

        // Always takes up the space, that way the names line up
        PaintStatus(draw, info.CompletionStatus, new Vector2(x, iconY), iconSize);
        x += iconSize.X + gap;

        foreach (var job in info.Jobs)
        {
            if (CosmicHelper.ClassInfoDict.TryGetValue(job, out var jobInfo))
                draw.AddImage(jobInfo.JobIcon.GetWrapOrEmpty().Handle, new Vector2(x, iconY), new Vector2(x, iconY) + iconSize);
            x += iconSize.X + 2f * scale;
        }
        if (MoonRegistery.TryGetMoon(value.Planet, out var planet))
        {
            var texture = Svc.Texture.GetFromManifestResource(Assembly.GetExecutingAssembly(), planet.IconResource).GetWrapOrEmpty();
            draw.AddImage(texture.Handle, new Vector2(x, iconY), new Vector2(x, iconY) + iconSize);
            x += iconSize.X + 2f * scale;
        }
        x += gap;

        // Right side, whatever you're sorting by
        var right = max.X - 4f * scale;
        if (value.Text.Length > 0)
        {
            right -= ImGui.CalcTextSize(value.Text).X;
            draw.AddText(new Vector2(right, textY), ImGui.GetColorU32(value.Color ?? ImGui.GetStyle().Colors[(int)ImGuiCol.TextDisabled]), value.Text);
        }
        if (value.Pills is { } pills)
        {
            if (value.Text.Length > 0)
                right -= 8f * scale;
            for (var i = pills.Count - 1; i >= 0; i--)
            {
                var size = PillSize(pills[i].Key, pills[i].Value);
                right -= size.X;
                PaintPill(draw, new Vector2(right, min.Y + (height - size.Y) * 0.5f), pills[i].Key, pills[i].Value, value.XpNeeds is { } needs && needs.GetValueOrDefault(pills[i].Key) <= 0);
                right -= 3f * scale;
            }
        }
        if (value.Goal.Length > 0)
        {
            right -= ImGui.CalcTextSize(value.Goal).X + (value.Text.Length > 0 ? 10f * scale : 0f);
            draw.AddText(new Vector2(right, textY), ImGui.GetColorU32(ImGuiCol.TextDisabled), value.Goal);
        }
        right -= 8f * scale;

        // On the board icon goes right after the name, and the name gets cut off if there's no room for both
        var onBoard = MissionData.IsOnBoard(row.Id);
        var eyeWidth = onBoard ? IconWidth(FontAwesomeIcon.Eye) + gap : 0f;
        var nameWidth = ImGui.CalcTextSize(info.Name).X;

        // Tags get left out if they'd take up all of the room for the name, they're in the tooltip too
        var tags = value.Tags ?? [];
        var tagWidth = tags.Sum(TagWidth);
        var showTags = tags.Count > 0 && right - eyeWidth - tagWidth - x >= MathF.Min(nameWidth, 90f * scale);
        var nameRight = MathF.Max(x, right - eyeWidth - (showTags ? tagWidth : 0f));
        var running = CosmicHelper.CurrentLunarMission == row.Id;

        draw.PushClipRect(new Vector2(x, min.Y), new Vector2(nameRight, max.Y), true);
        draw.AddText(new Vector2(x, textY), running ? ImGui.GetColorU32(Green) : ImGui.GetColorU32(ImGuiCol.Text), info.Name);
        draw.PopClipRect();

        if (onBoard)
        {
            var eyeX = MathF.Min(x + nameWidth, nameRight) + gap;
            PaintIcon(draw, FontAwesomeIcon.Eye, new Vector2(eyeX, textY), BoardColor);
        }
        if (showTags)
        {
            var tagX = MathF.Min(x + nameWidth, nameRight) + eyeWidth;
            foreach (var tag in tags)
            {
                PaintTag(draw, new Vector2(tagX + gap, min.Y + 2f * scale), height - 4f * scale, tag);
                tagX += TagWidth(tag);
            }
        }

        if (hovered)
        {
            using var tooltip = ImRaii.Tooltip();
            ImGui.TextUnformatted(info.Name);
            if (value.Planet != 0)
                ImGui.TextDisabled($"On {MoonRegistery.GetDisplayName(value.Planet)}");
            if (running)
                ImGui.TextColored(Green, "You're on this one right now");
            else if (onBoard)
                ImGui.TextColored(BoardColor, "On your mission board right now");
            if (tags.Count > 0)
                ImGui.TextColored(Orange, string.Join(", ", tags));
        }

        return clicked;
    }

    // With the space in front of it
    private static float TagWidth(string tag) => ImGui.CalcTextSize(tag).X + 14f * ImGuiHelpers.GlobalScale;

    private static void PaintTag(ImDrawListPtr draw, Vector2 pos, float height, string tag)
    {
        var scale = ImGuiHelpers.GlobalScale;
        var size = new Vector2(ImGui.CalcTextSize(tag).X + 10f * scale, height);
        draw.AddRectFilled(pos, pos + size, ImGui.GetColorU32(Orange with { W = 0.18f }), 4f * scale);
        draw.AddText(pos + new Vector2(5f * scale, (height - ImGui.GetTextLineHeight()) * 0.5f), ImGui.GetColorU32(Orange), tag);
    }

    public static string ClassNames(MissionRate rate) => rate.From.Count > 2 ? $"{rate.From.Count} classes" : string.Join(" + ", rate.From.Select(CosmicHelper.GetJobName));

    /// <summary>The turnin that a number is for + where it came from</summary>
    public static string RateText(MissionRate rate)
    {
        var tier = rate.Tier switch
        {
            _ when !rate.KnownTier => "",
            TurninState.SequenceGold => "Gold sequence, ",
            TurninState.Bronze or TurninState.Silver or TurninState.Gold => $"{rate.Tier}, ",
            _ => "",
        };
        var source = rate.Source switch
        {
            TimeSource.Own => "yours",
            TimeSource.SameType => rate.Estimate ? "MIN/BTN twin" : $"same type, {ClassNames(rate)}",
            TimeSource.Shared => "imported",
            TimeSource.BuiltIn => "built in",
            _ => "notes",
        };
        return $"{tier}{source}{(rate.Runs > 0 ? $" ({rate.Runs})" : "")}";
    }

    private static void AddButton(uint missionId, float height, bool removeButton)
    {
        var added = MissionData.IsAdded(missionId);
        if (AddButton("##add", height, added, removeButton ? "Remove from your missions" : added ? "Added, click to remove it" : "Add to your missions", removeButton))
            MissionData.SetAdded(missionId, !added);
    }

    /// <summary>Only the button itself, you need to add/remove it yourself</summary>
    public static bool AddButton(string id, float height, bool added, string tooltip, bool removeButton = false)
    {
        var pos = ImGui.GetCursorScreenPos();
        var size = new Vector2(height);
        var clicked = ImGui.InvisibleButton(id, size);

        var hovered = ImGui.IsItemHovered();
        if (hovered)
            ImGui.SetTooltip(tooltip);

        var draw = ImGui.GetWindowDrawList();
        var rounding = ImGui.GetStyle().FrameRounding;
        var color = removeButton && hovered ? Red : added && !removeButton ? Green : ImGui.GetStyle().Colors[(int)ImGuiCol.TextDisabled];
        var inset = new Vector2(2f * ImGuiHelpers.GlobalScale);

        if ((added && !removeButton) || hovered)
            draw.AddRectFilled(pos + inset, pos + size - inset, ImGui.GetColorU32(color with { W = hovered ? 0.35f : 0.20f }), rounding);
        draw.AddRect(pos + inset, pos + size - inset, ImGui.GetColorU32(color with { W = 0.6f }), rounding);

        var icon = removeButton ? FontAwesomeIcon.Times : added ? FontAwesomeIcon.Check : FontAwesomeIcon.Plus;
        PaintIconCentered(draw, icon, pos, size, added || hovered ? color : ImGui.GetStyle().Colors[(int)ImGuiCol.Text]);
        return clicked;
    }

    private static void DrawRowMenu(MissionRow row)
    {
        using var popup = ImRaii.ContextPopupItem("##rowMenu");
        if (!popup.Success)
            return;

        ImGui.TextDisabled(row.Info.Name);
        ImGui.Separator();

        var added = MissionData.IsAdded(row.Id);
        if (ImGui.MenuItem(added ? "Remove from your missions" : "Add to your missions"))
            MissionData.SetAdded(row.Id, !added);
        if (HasMapSpot(row.Info) && ImGui.MenuItem("Show on map"))
            ShowOnMap(row.Info);
        if (ImGui.MenuItem("Copy name"))
            ImGui.SetClipboardText(row.Info.Name);
    }

    #endregion

    #region Icons

    /// <summary>Red alert/weather picture, clock, sequence list, or just the letter of the rank</summary>
    public static void PaintTypeIcon(ImDrawListPtr draw, CosmicInfo.MissionEntry info, Vector2 pos, Vector2 size)
    {
        IDalamudTextureWrap? texture = null;
        if (info.IsCritical)
            texture = Svc.Texture.GetFromManifestResource(Assembly.GetExecutingAssembly(), "ICE.Resources.Red_Alert.png").GetWrapOrEmpty();
        else if (info.IsWeather && CosmicHelper.WeatherIconDict.TryGetValue(info.Weather, out var weather))
            texture = weather.GetWrapOrEmpty();

        var color = ImGui.GetStyle().Colors[(int)ImGuiCol.Text];
        if (texture != null)
        {
            draw.AddImage(texture.Handle, pos, pos + size);
        }
        else if (info.IsProvisional)
        {
            var icon = info.IsWeather ? FontAwesomeIcon.Cloud : info.IsTimed ? FontAwesomeIcon.Clock : FontAwesomeIcon.ListOl;
            PaintIconCentered(draw, icon, pos, size, color);
        }
        else
        {
            var letter = info.IsMaster ? "M" : RankLetter(info);
            draw.AddText(pos + (size - ImGui.CalcTextSize(letter)) * 0.5f, ImGui.GetColorU32(color), letter);
        }
    }

    private static void PaintStatus(ImDrawListPtr draw, CosmicHelper.Status status, Vector2 pos, Vector2 size)
    {
        if (status == CosmicHelper.Status.Gold)
        {
            if (Svc.Texture.GetFromGame("ui/uld/WKSMission_hr1.tex").TryGetWrap(out var wrap, out _))
                draw.AddImage(wrap.Handle, pos, pos + size, GoldIconMin, GoldIconMax);
        }
        else if (status == CosmicHelper.Status.Completed)
        {
            PaintIconCentered(draw, FontAwesomeIcon.Check, pos, size, Green);
        }
    }

    private static string RankLetter(CosmicInfo.MissionEntry info) => info.Rank switch
    {
        5 or 4 => "A",
        3 => "B",
        2 => "C",
        1 => "D",
        _ => "?",
    };

    public static string TypeName(CosmicInfo.MissionEntry info)
    {
        if (info.IsCritical) return "Red Alert";
        if (info.IsWeather) return "Weather";
        if (info.IsTimed) return "Timed";
        if (info.IsSequence) return "Sequence";
        if (info.IsMaster) return "Master";
        return $"{RankLetter(info)} Rank";
    }

    /// <summary>If there's a goal to pick at all, some of them just turn in by themselves</summary>
    public static bool HasGoal(CosmicInfo.MissionEntry info)
        => !info.IsCritical && !info.Attributes.HasFlag(MissionAttributes.Score_TimeRemaining);

    public static string GoalName(CosmicInfo.MissionEntry info, MissionSettings config)
    {
        if (!HasGoal(info))
            return "Auto";
        if (!info.IsMaster)
            return config.TurninGoal.ToString();

        return config.TurninGoal switch
        {
            TurninState.TimeExpired => "Full timer",
            TurninState.Master_Score => $"{config.Master_Score:N0} score",
            TurninState.Master_Items => $"{config.Master_Items} crafts",
            _ => "ASAP",
        };
    }

    public static float IconWidth(FontAwesomeIcon icon)
    {
        using var font = ImRaii.PushFont(UiBuilder.IconFont);
        return ImGui.CalcTextSize(icon.ToIconString()).X;
    }

    private static void PaintIcon(ImDrawListPtr draw, FontAwesomeIcon icon, Vector2 pos, Vector4 color)
    {
        using var font = ImRaii.PushFont(UiBuilder.IconFont);
        draw.AddText(pos, ImGui.GetColorU32(color), icon.ToIconString());
    }

    public static void PaintIconCentered(ImDrawListPtr draw, FontAwesomeIcon icon, Vector2 pos, Vector2 size, Vector4 color)
    {
        using var font = ImRaii.PushFont(UiBuilder.IconFont);
        var text = icon.ToIconString();
        draw.AddText(pos + (size - ImGui.CalcTextSize(text)) * 0.5f, ImGui.GetColorU32(color), text);
    }

    #endregion

    #region Tool xp pills

    public static Vector4 PillColor(int tier) => tier switch
    {
        1 => new Vector4(0.9f, 0.8f, 0.1f, 0.8f), // I   - Yellow
        2 => new Vector4(0.9f, 0.5f, 0.1f, 0.8f), // II  - Orange
        3 => new Vector4(0.8f, 0.2f, 0.2f, 0.8f), // III - Red
        4 => new Vector4(0.6f, 0.2f, 0.8f, 0.8f), // IV  - Purple
        5 => new Vector4(0.2f, 0.4f, 0.9f, 0.8f), // V   - Blue
        6 => new Vector4(0.4f, 0.8f, 1.0f, 0.8f), // VI  - Light Blue
        7 => new Vector4(0.2f, 0.8f, 0.3f, 0.8f), // VII - Green
        _ => new Vector4(0.5f, 0.5f, 0.5f, 0.8f),
    };

    private static string PillText(int tier, int amount) => $"{CosmicHelper.ExpDictionary.GetValueOrDefault(tier, "?")}:{amount}";

    private static Vector2 PillSize(int tier, int amount)
        => ImGui.CalcTextSize(PillText(tier, amount)) + new Vector2(10, 2) * ImGuiHelpers.GlobalScale;

    private static void PaintPill(ImDrawListPtr draw, Vector2 pos, int tier, int amount, bool faded = false)
    {
        var alpha = faded ? 0.3f : 1f;
        var color = PillColor(tier);
        var size = PillSize(tier, amount);
        // White text on the bright ones (yellow, light blue, green) isn't readable
        var textColor = tier is 1 or 6 or 7 ? new Vector4(0.08f, 0.08f, 0.08f, 1f) : Vector4.One;

        draw.AddRectFilled(pos, pos + size, ImGui.GetColorU32(color with { W = color.W * alpha }), 4f * ImGuiHelpers.GlobalScale);
        draw.AddText(pos + new Vector2(5, 1) * ImGuiHelpers.GlobalScale, ImGui.GetColorU32(faded ? new Vector4(1f, 1f, 1f, 0.45f) : textColor), PillText(tier, amount));
    }

    /// <summary>Row of pills, wraps if there's no room</summary>
    /// <param name="sameLine">If the first one goes after whatever was drawn before it</param>
    public static void DrawPills(List<KeyValuePair<int, int>> xp, bool sameLine = false)
    {
        var first = !sameLine;
        foreach (var (tier, amount) in xp)
        {
            var size = PillSize(tier, amount);
            if (!first)
                NextItem(size.X);
            first = false;

            PaintPill(ImGui.GetWindowDrawList(), ImGui.GetCursorScreenPos(), tier, amount);
            ImGui.Dummy(size);
        }
    }

    /// <summary>One line with the tool xp that the class you're on still needs</summary>
    public static void DrawStillNeeded()
    {
        var className = CosmicHelper.GetJobName(MissionData.Who.Job);
        if (MissionData.StillNeeded is not { } needed)
        {
            ImGui.TextDisabled("Can't see your tool xp right now");
        }
        else if (needed.Count == 0)
        {
            ImGui.TextColored(Green, $"{className}: all maxed");
            ToolTooltip();
        }
        else
        {
            ImGui.TextDisabled(MissionData.Tool is { } tool ? $"{className} (stage {tool.Stage_Current} / 20) still needs" : $"{className} still needs");
            ToolTooltip();
            DrawPills(needed, true);
        }
        ImGui.Separator();
    }

    private static void ToolTooltip()
    {
        if (MissionData.Tool is not { } tool || !ImGui.IsItemHovered())
            return;

        using var tooltip = ImRaii.Tooltip();
        ImGui.TextUnformatted($"Tool stage {tool.Stage_Current} / 20");
        foreach (var exp in tool.CurrentExp.Values)
            ImGui.TextUnformatted($"{exp.Name}: {exp.Current:N0} / {exp.Needed:N0} (max {exp.Max:N0})");
    }

    public static List<KeyValuePair<int, int>> GetXp(CosmicInfo.MissionEntry info)
        => info.RewardInfo.RelicXpInfo.Where(x => x.Value > 0).OrderBy(x => x.Key).ToList();

    #endregion

    #region Time

    public static RowValue WindowValue(CosmicInfo.MissionEntry info)
    {
        var window = MissionData.GetWindow(info);
        if (!window.HasWindow)
            return RowValue.Empty;

        if (window.IsUp)
            return new(window.Remaining is { } left ? $"Up {FormatTime(left)}" : "Up", Green);
        if (window.Remaining is not { } wait)
            return new("Not soon");

        return new($"in {FormatTime(wait)}", wait.TotalMinutes < 15 ? Orange : null);
    }

    public static string FormatTime(TimeSpan time)
    {
        if (time < TimeSpan.Zero)
            time = TimeSpan.Zero;

        return time.TotalHours >= 1 ? $"{(int)time.TotalHours}h {time.Minutes:D2}m" : $"{time.Minutes}m {time.Seconds:D2}s";
    }

    #endregion

    #region Map

    public static bool HasMapSpot(CosmicInfo.MissionEntry info)
        => info.Attributes.HasFlag(MissionAttributes.Gather) || info.Attributes.HasFlag(MissionAttributes.Fish);

    public static void ShowOnMap(CosmicInfo.MissionEntry info)
        => Utils.SetGatheringRing(info.MapInfo.TerritoryId, (int)info.MapInfo.MapPosition.X, (int)info.MapInfo.MapPosition.Y, info.MapInfo.Radius, info.Name);

    public static bool HasRedAlertSpot(CosmicInfo.MissionEntry info) => GatheringUtil.CriticalSpots.ContainsKey(info.MapInfo.CriticalKey);

    public static void ShowRedAlertOnMap(CosmicInfo.MissionEntry info)
    {
        if (GatheringUtil.CriticalSpots.TryGetValue(info.MapInfo.CriticalKey, out var spot))
            Utils.SetGatheringRing(info.MapInfo.TerritoryId, spot.X, spot.Y, spot.Radius, $"Red Alert: {info.Name}", spot.IconId);
    }

    #endregion

    #region Layout

    // Only set while you're dragging it, the config gets it once you let go
    private static float? DragWidth;
    private static float DragOffset;
    private static bool JustReset;

    /// <summary>
    /// List on the left, details on the right, and you can drag the line between them. Both of the mission pages share the same width <br></br>
    /// If there's not enough room for both then the list goes on top
    /// </summary>
    /// <param name="listHeight">How much of the height the list gets when it's on top</param>
    public static void DrawSplit(Action<Vector2> list, Action details, float listHeight)
    {
        var scale = ImGuiHelpers.GlobalScale;
        var avail = ImGui.GetContentRegionAvail();

        if (avail.X < 620f * scale)
        {
            DragWidth = null;
            list(new Vector2(0, MathF.Max(160f * scale, avail.Y * listHeight)));
            details();
            return;
        }

        var gap = 8f * scale;
        var minWidth = 300f * scale;
        var maxWidth = avail.X - gap - minWidth;
        var wanted = DragWidth ?? (C.MissionList_Width > 0 ? C.MissionList_Width * scale : Math.Clamp(avail.X * 0.5f, minWidth, 600f * scale));

        // This doesn't touch what's saved, so making the window smaller and then bigger again gives you your width back
        var width = Math.Clamp(wanted, minWidth, maxWidth);

        list(new Vector2(width, 0));
        ImGui.SameLine(0, 0);
        DrawSplitter(new Vector2(gap, avail.Y), width, minWidth, maxWidth);
        ImGui.SameLine(0, 0);
        details();
    }

    private static void DrawSplitter(Vector2 size, float width, float minWidth, float maxWidth)
    {
        var scale = ImGuiHelpers.GlobalScale;
        var mouse = ImGui.GetMousePos().X;

        ImGui.InvisibleButton("##ListWidth", size);
        var hovered = ImGui.IsItemHovered();
        var active = ImGui.IsItemActive();
        var min = ImGui.GetItemRectMin();
        var max = ImGui.GetItemRectMax();

        if (ImGui.IsItemActivated())
        {
            DragOffset = mouse - width;
            DragWidth = null;
            JustReset = false;
        }

        if (hovered && ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left))
        {
            C.MissionList_Width = 0;
            C.SaveDebounced();
            DragWidth = null;
            JustReset = true; // You're still holding the button down here, so don't let that count as dragging it
        }
        else if (active && !JustReset && ImGui.IsMouseDragging(ImGuiMouseButton.Left))
        {
            DragWidth = Math.Clamp(mouse - DragOffset, minWidth, maxWidth);
        }
        else if (!active && DragWidth is { } dragged)
        {
            C.MissionList_Width = dragged / scale;
            C.SaveDebounced();
            DragWidth = null;
        }

        if (!hovered && !active)
            return;

        ImGui.SetMouseCursor(ImGuiMouseCursor.ResizeEw);
        var x = (min.X + max.X) * 0.5f;
        var color = active ? Theme_Colors.Accent : Theme_Colors.Accent with { W = 0.6f };
        ImGui.GetWindowDrawList().AddRectFilled(new Vector2(x - scale, min.Y), new Vector2(x + scale, max.Y), ImGui.GetColorU32(color), scale);
        if (!active)
            ImGui.SetTooltip("Drag to resize, double click to reset it");
    }

    /// <summary>Same line if the next item fits, otherwise it goes down to a new one</summary>
    public static void NextItem(float width)
    {
        var right = ImGui.GetWindowPos().X + ImGui.GetWindowContentRegionMax().X;
        if (ImGui.GetItemRectMax().X + ImGui.GetStyle().ItemSpacing.X + width <= right)
            ImGui.SameLine();
    }

    // Same size as ChillCore's IconToggle, so they all line up
    public static Vector2 IconSize => new(ImGui.GetFrameHeight() + 4f, ImGui.GetFrameHeight());

    public static bool IconToggle(FontAwesomeIcon icon, string name, string tooltip, bool on)
    {
        NextItem(IconSize.X);
        return IceGui.IconToggle(icon, name, on, $"{name}: {(on ? "ON" : "OFF")}\n{tooltip}");
    }

    /// <summary>Same look as the icon toggles, but with a short label next to it. Only draws the state, you need to flip it yourself</summary>
    /// <param name="newLine">For the first one in a row, the rest go next to each other until there's no room</param>
    public static bool LabelToggle(FontAwesomeIcon icon, string id, string label, string tooltip, bool on, bool newLine = false)
    {
        var scale = ImGuiHelpers.GlobalScale;
        var style = ImGui.GetStyle();
        var height = ImGui.GetFrameHeight();
        var size = new Vector2(height + ImGui.CalcTextSize(label).X + style.FramePadding.X * 2, height);

        if (!newLine)
            NextItem(size.X);
        var pos = ImGui.GetCursorScreenPos();
        var clicked = ImGui.InvisibleButton($"##{id}", size);
        var hovered = ImGui.IsItemHovered();
        if (hovered)
            ImGui.SetTooltip(tooltip);

        var background = !on ? ImGui.GetColorU32(ImGuiCol.Button, hovered ? 0.7f : 0.35f)
            : ImGui.IsItemActive() ? ImGui.GetColorU32(ImGuiCol.ButtonActive)
            : ImGui.GetColorU32(hovered ? ImGuiCol.ButtonHovered : ImGuiCol.Button);
        var border = on ? ImGui.GetColorU32(Theme_Colors.Accent) : ImGui.GetColorU32(ImGuiCol.Border);
        var color = style.Colors[(int)ImGuiCol.Text];
        if (!on)
            color.W *= hovered ? 0.8f : 0.45f;

        var draw = ImGui.GetWindowDrawList();
        draw.AddRectFilled(pos, pos + size, background, style.FrameRounding);
        draw.AddRect(pos, pos + size, border, style.FrameRounding, ImDrawFlags.None, (on ? 1.5f : 1f) * scale);
        PaintIconCentered(draw, icon, pos + new Vector2(style.FramePadding.X * 0.5f, 0), new Vector2(height), color);
        draw.AddText(pos + new Vector2(height + style.FramePadding.X, (height - ImGui.GetTextLineHeight()) * 0.5f), ImGui.GetColorU32(color), label);
        return clicked;
    }

    public static bool IconButton(FontAwesomeIcon icon, string name, string tooltip = "")
    {
        var clicked = IceGui.IconButton(icon, name, IconSize);
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip(tooltip.Length > 0 ? $"{name}\n{tooltip}" : name);
        return clicked;
    }

    /// <summary>Enough spaces in front of some text to leave room for painting an icon there</summary>
    public static string IconSpace()
        => new(' ', (int)MathF.Ceiling(ImGui.GetFrameHeight() / MathF.Max(1f, ImGui.CalcTextSize(" ").X)));

    /// <summary>A row of things that you can drag around to change the order. Drop one onto another and it takes that spot</summary>
    /// <param name="paint">Draws the item at (position, size), the background is there already</param>
    /// <returns>True if the order changed</returns>
    public static bool OrderStrip<T>(string id, List<T> list, Func<T, string> name, Func<T, float> width, Action<ImDrawListPtr, T, Vector2, Vector2> paint)
    {
        using var stripId = ImRaii.PushId(id);
        (int From, int To)? move = null;

        for (var i = 0; i < list.Count; i++)
        {
            using var itemId = ImRaii.PushId(i);
            var item = list[i];
            var size = new Vector2(width(item), ImGui.GetFrameHeight());

            NextItem(size.X);
            var pos = ImGui.GetCursorScreenPos();
            ImGui.InvisibleButton("##item", size);
            var hovered = ImGui.IsItemHovered();

            var draw = ImGui.GetWindowDrawList();
            draw.AddRectFilled(pos, pos + size, ImGui.GetColorU32(hovered ? ImGuiCol.ButtonHovered : ImGuiCol.Button), ImGui.GetStyle().FrameRounding);
            paint(draw, item, pos, size);

            if (hovered)
                ImGui.SetTooltip($"{i + 1}. {name(item)}\nDrag it onto another one to move it there");

            if (ImGui.BeginDragDropSource())
            {
                ImGuiDragDrop.SetDragDropPayload(id, $"{i}");
                ImGui.TextUnformatted(name(item));
                ImGui.EndDragDropSource();
            }
            if (ImGui.BeginDragDropTarget())
            {
                if (ImGuiDragDrop.AcceptDragDropPayload(id, out var payload) && int.TryParse(payload, out var from))
                    move = (from, i);
                ImGui.EndDragDropTarget();
            }
        }

        if (move is not { } change || change.From == change.To || change.From < 0 || change.From >= list.Count)
            return false;

        var moved = list[change.From];
        list.RemoveAt(change.From);
        list.Insert(change.To, moved);
        return true;
    }

    public static float ButtonWidth(string label) => ImGui.CalcTextSize(label).X + ImGui.GetStyle().FramePadding.X * 2;

    /// <summary>Toggle chip that wraps to the next line if it doesn't fit</summary>
    public static bool Chip(string label, ref bool value, string? tooltip = null)
    {
        NextItem(ImGui.CalcTextSize(label).X + 24f * ImGuiHelpers.GlobalScale);
        return IceGui.ToggleChip(label, ref value, tooltip);
    }

    public static void Section(string title)
    {
        ImGui.Spacing();
        ImGui.Separator();
        ImGui.Spacing();
        Theme_Colors.HeaderText(title);
    }

    #endregion
}
