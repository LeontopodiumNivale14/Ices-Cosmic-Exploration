using Dalamud.Interface;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Utility.Raii;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using ICE.Enums;
using ICE.IPC;
using ICE.Utility_Ex;
using Lumina.Excel.Sheets;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using static ICE.ConfigFiles.Config;

namespace ICE.Utilities.Cosmic_Helper;

public static unsafe partial class CosmicHelper
{
    public static readonly int MinimumLevel = 10;
    public static readonly int MaximumLevel = Player.MaxLevel;
    public static readonly float ImageSize = 24;

    // Relic XP bar cap (highest stage across all moons + overcap headroom).
    public static readonly float MaxRelicExpStatus = MoonRegistery.MaxRelicExpBarCap;

    // Shared cosmo credits (45690) — not the per-planet gamba tokens. Use this instead of hardcoding the ID.
    public const uint CosmoCreditItemId = 45690;

    public static readonly List<uint> CrafterJobList = [8, 9, 10, 11, 12, 13, 14, 15];
    public static readonly List<uint> GatheringJobList = [16, 17, 18];
    public static readonly List<uint> SupportedJobs = [8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18];

    public static Dictionary<CosmicWeather, ISharedImmediateTexture> WeatherIconDict = new();

    public class JobClass
    {
        public JobFilter JobFlag { get; set; } = JobFilter.None;
        public string JobName { get; set; } = "???";
        public string shortName { get; set; } = "???";
        public ISharedImmediateTexture JobIcon { get; set; }
    }
    public static Dictionary<uint, JobClass> ClassInfoDict = new()
    {
        [8] = new() { JobFlag = JobFilter.CRP },
        [9] = new() { JobFlag = JobFilter.BSM },
        [10] = new() { JobFlag = JobFilter.ARM },
        [11] = new() { JobFlag = JobFilter.GSM },
        [12] = new() { JobFlag = JobFilter.LTW },
        [13] = new() { JobFlag = JobFilter.WVR },
        [14] = new() { JobFlag = JobFilter.ALC },
        [15] = new() { JobFlag = JobFilter.CUL },
        [16] = new() { JobFlag = JobFilter.MIN },
        [17] = new() { JobFlag = JobFilter.BTN },
        [18] = new() { JobFlag = JobFilter.FSH },
    };

    public static string GetJobName(uint jobId)
    {
        return jobId switch
        {
            8 => "Carpenter",
            9 => "Blacksmith",
            10 => "Armorer",
            11 => "Goldsmith",
            12 => "Leatherworker",
            13 => "Weaver",
            14 => "Alchemist",
            15 => "Culinarian",
            16 => "Miner",
            17 => "Botanist",
            18 => "Fisher",
            _ => "Unknown"
        };
    }


    /// <summary>
    /// Currently contains all the WKSMissionLotterySpecialCond values that are weather based
    /// MAKE SURE. TO UPDATE THIS. COME NEW MOON
    /// </summary>
    public static readonly HashSet<uint> WeatherSelection = new() { 13, 14, 15, 16, 23, 24 };

    public static Dictionary<CosmicWeather, int> WeatherIds = new()
    {
        [CosmicWeather.UmbralWind] = 60219,
        [CosmicWeather.MoonDust] = 60222,
        [CosmicWeather.Clouds] = 60203,
        [CosmicWeather.Rain] = 60207,
        [CosmicWeather.ClearSkies] = 60201,
        [CosmicWeather.FairSkies] = 60202,
    };

    public static Dictionary<uint, uint> MissionScoreDict = new(); // MissionID -> Score

    // Load the CSV file
    public static void LoadMissionScores()
    {
        MissionScoreDict.Clear();

        var assembly = Assembly.GetExecutingAssembly();
        var resourceName = "ICE.Resources.MissionScores.csv";

        using var stream = assembly.GetManifestResourceStream(resourceName);
        if (stream == null)
        {
            IceLog.Error($"Failed to find embedded CSV: {resourceName}");
            return;
        }

        using var reader = new StreamReader(stream);
        bool headerSkipped = false;
        while (!reader.EndOfStream)
        {
            var line = reader.ReadLine();
            if (!headerSkipped)
            {
                headerSkipped = true;
                continue; // Skip header
            }

            var parts = line.Split(',');
            if (parts.Length >= 4 &&
                uint.TryParse(parts[0].Trim(), out uint missionId) &&
                uint.TryParse(parts[3].Trim(), out uint score))
            {
                MissionScoreDict[missionId] = score;
            }
        }
    }

    public class XPType
    {
        public int CurrentXP { get; set; }
        public int NeededXP { get; set; }
    }

    public static Dictionary<uint, List<uint>> MissionUnlock = new()
    {
        [499] = new() { 82, 397 },
        [500] = new() { 217, 397 },
        [501] = new() { 262, 397 },
        [505] = new() { 37, 442 },
        [506] = new() { 127, 442 },
        [507] = new() { 307, 442 },
        [510] = new() { 172, 487 },
        [511] = new() { 352, 487 }
    };
}
