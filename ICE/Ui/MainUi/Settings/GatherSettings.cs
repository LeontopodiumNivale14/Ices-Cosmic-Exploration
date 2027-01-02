using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using ICE.Utilities.Cosmic_Helper;
using ICE.Utilities.GatheringHelper;
using ICE.Utilities.ImGuiTools;
using Lumina.Excel.Sheets;
using System.Collections.Generic;
using System.Text;
using System.Text.Json;
using static ICE.ConfigFiles.Config;

namespace ICE.Ui.MainUi.Settings
{
    internal class GatherSettings
    {
        private static string newProfileName = "";
        private static string[] MissionTypes = 
        [
            "Limited Nodes", 
            "Gather x Amount", 
            "Time Attack", 
            "Chained Scoring", 
            "Boon Scoring", 
            "Chain + Boon Scoring", 
            "Dual Class",
            "Greater Reach [Gather X]",
            "Greater Reach [Boon]",
            "Greater Reach [Chain]",
            "Greater Reach [Boon + Chain]",
        ];
        private static MissionKinds _selectedMission = MissionKinds.LimitedNodes;

        private static readonly string PROFILE_PREFIX = "IceGatherProfile_";

        public static string ExportGatherProfile(int profileId)
        {
            if (!C.GatherProfiles.TryGetValue(profileId, out var profile))
                return string.Empty;

            var json = JsonSerializer.Serialize(profile, new JsonSerializerOptions
            {
                WriteIndented = false
            });

            var bytes = Encoding.UTF8.GetBytes(json);
            var base64 = Convert.ToBase64String(bytes);

            return PROFILE_PREFIX + base64;
        }
        public static bool ImportGatherProfile(string importString, out string errorMessage)
        {
            errorMessage = string.Empty;

            try
            {
                // Check for and remove the prefix
                if (!importString.StartsWith(PROFILE_PREFIX))
                {
                    errorMessage = "Invalid import string: Missing prefix";
                    return false;
                }

                var base64String = importString.Substring(PROFILE_PREFIX.Length);

                var bytes = Convert.FromBase64String(base64String);
                var json = Encoding.UTF8.GetString(bytes);

                var profile = JsonSerializer.Deserialize<GatherProfile>(json);
                if (profile == null)
                {
                    errorMessage = "Failed to deserialize profile";
                    return false;
                }

                // Get the next available ID
                int nextId = RecommendedProfiles.NextId(C.GatherProfiles);

                profile.Id = nextId;
                C.GatherProfiles[nextId] = profile;

                // Save the configuration
                C.Save();

                return true;
            }
            catch (FormatException)
            {
                errorMessage = "Invalid import string: Not valid base64";
                return false;
            }
            catch (Exception ex)
            {
                errorMessage = $"Import failed: {ex.Message}";
                return false;
            }
        }

        public static void Draw()
        {
            int maxGp = 1200;

            if (ImGui.BeginTable("Gathering Profile Settings", 2, ImGuiTableFlags.SizingFixedFit))
            {
                ImGui.TableSetupColumn("Profile Selection");
                ImGui.TableSetupColumn("Gathering Settings");

                // 1st Row, technically only really used for the gather profile name creator
                ImGui.TableNextRow();

                ImGui.TableSetColumnIndex(0);
                ImGui.SetNextItemWidth(200);
                ImGui.InputText("New Profile Name", ref newProfileName, 64);
                using (ImRaii.Disabled(newProfileName == ""))
                {
                    if (ImGui.Button("Add Profile") && !string.IsNullOrWhiteSpace(newProfileName))
                    {
                        AddProfile(new() { Name = newProfileName });
                        newProfileName = "";
                    }
                }

                // 2nd Row, Actually profile selector
                ImGui.TableNextRow();
                ImGui.TableSetColumnIndex(0);

                #region Profile Selection

                ImGui.Text("Gather Profiles");

                bool canDelete = C.SelectedGatherIndex != RecommendedProfiles.Id;
                using (ImRaii.Disabled(!canDelete))
                {
                    if (ImGui.Button("Delete Selected Profile"))
                    {
                        int deletedId = C.SelectedGatherIndex;

                        // Remove the profile
                        C.GatherProfiles.Remove(deletedId);

                        // Update all missions using this GatherSettingId
                        foreach (var mission in C.MissionConfig)
                        {
                            if (mission.Value.GProfileId == deletedId)
                            {
                                mission.Value.GProfileId = RecommendedProfiles.Id;
                            }
                        }

                        // Clamp the selected index and save
                        C.SelectedGatherIndex = RecommendedProfiles.Id;
                        C.Save();
                    }
                }

                if (ImGui.BeginChild("GatherProfileChild", new Vector2(300, ImGui.GetTextLineHeightWithSpacing() * 5 + 10), true))
                {
                    if (ImGui.Selectable("Recommended", C.SelectedGatherIndex == RecommendedProfiles.Id))
                    {
                        C.SelectedGatherIndex = RecommendedProfiles.Id;
                        C.Save();
                    }

                    foreach (var profile in C.GatherProfiles)
                    {
                        var id = profile.Key;
                        bool isSelected = C.SelectedGatherIndex == id;
                        if (ImGui.Selectable($"{profile.Value.Name}##{profile.Value.Name}_{id}", isSelected))
                        {
                            C.SelectedGatherIndex = id;
                            C.Save();
                        }

                        if (isSelected)
                            ImGui.SetItemDefaultFocus();
                    }
                }
                ImGui.EndChild();

                if (!C.GatherProfiles.TryGetValue(C.SelectedGatherIndex, out var entry) && C.SelectedGatherIndex != RecommendedProfiles.Id)
                {
                    // We've somehow gotten a variable that is outside the normal index, so going to just reset it back to recommended
                    C.SelectedGatherIndex = RecommendedProfiles.Id;
                    C.SaveDebounced();
                }

                var missionIndex = (int)_selectedMission;
                if (ImGui.Combo("Mission Type", ref missionIndex, MissionTypes, MissionTypes.Length))
                    _selectedMission = (MissionKinds)missionIndex;
                if (ImGui.Button("Apply to Mission Types"))
                {
                    foreach (var mission in C.MissionConfig)
                    {
                        if (!CosmicInfo.Missions.TryGetValue(mission.Key, out var missionDict))
                            continue;

                        var attrs = missionDict.Attributes;
                        if (RecommendedProfiles.UsesProfile(attrs) && RecommendedProfiles.GetKind(attrs) == _selectedMission)
                            mission.Value.GProfileId = C.SelectedGatherIndex;
                    }

                    C.Save();
                }

                #endregion

                ImGui.TableNextColumn();
                if (entry == null)
                    DrawRecommended();
                else
                    DrawProfileEditor(entry, maxGp);

                ImGui.EndTable();
            }

            ImGui.Separator();
            using (ImRaii.Disabled(C.SelectedGatherIndex == RecommendedProfiles.Id))
            {
                if (ImGui.Button("Copy Selected Profile"))
                {
                    string export = ExportGatherProfile(C.SelectedGatherIndex);
                    ImGui.SetClipboardText(export);
                }
            }

            if (ImGui.Button("Import Selected Profile"))
            {
                string importProfile = ImGui.GetClipboardText();
                string errorMessage = "";
                ImportGatherProfile(importProfile, out errorMessage);
                if (errorMessage != "")
                {
                    IceLogging.Error(errorMessage);
                }
                C.Save();
            }

            ImGui.Dummy(new Vector2(0, 10));

            ImGui.Separator();

            ImGui.Dummy(new Vector2(0, 10));

            using (ImRaii.Disabled(!ImGui.IsKeyDown(ImGuiKey.LeftShift)))
            {
                if (ImGui.Button("Set all missions to Recommended"))
                {
                    foreach (var mission in C.MissionConfig)
                        mission.Value.GProfileId = RecommendedProfiles.Id;

                    C.Save();
                }
            }
            IceGui.HelpMarker("Puts every mission on the profile that I would suggest for it.\n" +
                               "Your own profiles stay in the list, the missions just stop using them.\n" +
                               "Hold Left Shift to allow applying");
        }

        private static void AddProfile(GatherProfile profile)
        {
            profile.Id = RecommendedProfiles.NextId(C.GatherProfiles);
            C.GatherProfiles[profile.Id] = profile;
            C.SelectedGatherIndex = profile.Id;
            C.Save();
        }

        #region Recommended

        private static readonly Dictionary<string, string> SkillNames = new()
        {
            ["BoonIncrease2"] = "Gift II",
            ["BoonIncrease1"] = "Gift I",
            ["Tidings"] = "Tidings",
            ["YieldII"] = "Yield II",
            ["YieldI"] = "Yield I",
            ["BountifulYieldII"] = "Bountiful Yield II",
            ["BonusIntegrity"] = "Ageless Words / Solid Reason",
            ["FieldMasteryIII"] = "Field Mastery III",
            ["FieldMasteryII"] = "Field Mastery II",
            ["FieldMasteryI"] = "Field Mastery I",
            ["FieldMasteryTemp"] = "Flora Mastery / Clear Vision",
        };

        private static void DrawRecommended()
        {
            ImGui.Text("Picks the skills by the type of mission. These come with ICE and can't be changed.");
            ImGui.Text("If you want something different, make a copy and pick that one for your missions.");
            ImGui.Dummy(new Vector2(0, 5));

            using var table = ImRaii.Table("Recommended Profiles", 3, ImGuiTableFlags.SizingFixedFit | ImGuiTableFlags.NoHostExtendX | ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerH);
            if (!table.Success)
                return;

            ImGui.TableSetupColumn("Mission type");
            ImGui.TableSetupColumn("Skills");
            ImGui.TableSetupColumn("##Copy");
            ImGui.TableHeadersRow();

            foreach (var (kind, profile) in RecommendedProfiles.All)
            {
                ImGui.TableNextRow();
                ImGui.TableNextColumn();
                ImGui.AlignTextToFramePadding();
                ImGui.TextUnformatted(profile.Name);

                ImGui.TableNextColumn();
                foreach (var (skill, buff) in profile.GatherBuffs.Buffs)
                {
                    if (buff.Enabled && SkillNames.TryGetValue(skill, out var name))
                        ImGui.TextUnformatted($"{name} ({buff.MinGp}+ GP)");
                }

                ImGui.TableNextColumn();
                if (ImGui.Button($"Make a copy##{kind}"))
                    AddProfile(RecommendedProfiles.Copy(profile, $"{profile.Name} (copy)"));
            }
        }

        #endregion

        #region Profile Editor

        private static void DrawProfileEditor(GatherProfile entry, int maxGp)
        {
            #region Dual Class Info

            ImGui.Text("Where'd the dual craft amount go?");
            ImGui.SameLine();
            ImGui.Dummy(new(5, 0));
            ImGui.SameLine();
            ImGui.TextDisabled("?");
            if (ImGui.IsItemHovered())
            {
                ImGui.SetNextWindowSize(new(400.0f, 0.0f)); // Fixed width, auto height
                ImGui.BeginTooltip();

                ImGui.TextWrapped("Short answer: It's built in now\n" +
                 "Long answer: Honestly, this was a cumbersome system in itself. And with square deciding to not continue on with dual crafting missions going into the 2nd moon, I figured it would be better to just tie it into the scoring system. You realistically only need:\n" +
                 "Gold: 3 Items\n" +
                 "Silver: 2 Items\n" +
                 "Bronze: 1 Item\n" +
                 "to be able to hit the threshold. And even then, if you manage to not hit it on the first attempt, it'll just keep gathering. Plus. This makes it to where I can not have to worry about profile managing on fishing for... 4 missions? Seemed minorly reduntant in my eyes.\n" +
                 "So now how it'll work. Select the turnin option (Gold/Any both work the same) and it will now gather up to the necessary amount -> turnin when it's ready.\n" +
                 "NOW NONE OF YOU CAN TELL IT TO CRAFT 27 ITEMS. STOP IT. IT SAID CRAFT (╯°Д°)╯︵/(.□ . \\)");
                ImGui.EndTooltip();
            }

            #endregion

            #region Boon Increase 2

            if (ImGui.CollapsingHeader("Pioneer's | Mountaineer's Gift II"))
            {
                string buffName = "BoonIncrease2";

                ImGui.PushID(buffName);

                bool currentlyEnabled = entry.GatherBuffs.Buffs[buffName].Enabled;
                int minUseGp = entry.GatherBuffs.Buffs[buffName].MinGp;
                int minActionGp = GatheringUtil.GathActionDict[buffName].RequiredGp;
                int maxActionUsage = entry.GatherBuffs.Buffs[buffName].MaxUse;
                string ActionInfo = "Apply a 30% buff to your boon chance.";

                ImGui.Text($"Action Info: ");
                IceGui.HelpMarker(ActionInfo);

                if (ImGui.Checkbox("Enable", ref currentlyEnabled))
                {
                    entry.GatherBuffs.Buffs[buffName].Enabled = currentlyEnabled;
                    C.Save();
                }

                ImGui.SetNextItemWidth(200);
                if (ImGui.SliderInt("Minimum Gp for Usage", ref minUseGp, minActionGp, maxGp))
                {
                    entry.GatherBuffs.Buffs[buffName].MinGp = minUseGp;
                    C.SaveDebounced();
                }

                ImGui.SetNextItemWidth(200);
                if (ImGui.InputInt("Max Use", ref maxActionUsage))
                {
                    entry.GatherBuffs.Buffs[buffName].MaxUse = maxActionUsage;
                    C.SaveDebounced();
                }

                ImGui.PopID();
            }

            #endregion

            #region Boon Increase 1

            if (ImGui.CollapsingHeader("Pioneer's | Mountaineer's Gift I"))
            {
                string buffName = "BoonIncrease1";

                ImGui.PushID(buffName);

                bool currentlyEnabled = entry.GatherBuffs.Buffs[buffName].Enabled;
                int minUseGp = entry.GatherBuffs.Buffs[buffName].MinGp;
                int minActionGp = GatheringUtil.GathActionDict[buffName].RequiredGp;
                int maxActionUsage = entry.GatherBuffs.Buffs[buffName].MaxUse;
                string ActionInfo = "Apply a 10% buff to your boon chance.";

                ImGui.Text($"Action Info: ");
                IceGui.HelpMarker(ActionInfo);

                if (ImGui.Checkbox("Enable", ref currentlyEnabled))
                {
                    entry.GatherBuffs.Buffs[buffName].Enabled = currentlyEnabled;
                    C.Save();
                }

                ImGui.SetNextItemWidth(200);
                if (ImGui.SliderInt("Minimum Gp for Usage", ref minUseGp, minActionGp, maxGp))
                {
                    entry.GatherBuffs.Buffs[buffName].MinGp = minUseGp;
                    C.SaveDebounced();
                }

                ImGui.SetNextItemWidth(200);
                if (ImGui.InputInt("Max Use", ref maxActionUsage))
                {
                    entry.GatherBuffs.Buffs[buffName].MaxUse = maxActionUsage;
                    C.SaveDebounced();
                }
                IceGui.HelpMarker("Set to -1 to allow for infinite uses \n" +
                                   "Set to 1-> X to set maximum amount of uses per mission");

                ImGui.PopID();
            }

            #endregion

            #region Nophica's / Nald'thal's Tidings

            if (ImGui.CollapsingHeader("Nophica's / Nald'thal's Tidings Buff"))
            {
                string buffName = "Tidings";

                ImGui.PushID(buffName);

                bool currentlyEnabled = entry.GatherBuffs.Buffs[buffName].Enabled;
                int minUseGp = entry.GatherBuffs.Buffs[buffName].MinGp;
                int minActionGp = GatheringUtil.GathActionDict[buffName].RequiredGp;
                int maxActionUsage = entry.GatherBuffs.Buffs[buffName].MaxUse;
                string ActionInfo = "Increases item yield from Gatherer's Boon by 1";

                ImGui.Text($"Action Info: ");
                IceGui.HelpMarker(ActionInfo);

                if (ImGui.Checkbox("Enable", ref currentlyEnabled))
                {
                    entry.GatherBuffs.Buffs[buffName].Enabled = currentlyEnabled;
                    C.Save();
                }

                ImGui.SetNextItemWidth(200);
                if (ImGui.SliderInt("Minimum Gp for Usage", ref minUseGp, minActionGp, maxGp))
                {
                    entry.GatherBuffs.Buffs[buffName].MinGp = minUseGp;
                    C.SaveDebounced();
                }

                ImGui.SetNextItemWidth(200);
                if (ImGui.InputInt("Max Use", ref maxActionUsage))
                {
                    entry.GatherBuffs.Buffs[buffName].MaxUse = maxActionUsage;
                    C.SaveDebounced();
                }
                IceGui.HelpMarker("Set to -1 to allow for infinite uses \n" +
                                   "Set to 1-> X to set maximum amount of uses per mission");

                ImGui.PopID();
            }

            #endregion

            #region Blessed / Kings Yield II

            if (ImGui.CollapsingHeader("Blessed / Kings Yield II"))
            {
                string buffName = "YieldII";

                ImGui.PushID(buffName);

                bool currentlyEnabled = entry.GatherBuffs.Buffs[buffName].Enabled;
                int minUseGp = entry.GatherBuffs.Buffs[buffName].MinGp;
                int minUsableDurability = entry.GatherBuffs.Buffs[buffName].MinUsableDurability;
                int minActionGp = GatheringUtil.GathActionDict[buffName].RequiredGp;
                int maxActionUsage = entry.GatherBuffs.Buffs[buffName].MaxUse;
                string ActionInfo = "Increases the number of items obtained when gathering by 2\n" +
                                    "Will only apply when the gathering node has full durability";

                ImGui.Text($"Action Info: ");
                IceGui.HelpMarker(ActionInfo);

                if (ImGui.Checkbox("Enable", ref currentlyEnabled))
                {
                    entry.GatherBuffs.Buffs[buffName].Enabled = currentlyEnabled;
                    C.Save();
                }

                ImGui.SetNextItemWidth(200);
                if (ImGui.SliderInt("Minimum Gp for Usage", ref minUseGp, minActionGp, maxGp))
                {
                    entry.GatherBuffs.Buffs[buffName].MinGp = minUseGp;
                    C.SaveDebounced();
                }

                ImGui.SetNextItemWidth(200);
                if (ImGui.SliderInt("Node Durability For Usage", ref minUsableDurability, 0, 8))
                {
                    entry.GatherBuffs.Buffs[buffName].MinUsableDurability = minUsableDurability;
                    C.SaveDebounced();
                }
                IceGui.IconWithTooltip(Dalamud.Interface.FontAwesomeIcon.InfoCircle,
                    "What's the minimum durability a node can have before this action is activated?\n" +
                    "Mainly used for missions where you can chain durability refresh");

                ImGui.SetNextItemWidth(200);
                if (ImGui.InputInt("Max Use", ref maxActionUsage))
                {
                    entry.GatherBuffs.Buffs[buffName].MaxUse = maxActionUsage;
                    C.SaveDebounced();
                }
                IceGui.HelpMarker("Set to -1 to allow for infinite uses \n" +
                                   "Set to 1-> X to set maximum amount of uses per mission");

                ImGui.PopID();
            }

            #endregion

            #region Blessed / Kings Yield I

            if (ImGui.CollapsingHeader("Blessed / Kings Yield I"))
            {
                string buffName = "YieldI";

                ImGui.PushID(buffName);

                bool currentlyEnabled = entry.GatherBuffs.Buffs[buffName].Enabled;
                int minUseGp = entry.GatherBuffs.Buffs[buffName].MinGp;
                int minUsableDurability = entry.GatherBuffs.Buffs[buffName].MinUsableDurability;
                int minActionGp = GatheringUtil.GathActionDict[buffName].RequiredGp;
                int maxActionUsage = entry.GatherBuffs.Buffs[buffName].MaxUse;
                string ActionInfo = "Increases the number of items obtained when gathering by 1\n" +
                                    "Will only apply when the gathering node has full durability";

                ImGui.Text($"Action Info: ");
                IceGui.HelpMarker(ActionInfo);

                if (ImGui.Checkbox("Enable", ref currentlyEnabled))
                {
                    entry.GatherBuffs.Buffs[buffName].Enabled = currentlyEnabled;
                    C.Save();
                }

                ImGui.SetNextItemWidth(200);
                if (ImGui.SliderInt("Minimum Gp for Usage", ref minUseGp, minActionGp, maxGp))
                {
                    entry.GatherBuffs.Buffs[buffName].MinGp = minUseGp;
                    C.SaveDebounced();
                }

                ImGui.SetNextItemWidth(200);
                if (ImGui.SliderInt("Node Durability For Usage", ref minUsableDurability, 0, 8))
                {
                    entry.GatherBuffs.Buffs[buffName].MinUsableDurability = minUsableDurability;
                    C.SaveDebounced();
                }
                IceGui.IconWithTooltip(Dalamud.Interface.FontAwesomeIcon.InfoCircle,
                    "What's the minimum durability a node can have before this action is activated?\n" +
                    "Mainly used for missions where you can chain durability refresh");

                ImGui.SetNextItemWidth(200);
                if (ImGui.InputInt("Max Use", ref maxActionUsage))
                {
                    entry.GatherBuffs.Buffs[buffName].MaxUse = maxActionUsage;
                    C.SaveDebounced();
                }
                IceGui.HelpMarker("Set to -1 to allow for infinite uses \n" +
                                   "Set to 1-> X to set maximum amount of uses per mission");

                ImGui.PopID();
            }

            #endregion

            #region Bonus Integrity

            if (ImGui.CollapsingHeader("Ageless Words / Solid Reason"))
            {
                string buffName = "BonusIntegrity";

                ImGui.PushID(buffName);

                bool currentlyEnabled = entry.GatherBuffs.Buffs[buffName].Enabled;
                int minUseGp = entry.GatherBuffs.Buffs[buffName].MinGp;
                int minUsableDurability = entry.GatherBuffs.Buffs[buffName].MinUsableDurability;
                int minActionGp = GatheringUtil.GathActionDict[buffName].RequiredGp;
                int maxActionUsage = entry.GatherBuffs.Buffs[buffName].MaxUse;
                string ActionInfo = "Increase the Integrity by 1\n" +
                                    "50% chance to grant Eureka Moment";

                ImGui.Text($"Action Info: ");
                IceGui.HelpMarker(ActionInfo);

                if (ImGui.Checkbox("Enable", ref currentlyEnabled))
                {
                    entry.GatherBuffs.Buffs[buffName].Enabled = currentlyEnabled;
                    C.Save();
                }

                ImGui.SetNextItemWidth(200);
                if (ImGui.SliderInt("Minimum Gp for Usage", ref minUseGp, minActionGp, maxGp))
                {
                    entry.GatherBuffs.Buffs[buffName].MinGp = minUseGp;
                    C.SaveDebounced();
                }

                ImGui.SetNextItemWidth(200);
                if (ImGui.SliderInt("Minimum Node Durability for Usage", ref minUsableDurability, 0, 8))
                {
                    entry.GatherBuffs.Buffs[buffName].MinUsableDurability = minUsableDurability;
                    C.SaveDebounced();
                }

                ImGui.SetNextItemWidth(200);
                if (ImGui.InputInt("Max Use", ref maxActionUsage))
                {
                    entry.GatherBuffs.Buffs[buffName].MaxUse = maxActionUsage;
                    C.SaveDebounced();
                }
                IceGui.HelpMarker("Set to -1 to allow for infinite uses \n" +
                                   "Set to 1-> X to set maximum amount of uses per mission");

                ImGui.PopID();
            }

            #endregion

            #region Bountiful Yield II

            if (ImGui.CollapsingHeader("Bountiful Yield II / Bountiful Harvest II"))
            {
                string buffName = "BountifulYieldII";

                ImGui.PushID(buffName);

                bool currentlyEnabled = entry.GatherBuffs.Buffs[buffName].Enabled;
                int minUseGp = entry.GatherBuffs.Buffs[buffName].MinGp;
                int minActionGp = GatheringUtil.GathActionDict[buffName].RequiredGp;
                int maxActionUsage = entry.GatherBuffs.Buffs[buffName].MaxUse;
                string ActionInfo = "Increases the number of items obtained when gathering by 2\n" +
                                    "Will only apply when the gathering node has full durability";

                ImGui.Text($"Action Info: ");
                IceGui.HelpMarker(ActionInfo);

                if (ImGui.Checkbox("Enable", ref currentlyEnabled))
                {
                    entry.GatherBuffs.Buffs[buffName].Enabled = currentlyEnabled;
                    C.Save();
                }

                ImGui.SetNextItemWidth(200);
                if (ImGui.SliderInt("Minimum Gp for Usage", ref minUseGp, minActionGp, maxGp))
                {
                    entry.GatherBuffs.Buffs[buffName].MinGp = minUseGp;
                    C.SaveDebounced();
                }

                ImGui.SetNextItemWidth(200);
                if (ImGui.InputInt("Max Use", ref maxActionUsage))
                {
                    entry.GatherBuffs.Buffs[buffName].MaxUse = maxActionUsage;
                    C.SaveDebounced();
                }
                IceGui.HelpMarker("Set to -1 to allow for infinite uses \n" +
                                   "Set to 1-> X to set maximum amount of uses per mission");

                ImGui.Text("Minumum Items To Gather");
                ImGui.SameLine();
                int minItems = entry.GatherBuffs.BountifulMinItem;
                if (ImGui.DragInt("##MinItemsGather", ref minItems, 1, 2, 4))
                {
                    entry.GatherBuffs.BountifulMinItem = minItems;
                    C.SaveDebounced();
                }

                ImGui.PopID();
            }

            #endregion

            #region Field Mastery (Gather Chance)

            #region Field Mastery III

            if (ImGui.CollapsingHeader("Field Mastery | Sharp Vision III"))
            {
                string buffName = "FieldMasteryIII";

                ImGui.PushID(buffName);

                bool currentlyEnabled = entry.GatherBuffs.Buffs[buffName].Enabled;
                int minUseGp = entry.GatherBuffs.Buffs[buffName].MinGp;
                int minActionGp = GatheringUtil.GathActionDict[buffName].RequiredGp;
                int maxActionUsage = entry.GatherBuffs.Buffs[buffName].MaxUse;
                string ActionInfo = "Increases the gather chance by 50%\n" +
                                    "Please note: You can have multiple enabled, but only the one that will get you the closest to " +
                                    "100% the cheapest will be applied";

                ImGui.Text($"Action Info: ");
                IceGui.HelpMarker(ActionInfo);

                if (ImGui.Checkbox("Enable", ref currentlyEnabled))
                {
                    entry.GatherBuffs.Buffs[buffName].Enabled = currentlyEnabled;
                    C.Save();
                }

                ImGui.SetNextItemWidth(200);
                if (ImGui.SliderInt("Minimum Gp for Usage", ref minUseGp, minActionGp, maxGp))
                {
                    entry.GatherBuffs.Buffs[buffName].MinGp = minUseGp;
                    C.SaveDebounced();
                }

                ImGui.SetNextItemWidth(200);
                if (ImGui.InputInt("Max Use", ref maxActionUsage))
                {
                    entry.GatherBuffs.Buffs[buffName].MaxUse = maxActionUsage;
                    C.SaveDebounced();
                }
                IceGui.HelpMarker("Set to -1 to allow for infinite uses \n" +
                                   "Set to 1-> X to set maximum amount of uses per mission");

                ImGui.PopID();
            }

            #endregion

            #region Field Mastery II

            if (ImGui.CollapsingHeader("Field Mastery | Sharp Vision II"))
            {
                string buffName = "FieldMasteryII";

                ImGui.PushID(buffName);

                bool currentlyEnabled = entry.GatherBuffs.Buffs[buffName].Enabled;
                int minUseGp = entry.GatherBuffs.Buffs[buffName].MinGp;
                int minActionGp = GatheringUtil.GathActionDict[buffName].RequiredGp;
                int maxActionUsage = entry.GatherBuffs.Buffs[buffName].MaxUse;
                string ActionInfo = "Increases the gather chance by 15%\n" +
                                    "Please note: You can have multiple enabled, but only the one that will get you the closest to " +
                                    "100% the cheapest will be applied";

                ImGui.Text($"Action Info: ");
                IceGui.HelpMarker(ActionInfo);

                if (ImGui.Checkbox("Enable", ref currentlyEnabled))
                {
                    entry.GatherBuffs.Buffs[buffName].Enabled = currentlyEnabled;
                    C.Save();
                }

                ImGui.SetNextItemWidth(200);
                if (ImGui.SliderInt("Minimum Gp for Usage", ref minUseGp, minActionGp, maxGp))
                {
                    entry.GatherBuffs.Buffs[buffName].MinGp = minUseGp;
                    C.SaveDebounced();
                }

                ImGui.SetNextItemWidth(200);
                if (ImGui.InputInt("Max Use", ref maxActionUsage))
                {
                    entry.GatherBuffs.Buffs[buffName].MaxUse = maxActionUsage;
                    C.SaveDebounced();
                }
                IceGui.HelpMarker("Set to -1 to allow for infinite uses \n" +
                                   "Set to 1-> X to set maximum amount of uses per mission");

                ImGui.PopID();
            }

            #endregion

            #region Field Mastery I

            if (ImGui.CollapsingHeader("Field Mastery | Sharp Vision I"))
            {
                string buffName = "FieldMasteryI";

                ImGui.PushID(buffName);

                bool currentlyEnabled = entry.GatherBuffs.Buffs[buffName].Enabled;
                int minUseGp = entry.GatherBuffs.Buffs[buffName].MinGp;
                int minActionGp = GatheringUtil.GathActionDict[buffName].RequiredGp;
                int maxActionUsage = entry.GatherBuffs.Buffs[buffName].MaxUse;
                string ActionInfo = "Increases the gather chance by 5%\n" +
                                    "Please note: You can have multiple enabled, but only the one that will get you the closest to " +
                                    "100% the cheapest will be applied";

                ImGui.Text($"Action Info: ");
                IceGui.HelpMarker(ActionInfo);

                if (ImGui.Checkbox("Enable", ref currentlyEnabled))
                {
                    entry.GatherBuffs.Buffs[buffName].Enabled = currentlyEnabled;
                    C.Save();
                }

                ImGui.SetNextItemWidth(200);
                if (ImGui.SliderInt("Minimum Gp for Usage", ref minUseGp, minActionGp, maxGp))
                {
                    entry.GatherBuffs.Buffs[buffName].MinGp = minUseGp;
                    C.SaveDebounced();
                }

                ImGui.SetNextItemWidth(200);
                if (ImGui.InputInt("Max Use", ref maxActionUsage))
                {
                    entry.GatherBuffs.Buffs[buffName].MaxUse = maxActionUsage;
                    C.SaveDebounced();
                }
                IceGui.HelpMarker("Set to -1 to allow for infinite uses \n" +
                                   "Set to 1-> X to set maximum amount of uses per mission");

                ImGui.PopID();
            }

            #endregion

            #region Field Mastery [Temp]

            if (ImGui.CollapsingHeader("Flora Mastery | Clear Vision [Temp]"))
            {
                string buffName = "FieldMasteryTemp";

                ImGui.PushID(buffName);

                bool currentlyEnabled = entry.GatherBuffs.Buffs[buffName].Enabled;
                int minUseGp = entry.GatherBuffs.Buffs[buffName].MinGp;
                int minActionGp = GatheringUtil.GathActionDict[buffName].RequiredGp;
                int maxActionUsage = entry.GatherBuffs.Buffs[buffName].MaxUse;
                string ActionInfo = "Increases the gather chance by 15%\n" +
                                    "This can be applied with normal field mastery, but will only apply per hit";

                ImGui.Text($"Action Info: ");
                IceGui.HelpMarker(ActionInfo);

                if (ImGui.Checkbox("Enable", ref currentlyEnabled))
                {
                    entry.GatherBuffs.Buffs[buffName].Enabled = currentlyEnabled;
                    C.Save();
                }

                ImGui.SetNextItemWidth(200);
                if (ImGui.SliderInt("Minimum Gp for Usage", ref minUseGp, minActionGp, maxGp))
                {
                    entry.GatherBuffs.Buffs[buffName].MinGp = minUseGp;
                    C.SaveDebounced();
                }

                ImGui.SetNextItemWidth(200);
                if (ImGui.InputInt("Max Use", ref maxActionUsage))
                {
                    entry.GatherBuffs.Buffs[buffName].MaxUse = maxActionUsage;
                    C.SaveDebounced();
                }
                IceGui.HelpMarker("Set to -1 to allow for infinite uses \n" +
                                   "Set to 1-> X to set maximum amount of uses per mission");

                ImGui.PopID();
            }

            #endregion

            #endregion
        }

        #endregion

        internal static void ResetAllFisherProfiles()
        {
            IceLogging.Verbose("User has selected to reset all fishing presets, respecting request", "Gathering Settings");
            foreach (var config in C.MissionConfig)
            {
                config.Value.Use_BuildinPreset = true;
                config.Value.AutoHookPresetName = string.Empty;
            }
            C.SaveDebounced();
        }
    }
}