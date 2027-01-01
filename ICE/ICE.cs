using ChillCore.Gui;
using ChillCore.Automation;
using ICE.ConfigFiles;
using ICE.IPC;
using ICE.Ui;
using ICE.Utilities.Cosmic_Helper;
using Pictomancy;
using System.Collections.Generic;
using Dalamud.IoC;
using Dalamud.Plugin.Services;
using ICE.Scheduler.Handlers.PictoStuff;
using ICE.Utilities.GatheringHelper;
using ICE.Utilities.GatheringHelper.RouteLoader;
using System.Diagnostics;
using System.Threading.Tasks;
using ICE.Utility_Ex.Sheets;

namespace ICE;

public sealed partial class ICE : IDalamudPlugin
{
    public static string Name => "ICE";

    internal static ICE P = null!;
    private Config config;
    public static Config C => P.config;
    public static PctContext PictoService;

    [PluginService] public static IUnlockState UnlockState { get; set; } = null!;
    
    public MissionTimer MissionTimer { get; private set; }

    // Window's that I use, base window to the settings... need these to actually show shit 
    internal WindowSystem windowSystem;
    internal MainWindow mainWindow;
    internal OverlayWindow overlayWindow;
    internal StatusWindow statusWindow;
    internal DebugWindow debugWindow;
    internal InfoWindow infoWindow;
    internal NodeEditorWindow nodeEditorWindow;
    internal Window_ExternalDetails externalDetails;

    // Taskmanager from Ecommons
    internal TaskManager TaskManager;
    internal TaskManager NavTask; // Only for traveling, see Task_Travel

    // Internal IPC's that I use for... well plugins. 
    internal LifestreamIPC Lifestream;
    internal NavmeshIPC Navmesh;
    internal MappingTheRealmIPC MappingTheRealm;
    internal PandoraIPC Pandora;
    internal ArtisanIPC Artisan;
    internal CraftPivotIPC CraftPivot;
    internal VislandIPC Visland;
    internal AutoHookIPC AutoHook;
    internal WahToolsIPC WahTools;
    internal GatherChillIPC GatherChill;
    internal IceCosmicExplorationIPC IceIpc;
    internal GlamourerIPC GlamourIpc;
    internal NotificationMasterIPC NotificationIPC;

    public ICE(IDalamudPluginInterface pi)
    {
        P = this;
        ChillCoreMain.Init(pi);
        new ChillCore.Schedulers.TickScheduler(Load);
        PictoService = PctService.Initialize(pi);
    }
    /// <summary>
    /// False until the sheet data and routes have finished loading in the background.<br></br>
    /// Nothing that reads that data (Tick, Draw, windows, commands, IPC) runs before this is true.
    /// </summary>
    internal static bool IsReady { get; private set; }
    private volatile bool disposed;

    public void Load()
    {
        var timer = Stopwatch.StartNew();

        IceConfig.Migrate<Config>();
        config = IceConfig.Init<Config>();
        IceUi.Init(C, () => C.SaveDebounced());

        //IPC's that are used (subscribers only, cheap to set up)
        Lifestream = new();
        Navmesh = new();
        MappingTheRealm = new();
        Pandora = new();
        Artisan = new();
        CraftPivot = new();
        Visland = new();
        AutoHook = new();
        WahTools = new();
        GatherChill = new();
        GlamourIpc = new(Svc.PluginInterface);
        NotificationIPC = new();

        TaskManager = new(new(showDebug: false, timeLimitMS: 10 * 60 * 3000));
        NavTask = new(new(showDebug: false, timeLimitMS: 10 * 60 * 3000));

        // timer stuff
        MissionTimer = new MissionTimer();

        Svc.Framework.Update += Tick;
        Svc.PluginInterface.UiBuilder.Draw += OnDraw;

        // Audio device probe has nothing to do with the rest of the data, so it gets its own thread.
        _ = Task.Run(async () =>
        {
            try { await Sounds.SoundPlayer.InitializeAsync().ConfigureAwait(false); }
            catch (Exception ex) { IceLog.Warning($"Sound player failed to initialize: {ex.Message}"); }
        });

        // The heavy part of startup (Lumina sheets, embedded CSV/JSON, route files on disk) runs off the game thread,
        // so loading the plugin no longer freezes a frame. Anything that reads the config is resolved here first.
        var routeBasePath = GatheringRouteLoader.GetBasePath();
        var configFolder = Svc.PluginInterface.ConfigDirectory.FullName;
        IceLogging.Info($"Game-thread setup took {timer.ElapsedMilliseconds}ms, starting background load");

        _ = Task.Run(() =>
        {
            var bgTimer = Stopwatch.StartNew();

            ExcelHelper.Init();
            ConsumableInfo.Init();
            FishingPresets.Load(configFolder); // The missions pull these in while they're being built
            MissionHistory.Load(configFolder);
            CosmicProgress.Load(configFolder);
            GatheringRouteLoader.LoadAllRoutes(routeBasePath); // Before the sheets, their startup summary checks the routes
            BuildSheetData();
            UpdateMissingGathering();

            IceLogging.Info($"Background data load took {bgTimer.ElapsedMilliseconds}ms");
        }).ContinueWith(t =>
        {
            if (t.IsFaulted)
            {
                IceLog.Error($"ICE failed to load its data:\n{t.Exception}");
                return;
            }

            // Back on the game thread for config writes, windows, commands and IPC registration
            Svc.Framework.RunOnFrameworkThread(() =>
            {
                if (disposed)
                    return;

                try
                {
                    FinishLoad();
                }
                catch (Exception ex)
                {
                    IceLog.Error($"ICE failed to finish loading:\n{ex}");
                }
            });
        });
    }

    private void FinishLoad()
    {
        var timer = Stopwatch.StartNew();

        ApplySheetDataToConfig();
        Task_Gamba.EnsureGambaWeightsInitialized();
        MigrateConfigSettings();
        CosmicHelper.Task_UpdateRelicMissionInfo();

        // After the sheets load, so AddMissions / etc. see every mission
        IceIpc = new();

        // all the windows
        windowSystem = new();
        mainWindow = new();
        overlayWindow = new();
        statusWindow = new();
        debugWindow = new();
        infoWindow = new();
        nodeEditorWindow = new();
        externalDetails = new();

        IceCmd.Add("/icecosmic", OnCommand, """
            Open plugin interface
            /ice help - shows all commands
            /ice clear - removes all missions
            /ice stop - stops ICE
            /ice start - Starts ICE
            /ice status - Shows/hides the status window
            /ice add | remove | toggle | only 
            /ice flag [id] - Opens the map and marks where the area of gathering is.
            """);
        IceCmd.Add("/ice", OnCommand);
        IceCmd.Add("/IceCosmic", OnCommand);

        Svc.PluginInterface.UiBuilder.Draw += windowSystem.Draw;
        Svc.PluginInterface.UiBuilder.OpenMainUi += OpenMainUi;
        Svc.PluginInterface.UiBuilder.OpenConfigUi += OpenConfigUi;
        Svc.ClientState.TerritoryChanged += OnTerritoryChange;
        // You could already be on a planet by the time we're done loading, and it only tells us about the next change
        OnTerritoryChange(Svc.ClientState.TerritoryType);

        IsReady = true;
        IceLogging.Info($"Game-thread finish took {timer.ElapsedMilliseconds}ms");
    }

    private void OpenMainUi() => mainWindow.IsOpen = true;

    private void OpenConfigUi() => mainWindow.OpenTab(WindowSelection.MiscSettings);

    private void Tick(object _)
    {
        if (!IsReady)
            return;
            
        MissionHistory.SaveIfNeeded();
        CosmicProgress.SaveIfNeeded();
        CosmicProgress.Tick();
        FishingPresets.Tick();
        GatherChillManager.Tick();
        CraftHandler.Tick();
        FishingHandler.Tick();
        IceCosmicExplorationIPC.CheckRelicRunEnded();
        if (Player.Available && PlayerHelper.IsInCosmicZone())
        {
            if (IceThrottler.Throttle("Update Character Stats"))
            {
                CosmicHelper.Task_UpdateRelicMissionInfo();
            }
            DroneBoxLog.Tick();
#if DEBUG
            DroneLocations.Tick();
#endif
            MissionHistory.Watch(); // Before the scheduler, so it still knows what we were doing when it ended
            PlayerHandlers.Tick();
            if (SchedulerMain.State != IceState.Idle)
                SchedulerMain.Tick();
            WeatherForecastHandler.Tick();

            if (C.FakeIncreaseFisher)
            {
                GlamourIpc.SetClownHead();
            }
        }
        else if (!Player.Available && !Task_Travel.ChangingPlanet)
        {
            if (SchedulerMain.State != IceState.Idle)
                PlayerHandlers.DisablePlugin();
            if (PlayerHandlers.PlayerFirstCosmicZone)
                PlayerHandlers.PlayerFirstCosmicZone = false;
        }

        if (PlayerHelper.IsInCosmicZone())
        {
            GenericManager.Tick();
            TextAdvancedManager.Tick();
            YesAlreadyManager.Tick();
        }
        else
        {
            // Going to another planet can take us through other zones, anything else means we left
            if (SchedulerMain.State != IceState.Idle && !Task_Travel.ChangingPlanet)
            {
                SchedulerMain.DisablePlugin();
                RunStatus.Stopped("You're not on one of the planets anymore");
            }
        }

        if (SchedulerMain.State == IceState.Idle && !GenericManager.Pandora_WasRestored)
        {
            if (IceThrottler.Throttle("Turning on pandora features"))
                GenericManager.RestorePandoraStates();
        }
    }

    private void OnTerritoryChange(uint TerritoryId)
    {
        bool isInCosmic = PlayerHelper.IsInCosmicZone();
        if (isInCosmic && !overlayWindow.IsOpen && C.ShowOverlay)
            P.overlayWindow.IsOpen = true;
        else if (!isInCosmic && overlayWindow.IsOpen)
            P.overlayWindow.IsOpen = false;
    }

    private void OnDraw()
    {
        if (IsReady && PlayerHelper.IsInCosmicZone() && Player.Available)
        {
            PictoManager.DrawPicto();
        }
    }

    public void Dispose()
    {
        disposed = true;
        if (IsReady)
        {
            GenericHelpers.Safe(MissionHistory.SaveNow);
            GenericHelpers.Safe(CosmicProgress.SaveNow);
        }
        IsReady = false;
        GenericHelpers.Safe(FishingPresets.Dispose);
        GenericHelpers.Safe(() => Svc.Framework.Update -= Tick);
        GenericHelpers.Safe(() => Svc.PluginInterface.UiBuilder.Draw -= OnDraw);
        if (windowSystem != null)
        {
            GenericHelpers.Safe(() => Svc.PluginInterface.UiBuilder.Draw -= windowSystem.Draw);
            GenericHelpers.Safe(() => Svc.PluginInterface.UiBuilder.OpenMainUi -= OpenMainUi);
            GenericHelpers.Safe(() => Svc.PluginInterface.UiBuilder.OpenConfigUi -= OpenConfigUi);
        }
        GenericHelpers.Safe(() => Svc.ClientState.TerritoryChanged -= OnTerritoryChange);
        GenericHelpers.Safe(TextAdvancedManager.UnlockTA);
        GenericHelpers.Safe(YesAlreadyManager.Unlock);
        GenericHelpers.Safe(GatherChillManager.Resume);
        GenericHelpers.Safe(WahToolsHandler.Dispose);
        GenericHelpers.Safe(Movement.StopRoute);
        GenericHelpers.Safe(PictoService.Dispose);
        GenericHelpers.Safe(ChillCoreMain.Dispose);
    }

    private void OnCommand(string command, string args)
    {
        var subcommands = args.Split(' ');

        if (subcommands.Length == 0 || args == "")
        {
            mainWindow.IsOpen = !mainWindow.IsOpen;
            return;
        }

        var firstArg = subcommands[0];

        if (firstArg.ToLower() == "d" || firstArg.ToLower() == "debug")
        {
            debugWindow.IsOpen = true;
            return;
        }
        else if (firstArg.ToLower() == "i")
        {
            infoWindow.IsOpen = true;
            return;
        }
        else if (firstArg.ToLower() == "nodes")
        {
            nodeEditorWindow.IsOpen = true;
            return;
        }
        else if (firstArg.ToLower() == "s" || firstArg.ToLower() == "settings")
        {
            mainWindow.OpenTab(WindowSelection.MiscSettings);
            return;
        }
        else if (firstArg.ToLower() == "clear")
        {
            foreach (var mission in C.MissionConfig)
            {
                mission.Value.Enabled = false;
            }
            C.Save();
        }
        else if (firstArg.ToLower() == "stop")
        {
            SchedulerMain.DisablePlugin();
        }
        else if (firstArg.ToLower() == "start")
        {
            SchedulerMain.EnablePlugin();
        }
        else if (firstArg.ToLower() == "add")
        {
            uint[] ids = [.. subcommands.Skip(1).Select(uint.Parse)];
            var idSet = new HashSet<uint>(ids);
            if (ids.Length == 0) return;

            foreach (var id in idSet)
            {
                if (C.MissionConfig.TryGetValue(id, out var mission))
                {
                    mission.Enabled = true;
                }
            }
            C.Save();
        }
        else if (firstArg.ToLower() == "remove")
        {
            uint[] ids = [.. subcommands.Skip(1).Select(uint.Parse)];
            var idSet = new HashSet<uint>(ids);
            if (ids.Length == 0) return;

            foreach (var id in idSet)
            {
                if (C.MissionConfig.TryGetValue(id, out var mission))
                {
                    mission.Enabled = false;
                }
            }
            C.Save();
        }
        else if (firstArg.ToLower() == "toggle")
        {
            uint[] ids = [.. subcommands.Skip(1).Select(uint.Parse)];
            var idSet = new HashSet<uint>(ids);
            if (ids.Length == 0) return;

            foreach (var id in idSet)
            {
                if (C.MissionConfig.TryGetValue(id, out var mission))
                {
                    mission.Enabled = !mission.Enabled;
                }
            }
            C.Save();
        }
        else if (firstArg.ToLower() == "only")
        {
            uint[] ids = [.. subcommands.Skip(1).Select(uint.Parse)];
            var idSet = new HashSet<uint>(ids);
            if (ids.Length == 0) return;

            foreach (var mission in C.MissionConfig.Where(x => x.Value.Enabled))
            {
                mission.Value.Enabled = false;
            }
            foreach (var id in idSet)
            {
                if (C.MissionConfig.TryGetValue(id, out var mission))
                {
                    mission.Enabled = true;
                }
            }
        }
        else if (firstArg.ToLower() == "flag")
        {
            if (subcommands.Length != 2) return;
            if (!PlayerHelper.IsInCosmicZone()) return;

            int missionId = int.Parse(subcommands[1]);
            var info = CosmicInfo.Missions.FirstOrDefault(mission => mission.Key == missionId);
            if (info.Value == default) return;
            if (info.Value.MapInfo.MarkerId == 0) return;

            Utils.SetGatheringRing(info.Value.MapInfo.TerritoryId, (int)info.Value.MapInfo.MapPosition.X, (int)info.Value.MapInfo.MapPosition.Y, info.Value.MapInfo.Radius, info.Value.Name);
        }
        else if (firstArg.ToLower() == "help")
        {
            string helpMessage = $"- - ICE Commands Help - - \n" +
                                 $"/ice help - show all available commands\n" +
                                 $"/ice -> opens the main settings\n" +
                                 $"/ice s -> opens the settings menu\n" +
                                 $"/ice status -> shows/hides the status window\n" +
                                 $" - - - Mission specific - - - \n" +
                                 $"/ice stop - Stops ICE\n" +
                                 $"/ice start - starts ICE \n" +
                                 $"The rest of the commands work by doing a single id/multiple in a row \n" +
                                 $"EX. /ice add 10 155 185\n" +
                                 $"/ice add (ids) - enables select missions\n" +
                                 $"/ice remove (ids) - removes/disables select missions\n" +
                                 $"/ice toggle (ids) - toggles select mission ids" +
                                 $"/ice only (ids) - makes only select missions enabled" +
                                 $"/ice flag (id) - opens the map and flags the mission (if it has one).\n";
            Svc.Chat.Print(helpMessage);
        }
        else if (firstArg.ToLower() == "status")
        {
            statusWindow.Show(!statusWindow.IsOpen);
        }
        else if (firstArg.ToLower() == "overlay")
        {
            overlayWindow.IsOpen = false;
            overlayWindow.IsOpen = true;
        }
    }

}
