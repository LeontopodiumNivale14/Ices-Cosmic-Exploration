using ICE.ConfigFiles;
using ICE.Ui;
using ICE.Ui.DebugWindowTabs;
using ICE.Ui.MainUi.Settings;
using ICE.Utilities.Cosmic_Helper;
using ICE.Utilities.GatheringHelper;
using ICE.Utilities.GatheringHelper.RouteLoader;
using ICE.Utility_Ex.Sheets;
using Lumina.Excel.Sheets;
using System.Collections.Generic;
using static ICE.ConfigFiles.Config;
using static ICE.Utilities.Cosmic_Helper.CosmicHelper;
using static ICE.Utility_Ex.Sheets.ExcelHelper;

namespace ICE;

public sealed partial class ICE
{
    /// <summary>
    /// Builds every sheet-driven dictionary and then applies it to the config. Runs on the calling thread.<br></br>
    /// Startup uses <see cref="BuildSheetData"/> (background) + <see cref="ApplySheetDataToConfig"/> (game thread) instead.
    /// </summary>
    public static void DictionaryCreation()
    {
        BuildSheetData();
        ApplySheetDataToConfig();
    }

    /// <summary>
    /// Lumina/embedded-resource side of the dictionary build. Never touches <c>C</c> or game memory,
    /// so it is safe to run off the game thread, as long as nothing reads these dictionaries until it's done
    /// (the plugin waits on <see cref="IsReady"/>).
    /// </summary>
    public static void BuildSheetData()
    {
        #region Icon Assignment

        foreach (var Icon in LeveAssignmentSheet)
        {
            var iconId = Icon.RowId;

            if (iconId is 2 or 3 or 4)
            {
                iconId += 14;
            }
            else if (iconId > 4 && iconId < 13)
            {
                iconId += 3;
            }
            else
                continue;

            if (Icon.Name != "" && Icon.Icon is { } jobicon)
            {
                if (Svc.Texture.TryGetFromGameIcon(jobicon, out var texture))
                {
                    ClassInfoDict[iconId].JobIcon = texture;
                }
            }
        }

        for (uint i = 8; i < 19; i++)
        {
            if (Svc.Data.GetExcelSheet<ClassJob>().TryGetRow(i, out var classInfo))
            {
                var classDict = ClassInfoDict[i];
                classDict.JobName = classInfo.Name.ToString();
                classDict.shortName = classInfo.Abbreviation.ToString();
            }
        }

        #endregion

        #region Mission Loading

        // CosmicInfo.Missions pulls the scores, notes and fishing presets in while it's being built, so these go first.
        // The scores are the embedded CSV only. The user's ScoreKeeper is layered on top in ApplySheetDataToConfig.
        CosmicHelper.LoadMissionScores();
        CosmicHelper.CreateMissionNotes();
        GatheringUtil.RegisterPresets();

        CosmicInfo.CreateInitialDictionary();

        foreach (var fishPreset in GatheringUtil.FishingPreset)
        {
            if (!CosmicInfo.Missions.ContainsKey(fishPreset.Key))
                IceLogging.Error($"Coulnd't find ID: {fishPreset.Key}");
        }

        // Sheet-driven unlock + quick-level lists (used to be huge static arrays in CustomNotes).
        CosmicMissionLists.BuildFromSheet();

        #endregion

        foreach (var weather in CosmicHelper.WeatherIds)
        {
            if (Svc.Texture.TryGetFromGameIcon(weather.Value, out var texture))
            {
                WeatherIconDict[weather.Key] = texture;
            }
        }

        foreach (var supply in Svc.Data.GetExcelSheet<WKSItemInfo>())
        {
            if (supply.Item.RowId == 0) continue;
            if (supply.WKSItemSubCategory.RowId != 2 && supply.WKSItemSubCategory.RowId != 5) continue;

            var itemId = supply.Item.RowId;
            var kind = supply.WKSItemSubCategory.RowId;
            var name = Svc.Data.GetExcelSheet<Item>().GetRow(itemId).Name.ToString();
            // IceLogging.Info($"Name: {name} | ItemID: {itemId} | kind: {kind}");

            // Seafood/fish
            if (kind == 2)
            {
                if (GatheringUtil.MoonFish.TryGetValue(name, out var fishList))
                {
                    if (!fishList.Contains(itemId))
                    {
                        fishList.Add(itemId);
                    }
                }
                else
                {
                    GatheringUtil.MoonFish[name] = new() { itemId };
                }
            }
            // Baits
            else if (kind == 5)
            {
                if (GatheringUtil.MoonBaits.TryGetValue(name, out var fishBait))
                {
                    if (!fishBait.Contains(itemId))
                    {
                        fishBait.Add(itemId);
                    }
                }
                else
                {
                    GatheringUtil.MoonBaits[name] = new() { itemId };
                }
            }
        }

        foreach (var marker in Svc.Data.GetExcelSheet<WKSMissionMapMarker>())
        {
            if (marker.RowId == 0)
                continue;
            else
            {
                var iconId = marker.Icon;
                var x = marker.X - 1024;
                var y = marker.Y - 1024;
                var radius = marker.Radius;
                List<uint> jobs = new();

                if (iconId == 63886)
                {
                    uint territory = 0;
                    List<uint> missionIds = new();

                    foreach (var mission in CosmicInfo.Missions)
                    {
                        if (mission.Value.MapInfo.CriticalKey == marker.RowId)
                        {
                            territory = mission.Value.MapInfo.TerritoryId;
                            missionIds.Add(mission.Key);
                            foreach (var job in mission.Value.Jobs)
                            {
                                if (!jobs.Contains(job))
                                    jobs.Add(job);
                            }
                        }
                    }

                    GatheringUtil.CriticalSpots[marker.RowId] = new()
                    {
                        IconId = 63886,
                        Radius = radius,
                        X = x,
                        Y = y,
                        MissionIds = missionIds,
                        TerritoryId = territory,
                        JobId = jobs
                    };
                }
                else
                {
                    uint territory = 0;
                    List<uint> missionIds = new();

                    foreach (var mission in CosmicInfo.Missions)
                    {
                        if (mission.Value.MapInfo.GatherKey == marker.RowId)
                        {
                            territory = mission.Value.MapInfo.TerritoryId;
                            missionIds.Add(mission.Key);
                            foreach (var job in mission.Value.Jobs)
                            {
                                if (!jobs.Contains(job))
                                    jobs.Add(job);
                            }
                        }
                    }

                    GatheringUtil.GatherSpots[marker.RowId] = new()
                    {
                        Radius = radius,
                        X = x,
                        Y = y,
                        TerritoryId = territory,
                        MissionIds = missionIds,
                        JobId = jobs
                    };
                }
            }

        }

        UpdateCriticalWeather();
        CosmicMoonContent.LogContentSummary();

        // This is here, merely for the reason of I want a random joke to show up every time they boot up the plugin. I even added some more!
        Window_ExternalDetails.jokeId = Random.Shared.Next(0, Window_ExternalDetails.JokeList.Count - 1);
    }

    /// <summary>
    /// Config side of the dictionary build. Reads and writes <c>C</c>, so it must run on the game thread,
    /// after <see cref="BuildSheetData"/> has finished.
    /// </summary>
    public static void ApplySheetDataToConfig()
    {
        #region Score Loading

        CosmicInfo.ApplyStoredScores();

        #endregion

        EnsureAllMission();

        #region Config Stuff

        foreach (var mission in C.MissionConfig)
        {
            if (C.GatherProfiles == null)
            {
                C.GatherProfiles = new Dictionary<int, GatherProfile>();
            }
            // IceLogging.Debug($"Checking: {mission.Key}");
            // IceLogging.Debug($"Profile ID: {mission.Value.GProfileId}");
            if (!C.GatherProfiles.ContainsKey(mission.Value.GProfileId))
            {
                mission.Value.GProfileId = 0;
            }
        }

        // Just a safety check for fishing missions. 
        // If a mission has a preset, and it's not on by default/on the off chance someone turned it off and didn't input a preset name, will auto enable
        foreach (var mission in C.MissionConfig)
        {
            var id = mission.Key;
            if (CosmicInfo.Missions.TryGetValue(id, out var missionInfo))
            {
                bool anyChanged = false;
                if (missionInfo.IsMaster)
                {
                    if (mission.Value.TurninRecords.Count != 0)
                    {
                        if (mission.Value.TurninRecords.Any(x => x.State == TurninState.Bronze))
                        {
                            foreach (var turnin in mission.Value.TurninRecords)
                            {
                                turnin.State = TurninState.Master_Score;
                                anyChanged = true;
                            }
                        }
                    }
                }
                else
                {
                    if (mission.Value.TurninRecords.Count != 0)
                    {
                        if (mission.Value.TurninRecords.Any(x => x.State == TurninState.Master_Score))
                        {
                            foreach (var turnin in mission.Value.TurninRecords)
                            {
                                turnin.State = TurninState.Bronze;
                            }
                            if (mission.Value.TurninRecords.Any(x => x.State == TurninState.Bronze) && mission.Value.BronzeCompletion == 0)
                            {
                                mission.Value.BronzeCompletion = mission.Value.TurninRecords.Where(x => x.State == TurninState.Bronze).Count();
                                mission.Value.Master_Completion = 0;
                                anyChanged = true;
                            }
                        }
                    }
                }
                if (anyChanged)
                    C.SaveDebounced();

                if (!missionInfo.Jobs.Contains(18))
                    continue;

                if (missionInfo.FishPresets.Count > 0)
                {
                    // we have a fishing preset here. Time to check to see if we need to enable it (if it doesn't have a custom profile)
                    if (!mission.Value.Use_BuildinPreset)
                    {
                        if (mission.Value.AutoHookPresetName == string.Empty)
                        {
                            mission.Value.Use_BuildinPreset = true;
                            C.SaveDebounced();
                        }
                        else
                        {
                            IceLogging.Verbose($"[{id}] has a preset. Name: {mission.Value.AutoHookPresetName}", "I.C.E. Dictionary Creation");
                        }
                    }
                    if (!mission.Value.Use_BuildinPreset && mission.Value.AutoHookPresetName == string.Empty)
                        mission.Value.Use_BuildinPreset = true;
                }
                else
                {
                    IceLogging.Verbose($"[{id}] has no presets", "I.C.E. Dictionary Creation");
                }
            }
        }

        // quick check on gathering profiles. We should always have a "default" profile set
        // and for specifically first time creation, if the default profile is the only existing, then we should go ahead and import -> set all the profiles
        if (!C.GatherProfiles.TryGetValue(0, out var profileDefault))
        {
            // We somehow are missing a default profile. . . which is honestly quite impressive how the fuck people manage to do this. 
            C.GatherProfiles.Add(0, new GatherProfile
            {
                Id = 0,
                Name = "Default"
            });
        }
        if (C.GatherProfiles.Count == 1)
        {
            // This is a first time setup more than likely (nobody at this point has just the "default" profile for things, that's insanity)
            // So going to inialize the first time setup and auto-select all the profiles at once

            GatherSettings.SetupAllProfiles();
        }
        if (!C.MissionTypePrio.Contains(MissionTypes.ToolMastery))
            C.MissionTypePrio.Add(MissionTypes.ToolMastery);

        C.Save();

        #endregion
    }

    private static void MigrateConfigSettings()
    {
        if (!C.MigratedOldArtisan)
        {
            Artisan_MigrateNew();
        }

        if (C.Config_Versioning == 0)
        {
            foreach (var mission in C.MissionConfig)
            {
                var id = mission.Key;
                if (CosmicInfo.Missions.TryGetValue(id, out var sheetInfo))
                {
                    if (sheetInfo.Attributes.HasFlag(MissionAttributes.ExpertCraft))
                    {
                        Dictionary<ushort, CosmicInfo.CraftItem> allCrafts = new();

                        foreach (var craft in sheetInfo.MainCrafts)
                            allCrafts.Add(craft.Key, craft.Value);

                        foreach (var craft in sheetInfo.PreCrafts)
                            allCrafts.Add(craft.Key, craft.Value);

                        foreach (var craft in allCrafts)
                        {
                            if (mission.Value.CraftSettings.TryGetValue(craft.Key, out var craftSettings))
                            {
                                IceLogging.Info($"We found the settings for mission: {id}");
                                if (craftSettings.UseGlobal)
                                    craftSettings.ArtisanSolverType = ArtisanCraftType.Default;
                                else
                                {
                                    if (craft.Value.ExpertCraft && craftSettings.ArtisanSolverType == ArtisanCraftType.Standard)
                                        craftSettings.ArtisanSolverType = ArtisanCraftType.Default;
                                }
                            }
                        }
                    }
                }
            }
            C.Config_Versioning = 1;
            C.Save();
        }
        if (C.Config_Versioning == 1)
        {
            foreach (var mission in C.MissionConfig)
                mission.Value.TotalAttempts = mission.Value.TotalCompletions + mission.Value.FailedCounters;

            C.Config_Versioning = 2;
            C.Save();
        }
        if (C.Config_Versioning < 4)
        {
            Shop_DepreciatedItems();

            // had to version bump this up to atleast 4 due to not removing proper thing the first time
            // updated function/covers up to the right version for this now

            C.Config_Versioning = 4;
            C.SaveDebounced();
        }

        AgendaGoals.ConvertConfig();
    }
    public static void EnsureAllMission()
    {
        IceLogging.Debug("Starting Mission Updater");
        foreach (var mission in CosmicInfo.Missions)
        {
            if (C.MissionConfig.TryGetValue(mission.Key, out var config) && config != null)
            {
                // Config exists and is not null, nothing to do
            }
            else
            {
                // Either key doesn't exist OR value is null
                C.MissionConfig[mission.Key] = new MissionSettings();
                IceLogging.Debug($"Added/Fixed Mission: {mission.Key}");
            }
        }
        C.SaveDebounced();
    }
    public static void Artisan_MigrateNew()
    {
        if (C.Artisan_RaphaelForce)
        {
            C.Artisan_GlobalStandard.SolverType = ArtisanCraftType.Raphael;
            if (C.Artisan_RaphaelMaster)
                C.Artisan_GlobalExpert.SolverType = ArtisanCraftType.Raphael;
        }
        C.MigratedOldArtisan = true;
        C.Save();
    }
    public static void Shop_DepreciatedItems()
    {
        // List of ALL the old dyes that were in the shops/gamba wheel. Need to just remove them all lol
        List<uint> oldDyes = new()
        {
            30116, 30117, 48227, 48163, 48164, 30118, 30119,
            48166, 48165, 30120, 30121, 48168, 48167, 30122,
            30123, 30124,
        };

        foreach (var dye in oldDyes)
        {
            if (C.CosmoShoppingOrder.Contains(dye))
                C.CosmoShoppingOrder.Remove(dye);

            if (C.CosmoShopping.ContainsKey(dye))
                C.CosmoShopping.Remove(dye);
        }

        foreach (var dye in C.GambaItemWeights.Where(x => x.Type == GambaType.Dye).ToList())
            C.GambaItemWeights.Remove(dye);

        var dye1 = Task_Gamba.DefaultGambaItems.Where(x => x.ItemId == 52255).FirstOrDefault();
        if (dye1 != null && !C.GambaItemWeights.Contains(dye1))
            C.GambaItemWeights.Add(dye1);

        var dye2 = Task_Gamba.DefaultGambaItems.Where(x => x.ItemId == 52256).FirstOrDefault();
        if (dye2 != null && !C.GambaItemWeights.Contains(dye2))
            C.GambaItemWeights.Add(dye2);
    }
    public static void UpdateMissingGathering()
    {
        foreach (var mission in CosmicInfo.Missions)
        {
            if (mission.Value.Jobs.Contains(16) || mission.Value.Jobs.Contains(17))
            {
                var key = mission.Value.MapInfo.GatherKey;
                if (GatheringRouteLoader.LoadedRoutes.TryGetValue(key, out var routeInfo))
                {
                    if (routeInfo.Nodes is null)
                        UnsupportedMissions.Ids.Add(mission.Key);
                }
                else
                {
                    UnsupportedMissions.Ids.Add(mission.Key);
                }
            }
        }
    }
}
