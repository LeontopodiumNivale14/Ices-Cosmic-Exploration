using ChillCore.Gui;
using Dalamud.Interface;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using ICE.Utilities.Cosmic_Helper;
using ICE.Utilities.GatheringHelper;
using ICE.Utility_Ex;
using ICE.Utility_Ex.Sheets;
using System.Collections.Generic;
using static ICE.ConfigFiles.Config;

namespace ICE.Ui.MainUi.MissionPages;

/// <summary>Everything about one mission + the settings for it. Same panel no matter which page you're on</summary>
internal static class MissionDetails
{
    internal static readonly Vector4 BronzeColor = new(0.804f, 0.498f, 0.196f, 1f);
    internal static readonly Vector4 SilverColor = new(0.753f, 0.753f, 0.753f, 1f);
    internal static readonly Vector4 GoldColor = new(1f, 0.843f, 0f, 1f);

    /// <param name="missionId">The mission to show</param>
    /// <param name="select">Gets called when you click on a different mission in here (sequence, unlocks)</param>
    /// <param name="shared">Shows the number for all of the classes together, instead of this one</param>
    public static void Draw(uint missionId, Action<uint> select, bool shared = false)
    {
        if (!CosmicInfo.Missions.TryGetValue(missionId, out var info))
        {
            ImGui.TextDisabled("Pick a mission to see its details.");
            return;
        }

        using var id = ImRaii.PushId((int)missionId);

        DrawHeader(missionId, info);
        DrawFarming(info, shared);
        DrawWarnings(missionId, info);
        DrawWindow(info);
        DrawRewards(info);
        DrawSettings(missionId, info);
        DrawNeeds(info);
        DrawLinked(missionId, info, select);
        DrawStats(missionId, info);
        Mission_History.DrawRecent(missionId);
    }

    private static void DrawHeader(uint missionId, CosmicInfo.MissionEntry info)
    {
        var iconSize = new Vector2(ImGui.GetTextLineHeightWithSpacing() * 2f);
        MissionUi.PaintTypeIcon(ImGui.GetWindowDrawList(), info, ImGui.GetCursorScreenPos(), iconSize);
        ImGui.Dummy(iconSize);
        ImGui.SameLine();

        using (ImRaii.Group())
        {
            using var wrap = ImRaii.TextWrapPos(0f);
            Theme_Colors.HeaderText(info.Name);
            if (ImGui.IsItemHovered())
                ImGui.SetTooltip($"Mission ID: {missionId}\nClick to copy the name");
            if (ImGui.IsItemClicked())
                ImGui.SetClipboardText(info.Name);

            var jobs = string.Join(" / ", info.Jobs.Select(CosmicHelper.GetJobName));
            ImGui.TextDisabled($"{MissionUi.TypeName(info)}  ·  {jobs}  ·  Lv {info.Level}  ·  {MoonRegistery.GetDisplayName(info.MapInfo.TerritoryId)}");
        }

        var added = MissionData.IsAdded(missionId);
        using (ImRaii.PushColor(ImGuiCol.Text, MissionUi.Green, added))
        {
            if (ImGui.Button(added ? "Added###AddMission" : "+ Add###AddMission"))
                MissionData.SetAdded(missionId, !added);
        }
        if (ImGui.IsItemHovered())
        {
            var previous = info.SequenceMissions_Previous.Count > 0 ? "\nThis also adds the missions that come before it in the sequence" : "";
            ImGui.SetTooltip(added ? "Click to remove it from your missions" : $"Add to your missions{previous}");
        }

        if (MissionUi.HasMapSpot(info))
        {
            MissionUi.NextItem(MissionUi.ButtonWidth("Show on map"));
            if (ImGui.Button("Show on map"))
                MissionUi.ShowOnMap(info);
        }
        if (MissionUi.HasRedAlertSpot(info))
        {
            MissionUi.NextItem(MissionUi.ButtonWidth("Red alert area"));
            if (ImGui.Button("Red alert area"))
                MissionUi.ShowRedAlertOnMap(info);
        }

        MissionUi.NextItem(MissionUi.ButtonWidth("Pop out"));
        if (ImGui.Button("Pop out"))
        {
            Window_ExternalDetails.SelectedMission = missionId;
            P.externalDetails.IsOpen = true;
        }
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("Opens the details in their own window");

        var (status, color) = info.CompletionStatus switch
        {
            CosmicHelper.Status.Gold => ("Gold", GoldColor),
            CosmicHelper.Status.Completed => ("Completed, not gold yet", MissionUi.Green),
            _ => ("Not completed yet", ImGui.GetStyle().Colors[(int)ImGuiCol.TextDisabled]),
        };
        MissionUi.NextItem(ImGui.CalcTextSize(status).X);
        ImGui.AlignTextToFramePadding();
        ImGui.TextColored(color, status);

        if (MissionData.IsOnBoard(missionId))
            IceGui.Icon(FontAwesomeIcon.Eye, MissionUi.BoardColor, "On your mission board right now");

        if (Mission_Settings.LastPick is { } pick && pick.MissionId == missionId)
        {
            using var wrap = ImRaii.TextWrapPos(0f);
            ImGui.TextColored(MissionUi.BoardColor, $"Why I picked this at {pick.Time:HH:mm}");
            ImGui.TextUnformatted(pick.Reason);
        }
    }

    private static void DrawWarnings(uint missionId, CosmicInfo.MissionEntry info)
    {
        if (UnsupportedMissions.Ids.Contains(missionId))
            Warning(MissionUi.Red, "This one is missing stuff that it needs to work. It could be planet locked, or it just needs mapped out.");
        if (FishingHandler.Problem(missionId, info) != null)
            Warning(MissionUi.Red, $"This one needs {FishingHandler.PluginName} to do the fishing, and {FishingHandler.WhatsWrong}. So it gets skipped until that's fixed.");
        if (info.IsFishMission && !FishingHandler.UsingWahTools && !FishingPresets.Has(missionId))
            Warning(MissionUi.Orange, "There's no built in fishing preset for this one yet.");
        if (info.Attributes.HasFlag(MissionAttributes.Collectables) && !QuestCheck.CollectablesUnlocked())
            Warning(MissionUi.Red, "You don't have collectables unlocked, so you can't do this. Go to Foundation and complete \"Inscrutable Tastes\".");
        if (info.Attributes.HasFlag(MissionAttributes.ReducedItems) && !QuestCheck.ReductionUnlocked())
            Warning(MissionUi.Red, "You don't have aetherial reduction unlocked, so you can't do this. Go to Mor Dhona and complete \"No Longer a Collectable\".");
        if (!MissionData.HighEnoughLevel(info))
            Warning(MissionUi.Orange, $"Your level is too low for this one, it needs Lv {info.Level}.");
    }

    private static void Warning(Vector4 color, string text)
    {
        IceGui.Icon(color, FontAwesomeIcon.ExclamationTriangle);
        ImGui.SameLine();
        ImGui.TextWrapped(text);
    }

    private static void DrawWindow(CosmicInfo.MissionEntry info)
    {
        var window = MissionData.GetWindow(info);
        if (!window.HasWindow)
            return;

        MissionUi.Section("When it's up");
        ImGui.TextUnformatted(info.IsWeather ? $"Weather: {WeatherName(info.Weather)}" : $"{info.StartTime:D2}:00 - {info.EndTime:D2}:00 Eorzea time");

        if (window.IsUp)
            ImGui.TextColored(MissionUi.Green, window.Remaining is { } left ? $"Up now, {MissionUi.FormatTime(left)} left" : "Up now");
        else if (window.Remaining is { } wait)
            ImGui.TextUnformatted($"Opens in {MissionUi.FormatTime(wait)}");
        else
        {
            using var wrap = ImRaii.TextWrapPos(0f);
            ImGui.TextDisabled("That weather isn't anywhere in the next 9 hours.");
        }
    }

    private static string WeatherName(CosmicWeather weather) => weather switch
    {
        CosmicWeather.UmbralWind => "Umbral Wind",
        CosmicWeather.MoonDust => "Moon Dust",
        CosmicWeather.ClearSkies => "Clear Skies",
        CosmicWeather.FairSkies => "Fair Skies",
        _ => weather.ToString(),
    };

    #region Rewards + needs

    private static void DrawRewards(CosmicInfo.MissionEntry info)
    {
        MissionUi.Section("Rewards");
        var rewards = info.RewardInfo;
        var territory = info.MapInfo.TerritoryId;

        using (var table = ImRaii.Table("##Rewards", 2, ImGuiTableFlags.RowBg | ImGuiTableFlags.SizingFixedFit | ImGuiTableFlags.NoSavedSettings))
        {
            if (table.Success)
            {
                ItemRow(CosmicHelper.CosmoCreditItemId, rewards.CosmoCredit);
                if (MoonRegistery.TryGetPlanetCreditItemId(territory, out var planetCredit))
                    ItemRow(planetCredit, rewards.LunarCredit);
                if (MoonRegistery.TryGetDronebit(territory, out var dronebit))
                    ItemRow(dronebit.creditId, rewards.DronebitReward);
                if (MoonRegistery.TokenIds.TryGetValue(territory, out var token))
                    ItemRow(token.tokenId, rewards.TokenItemAmount);
                if (rewards.ClassScore > 0)
                    TextRow("Class score", $"{rewards.ClassScore:N0}");
                if (rewards.ExpModifier_1 > 0)
                    TextRow("Class exp, Lv 10-49", $"{rewards.ExpModifier_1}% of a level");
                if (rewards.ExpModifier_2 > 0)
                    TextRow("Class exp, Lv 50-89", $"{rewards.ExpModifier_2}% of a level");
                if (rewards.ExpModifier_3 > 0)
                    TextRow("Class exp, Lv 90-99", $"{rewards.ExpModifier_3}% of a level");
            }
        }

        var xp = MissionUi.GetXp(info);
        if (xp.Count > 0)
        {
            ImGui.TextDisabled("Tool XP");
            MissionUi.DrawPills(xp);
        }
    }

    /// <summary>How much score it gives + where that number is from, and then the hand written notes if it has any</summary>
    private static void DrawFarming(CosmicInfo.MissionEntry info, bool shared)
    {
        var rate = MissionTimes.Best(info.Id, RateKind.Score, shared: shared);
        var note = info.BestSPM;
        if (rate == null && note.SPM <= 0)
            return;

        MissionUi.Section("Farming");
        if (BestMissions.Tags(info.Id, shared) is { Count: > 0 } tags)
            ImGui.TextColored(MissionUi.Orange, string.Join("  ·  ", tags));

        using var wrap = ImRaii.TextWrapPos(0f);
        if (rate != null)
        {
            ImGui.TextColored(rate.Solid ? MissionUi.Green : MissionUi.Orange, $"{rate.Score:N0} score per minute");
            var from = rate.Source switch
            {
                TimeSource.Own => "Your own times",
                TimeSource.SameType when rate.Estimate => "Your times on the MIN/BTN one that wants the same things. The nodes are different, so it's a guess",
                TimeSource.SameType => $"Your times on the same mission, from {MissionUi.ClassNames(rate)}",
                TimeSource.Shared => "Imported times",
                TimeSource.BuiltIn => "Times that come with the plugin",
                _ => "From the notes",
            };
            var turnin = !rate.KnownTier ? "" : rate.Tier switch
            {
                TurninState.SequenceGold => ", doing the entire sequence on gold",
                TurninState.Bronze or TurninState.Silver or TurninState.Gold => $", turning in at {rate.Tier.ToString().ToLower()}",
                _ => "",
            };
            var runs = rate.Runs == 0 ? "" : $", {rate.Runs:N0} {(rate.Runs == 1 ? "run" : "runs")} at around {TimeSpan.FromSeconds(rate.Seconds):mm\\:ss}";
            ImGui.TextDisabled($"{from}{turnin}{runs}");

            // Doing a sequence has more than one of these in it, so that wouldn't be right
            if (rate.Seconds > 0 && rate.Tier != TurninState.SequenceGold && MissionTimes.TimeBetween(info) is { } between)
                ImGui.TextDisabled($"Around {rate.Score * rate.Seconds / (rate.Seconds + between):N0} with the rerolls + traveling before it ({TimeSpan.FromSeconds(between):mm\\:ss})");
        }

        if (note.SPM > 0)
            DrawNote(note);
    }

    private static void DrawNote(CosmicHelper.CustomNotes note)
    {
        using (ImRaii.Group())
        {
            Line("Turn in at", note.TurninText.Length > 0 ? note.TurninText : note.Turnin == TurninState.None ? "" : note.Turnin.ToString());
            Line("Solver", note.Solver);
            Line("Food", note.Food);
            Line("Pots", note.Pots);
            Line("Stellar Hand", note.StellarHand);
            Line("Mastery", note.Mastery);
            if (note.Short.Length > 0)
                ImGui.TextWrapped(note.Short);
        }
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip($"{note.SPM:N2} score per minute\n{note.NoteInfo}");

        static void Line(string label, string text)
        {
            if (text.Length > 0)
                ImGui.TextWrapped($"{label}: {text}");
        }
    }

    private static void ItemRow(uint itemId, uint amount)
    {
        if (amount == 0)
            return;

        ImGui.TableNextRow();
        ImGui.TableNextColumn();
        ItemLabel(itemId);
        ImGui.TableNextColumn();
        ImGui.TextUnformatted($"{amount:N0}");
    }

    private static void ItemLabel(uint itemId)
    {
        if (ExcelHelper.ItemSheet.TryGetRow(itemId, out var item))
            GameIcons.DrawInline(item.Icon);
        ImGui.TextUnformatted(MissionData.ItemName(itemId));
    }

    private static void TextRow(string label, string value)
    {
        ImGui.TableNextRow();
        ImGui.TableNextColumn();
        ImGui.TextUnformatted(label);
        ImGui.TableNextColumn();
        ImGui.TextUnformatted(value);
    }

    private static void DrawNeeds(CosmicInfo.MissionEntry info)
    {
        MissionUi.Section("What it needs");

        using (var table = ImRaii.Table("##Needs", 2, ImGuiTableFlags.RowBg | ImGuiTableFlags.SizingFixedFit | ImGuiTableFlags.NoSavedSettings))
        {
            if (table.Success)
            {
                foreach (var craft in info.MainCrafts.Values)
                    ItemRow(craft.ItemId, (uint)Math.Max(0, craft.RequiredAmount));
                foreach (var (itemId, amount) in info.GatherItems)
                    ItemRow(itemId, (uint)Math.Max(0, amount));

                if (info.ScoreInfo.Bronze > 0)
                    TextRow("Bronze score", $"{info.ScoreInfo.Bronze:N0}");
                if (info.ScoreInfo.Silver > 0)
                    TextRow("Silver score", $"{info.ScoreInfo.Silver:N0}");
                if (info.ScoreInfo.Gold > 0)
                    TextRow("Gold score", $"{info.ScoreInfo.Gold:N0}");
                if (info.TemporaryAction.ActionId != 0)
                    TextRow("Mission skill", info.TemporaryAction.UseAmount > 0 ? $"{info.TemporaryAction.Name} (max {info.TemporaryAction.UseAmount} uses)" : info.TemporaryAction.Name);
            }
        }

        if (info.SupplyInfo.Count > 0)
        {
            ImGui.TextDisabled("You get handed");
            foreach (var supply in info.SupplyInfo)
            {
                GameIcons.DrawInline(supply.IconId);
                ImGui.TextUnformatted($"{supply.Count:N0}x {supply.Name}");
            }
        }

        var attributes = Enum.GetValues<MissionAttributes>()
            .Where(x => x != MissionAttributes.None && info.Attributes.HasFlag(x))
            .Select(Window_ExternalDetails.EnumNameConverter)
            .ToList();
        if (attributes.Count > 0)
        {
            using var wrap = ImRaii.TextWrapPos(0f);
            using var dim = ImRaii.PushColor(ImGuiCol.Text, ImGui.GetStyle().Colors[(int)ImGuiCol.TextDisabled]);
            ImGui.TextUnformatted(string.Join("  ·  ", attributes));
        }
    }

    private static void DrawLinked(uint missionId, CosmicInfo.MissionEntry info, Action<uint> select)
    {
        // Prerequisites live on the mission that's locked, so have to look the other way to see what this one unlocks
        var unlocks = MissionData.UnlocksSomething(missionId)
            ? CosmicInfo.Missions.Where(x => x.Value.MissionUnlock.Contains(missionId)).Select(x => x.Key).ToList()
            : [];

        if (info.SequenceMissions_Previous.Count + info.SequenceMissions_Next.Count + info.MissionUnlock.Count + unlocks.Count == 0)
            return;

        MissionUi.Section("Tied to other missions");
        Links("Before this in the sequence", info.SequenceMissions_Previous, select);
        Links("After this in the sequence", info.SequenceMissions_Next, select);
        Links("Need gold on these first", info.MissionUnlock, select);
        Links("Gold on this helps unlock", unlocks, select);
    }

    private static void Links(string label, List<uint> missions, Action<uint> select)
    {
        if (missions.Count == 0)
            return;

        ImGui.TextDisabled(label);
        using var id = ImRaii.PushId(label);
        foreach (var missionId in missions)
        {
            if (!CosmicInfo.Missions.TryGetValue(missionId, out var info))
                continue;

            if (ImGui.Button($"{info.Name}##{missionId}"))
                select(missionId);
            if (ImGui.IsItemHovered())
                ImGui.SetTooltip($"{info.Name}\nClick to open this mission");

            if (info.CompletionStatus == CosmicHelper.Status.None)
                continue;
            ImGui.SameLine();
            ImGui.AlignTextToFramePadding();
            var gold = info.CompletionStatus == CosmicHelper.Status.Gold;
            ImGui.TextColored(gold ? GoldColor : MissionUi.Green, gold ? "Gold" : "Completed");
        }
    }

    #endregion

    #region Settings

    private static void DrawSettings(uint missionId, CosmicInfo.MissionEntry info)
    {
        if (!C.MissionConfig.TryGetValue(missionId, out var config))
            return;

        MissionUi.Section("Settings");
        DrawGoal(info, config);

        if (info.Attributes.HasFlag(MissionAttributes.Gather))
            DrawGatherProfile(info, config);
        else if (info.Attributes.HasFlag(MissionAttributes.Fish))
            DrawFishing(config);

        if (info.Attributes.HasFlag(MissionAttributes.Craft) && info.MainCrafts.Count > 0)
            CraftSettings.Draw(info, missionId);
    }

    private static void DrawGoal(CosmicInfo.MissionEntry info, MissionSettings config)
    {
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted("Turn in at");

        if (!MissionUi.HasGoal(info))
        {
            ImGui.SameLine();
            using var wrap = ImRaii.TextWrapPos(0f);
            ImGui.TextDisabled("Auto, there's nothing to pick for this kind of mission");
            return;
        }

        if (!info.IsMaster)
        {
            ImGui.SameLine();
            GoalOption("Gold", TurninState.Gold, config, GoldColor);
            ImGui.SameLine();
            GoalOption("Silver", TurninState.Silver, config, SilverColor);
            ImGui.SameLine();
            GoalOption("Bronze", TurninState.Bronze, config, BronzeColor);
            return;
        }

        // Master missions don't have a gold, so it's about when to stop instead
        GoalOption("As soon as possible", TurninState.Gold, config, tooltip: "Turns it in the second that it can.\nGood for quick score farming + mount tokens. BTN/MIN will gather the non-collectable item");
        GoalOption("When the timer runs out", TurninState.TimeExpired, config, tooltip: "Keeps going until the time is up.\nThere isn't a way to stop artisan in the middle of a craft right now");

        var width = 120f * ImGuiHelpers.GlobalScale;
        GoalOption("At a score of", TurninState.Master_Score, config, tooltip: "Turns in once you hit this score, or when the timer runs out");
        ImGui.SameLine();
        var score = config.Master_Score;
        ImGui.SetNextItemWidth(width);
        if (ImGui.InputUInt("##MasterScore", ref score))
        {
            config.Master_Score = score;
            C.SaveDebounced();
        }

        if (!info.Jobs.Any(CosmicHelper.CrafterJobList.Contains))
            return;

        GoalOption("After this many crafts", TurninState.Master_Items, config, tooltip: "Good if you just want to craft a certain amount and don't care about the score");
        ImGui.SameLine();
        var items = config.Master_Items;
        ImGui.SetNextItemWidth(width);
        if (ImGui.InputUInt("##MasterItems", ref items, 1))
        {
            config.Master_Items = items;
            C.SaveDebounced();
        }
    }

    private static void GoalOption(string label, TurninState goal, MissionSettings config, Vector4? color = null, string? tooltip = null)
    {
        using (ImRaii.PushColor(ImGuiCol.Text, color ?? Vector4.One, color != null))
        {
            if (ImGui.RadioButton(label, config.TurninGoal == goal))
            {
                config.TurninGoal = goal;
                C.SaveDebounced();
            }
        }
        if (tooltip != null && ImGui.IsItemHovered())
            ImGui.SetTooltip(tooltip);
    }

    private static void DrawGatherProfile(CosmicInfo.MissionEntry info, MissionSettings config)
    {
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted("Gathering profile");
        ImGui.SameLine();

        if (info.Attributes.HasFlag(MissionAttributes.Collectables) || info.Attributes.HasFlag(MissionAttributes.ReducedItems))
        {
            ImGui.TextDisabled("Auto, since it's collectables");
            return;
        }

        var recommended = $"Recommended ({RecommendedProfiles.For(info.Attributes).Name})";
        var current = C.GatherProfiles.TryGetValue(config.GProfileId, out var selected) ? selected.Name : recommended;
        ImGui.SetNextItemWidth(MathF.Min(200f * ImGuiHelpers.GlobalScale, ImGui.GetContentRegionAvail().X));
        using var combo = ImRaii.Combo("##GatherProfile", current);
        if (!combo.Success)
            return;

        if (ImGui.Selectable(recommended, config.GProfileId == RecommendedProfiles.Id))
        {
            config.GProfileId = RecommendedProfiles.Id;
            C.SaveDebounced();
        }

        foreach (var (profileId, profile) in C.GatherProfiles)
        {
            if (ImGui.Selectable($"{profile.Name}##{profileId}", profileId == config.GProfileId))
            {
                config.GProfileId = profileId;
                C.SaveDebounced();
            }
        }
    }

    private static void DrawFishing(MissionSettings config)
    {
        // The presets are only for AutoHook. What you have set stays saved, it's just not used
        if (FishingHandler.UsingWahTools)
        {
            ImGui.TextDisabled("WahTools does the fishing, and it doesn't need a preset");
            return;
        }

        var builtIn = config.Use_BuildinPreset;
        if (ImGui.Checkbox("Use the built in fishing preset", ref builtIn))
        {
            config.Use_BuildinPreset = builtIn;
            C.SaveDebounced();
        }
        IceGui.HelpMarker("On = uses the autohook preset that comes with ICE. It gets kept up to date on its own, you can change that on the Gathering Profile page.\nIf you want to use one of your own from autohook, turn this off and type the name of it in below");

        using var disabled = ImRaii.Disabled(builtIn);
        var name = config.AutoHookPresetName;
        ImGui.SetNextItemWidth(200f * ImGuiHelpers.GlobalScale);
        if (ImGui.InputTextWithHint("##PresetName", "AutoHook preset name", ref name, 128))
        {
            config.AutoHookPresetName = name;
            C.SaveDebounced();
        }
        MissionUi.NextItem(MissionUi.ButtonWidth("Try it"));
        if (ImGui.Button("Try it"))
            P.AutoHook.SetPreset(name);
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("Sets this preset in autohook, so you can make sure that you typed it in right.\nIt's case sensitive");
    }

    #endregion

    private static void DrawStats(uint missionId, CosmicInfo.MissionEntry info)
    {
        if (!C.MissionConfig.TryGetValue(missionId, out var config))
            return;

        MissionUi.Section("Your stats");
        if (config.TotalAttempts == 0 && config.TurninRecords.Count == 0)
        {
            ImGui.TextDisabled("You haven't done this one yet.");
            return;
        }

        ImGui.TextUnformatted($"Completed {config.TotalCompletions:N0} out of {config.TotalAttempts:N0} tries");
        if (config.TurninRecords.Count > 0)
            ImGui.TextUnformatted($"Average {TimeSpan.FromSeconds(config.AverageTime()):mm\\:ss}  ·  Best {TimeSpan.FromSeconds(config.BestTimeOverall()):mm\\:ss}");

        var perMinute = CosmicInfo.TurninRewards(info).Where(x => x.Value.Score != 0).ToList();
        if (perMinute.Count > 0)
        {
            using var table = ImRaii.Table("##PerMinute", 5, ImGuiTableFlags.RowBg | ImGuiTableFlags.SizingFixedFit | ImGuiTableFlags.NoSavedSettings);
            if (table.Success)
            {
                ImGui.TableSetupColumn("Per minute");
                ImGui.TableSetupColumn("Score");
                ImGui.TableSetupColumn("Cosmo");
                ImGui.TableSetupColumn("Planetary");
                ImGui.TableSetupColumn("Tokens");
                ImGui.TableHeadersRow();

                foreach (var (state, reward) in perMinute)
                {
                    TextRow(state switch
                    {
                        TurninState.SequenceGold => "Gold sequence",
                        TurninState.Master_Score => "Master",
                        TurninState.Critical => "Red Alert",
                        _ => state.ToString(),
                    }, $"{reward.Score:N2}");
                    ImGui.TableNextColumn();
                    ImGui.TextUnformatted($"{reward.Cosmocredit:N2}");
                    ImGui.TableNextColumn();
                    ImGui.TextUnformatted($"{reward.PlanetCredits:N2}");
                    ImGui.TableNextColumn();
                    ImGui.TextUnformatted(reward.Tokens > 0 ? $"{reward.Tokens:N2}" : "-");
                }
            }
        }

        if (ImGui.Button("See every run"))
            P.externalDetails.OpenToStatsTab(missionId);
    }
}
