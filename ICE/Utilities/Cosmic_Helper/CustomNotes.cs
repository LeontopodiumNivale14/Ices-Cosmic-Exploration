using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace ICE.Utilities.Cosmic_Helper;

public static partial class CosmicHelper
{
    public class CustomNotes
    {
        public string NoteInfo { get; set; } = "";
        public float SPM { get; set; } = 0;

        // The same note, but split up so you can see it at a glance. The full text is still in NoteInfo
        public TurninState Turnin { get; set; } = TurninState.None; // What the SPM is for, if I know
        public string TurninText { get; set; } = ""; // If it's not only the medal
        public string Solver { get; set; } = "";
        public string Food { get; set; } = "";
        public string Pots { get; set; } = "";
        public string StellarHand { get; set; } = "";
        public string Mastery { get; set; } = "";
        public string Short { get; set; } = "";
    };

    public static Dictionary<uint, CustomNotes> MissionNotes = new();

    public static void CreateMissionNotes()
    {
        var notesDictonary = new Dictionary<uint, CustomNotes>();

        // Dual Class Missions
        AddMissions(notesDictonary, 256f, 
            "I would HIGHLY recommend doing these as you first start out.\n" +
            "Knocks out 2 classes at once, allowing you to double dip and get done quicker.\n" +
            "Make sure the turnin is on silver, gold isn't worth the extra time" +
            "Also, best for A Rank level on Sinus",
            new() { Turnin = TurninState.Silver, Short = "Levels 2 classes at once, so great when you first start out. Also the best one for A Rank level on Sinus" },
            496, 497, 498, 502, 503, 504);

        AddMissions(notesDictonary, 228f, "" +
            "Best fishing mission.... period. Which sucks.\n" +
            "Turnin on silver for best results. Don't do the other dual class, it's not worth\n" +
            "Recommend Raphael Solver",
            new() { Turnin = TurninState.Silver, Solver = "Raphael", Short = "Best fishing mission there is. The other dual class ones aren't worth it" },
            509);

        // Basic Sinus A Ranks
        AddMissions(notesDictonary, 241f, 
            "Best Score Per Minute outside of weather missions",
            new() { Short = "Best one outside of the weather missions" },
            295, 115, 70, 205, 25, 340, 160, 250);

        // Sinus Weather Missions
        AddMissions(notesDictonary, 490f,
            "Best Score Per Minute on Sinus. Ideally you would want to focus these as much as possible.\n" +
            "Aim to complete these on silver, that's the best SPM you'll get with the lv. 100 gear",
            new() { Turnin = TurninState.Silver, Short = "Best one on Sinus, focus these as much as possible. Silver is the best with Lv. 100 gear" },
            31, 32, 76, 77, 121, 122, 166, 167, 211, 212, 256, 257, 301, 302, 346, 347);

        // Sinus A Rank Missions
        AddMissions(notesDictonary, 207f,
            "If you're not doing the dual craft missions (you should be, this is worse), then this is the 2nd best \n" +
            "Aim for silver or gold on this, they average about the same",
            new() { Turnin = TurninState.Silver, TurninText = "Silver or gold, about the same", Short = "2nd best, the dual class missions are better" },
            387, 432);

        // Sinus Critical Missions
        AddMissions(notesDictonary, 406f,
            "Always aim to do criticals when you can for score",
            new() { Short = "Always do criticals when you can" },
            536, 537, 538, 539, 540, 541, 542, 543, 544);

        // Basic Phaenna
        AddMissions(notesDictonary, 336f, 
            "Best Score Per Minute out of weather missions.\n" +
            "Raphael Solver is a hard requirement to reach this",
            new() { Solver = "Raphael (you need it to reach this)", Short = "Best one outside of the weather missions" },
            569, 611, 653, 695, 737, 779, 821, 863);

        // Phaenna Sequence
        AddMissions(notesDictonary, 362f,
            "This set of sequence missions is the best if you're chaining missions \n" +
            "This averages out to being better than a normal mission.",
            new() { Short = "Best one if you're chaining missions, averages out better than a normal one" },
            580, 622, 664, 706, 748, 790, 832, 874);

        // Phaenna Weather
        AddMissions(notesDictonary, 281f,
            "Best Weather missions that are here, not really worth doing over the basic missions IMHO. But The info is here for you",
            new() { Short = "Best weather missions here, but not really worth it over the basic ones" },
            573, 615, 657, 699, 741, 783, 825, 867);

        AddMissions(notesDictonary, 379f,
            "Criticals are always worth doing for score",
            new() { Short = "Criticals are always worth doing" },
            1007, 1008, 1009, 1010, 1011, 1012, 1013, 1014, 1015, 1016, 1017, 1018, 1019, 1020, 1021, 1022, 1023, 1024, 1025, 1026, 1027, 1028, 1029, 1030);

        AddMissions(notesDictonary, 211f,
            "Best general gathering ones to do on Phaenna, not better than dual class.\n" +
            "But if you're sticking around for weather missions, might as well do this.",
            new() { Short = "Best general gathering ones on Phaenna, but not better than dual class. Good while you wait on the weather" },
            909, 951);

        AddMissions(notesDictonary, 437f,
            "Really good weather missions for scoring, if these are up, you typically want to aim to do them.",
            new() { Short = "Really good, do these whenever they're up" },
            917, 959);

        AddMissions(notesDictonary, 392f,
            "Second best weather missions for scoring, still good to focus over the basic A Ranks",
            new() { Short = "Second best weather missions, still better than the basic A Ranks" },
            896, 938);

        // Auxesia (1370+): add AddMissions(...) blocks when you have SPM numbers from in-zone runs.
        // Unlock / quick-level IDs are built automatically — see CosmicMissionLists.cs.
        // If the sheet misses rows, use ManualUnlockAdditions / ManualQuickLevelAdditions there.

        AddMissions(notesDictonary, 342.85f,
            $"Food: All I Pebre HQ\n" +
            $"Pots: Cunning Craftsman's Tisane\n" +
            $"Solver: Macro / Raphael\n" +
            $"3rd best overall, but still great for dronebit farming/easily farmable.",
            new() { Food = "All I Pebre HQ", Pots = "Cunning Craftsman's Tisane", Solver = "Macro / Raphael", Short = "3rd best overall, still great for dronebits and easy to farm" },
            1389, 1417, 1445, 1473, 1501, 1529, 1557, 1585);

        AddMissions(notesDictonary, 383.46f,
            $"Solver: Macro / Raphael\n" +
            $"2nd best / contention for best overall. Only reason why it's not the best is because it's not up all the time\n" +
            $"Still great SPM and great for dronebits",
            new() { Solver = "Macro / Raphael", Short = "2nd best, maybe even the best, but it's not up all the time. Great for dronebits too" },
            1390, 1418, 1446, 1474, 1502, 1530, 1558, 1586);

        AddMissions(notesDictonary, 1700f,
            $"THE BEST one to do period. Like absolutely insane how much they buffed this (it was originally at 1k originally\n" +
            $"Now it's just really dumb MAKE SURE TO SET TO QUICK TURNIN for class score.\n" +
            $"MASTERY\n" +
            $"Set goal to 6,250 in the turnin section for ~19,800 mastery points every 1 minute",
            new() { TurninText = "Quick turnin", Mastery = "Set the goal to 6,250 (~19,800 points every minute)", Short = "THE BEST one to do, period" },
            1621, 1649);

        AddMissions(notesDictonary, 1200,
            $"Class score: Set to Quick Turnin\n" +
            $"Mastery\n" +
            $"Set the score turnin at 50k, or set to quick turnin. You'll probably hit it for both reguardless.\n" +
            $"You'll get ~19-20k mastery points per turnin every 3ish minutes",
            new() { TurninText = "Quick turnin", Mastery = "Set the score to 50k, or quick turnin (~19-20k points per turnin, every 3ish minutes)" },
            1677);

        AddMissions(notesDictonary, 384f,
            $"Food: All I Pebre HQ\n" +
            $"Pots: Cunning Craftsman's Tisane\n" +
            $"Solver: Macro / Raphael\n" +
            $"Probably the best for always being up all the time once you unlock it.\n" +
            $"Set the Stellar Hand usages for x2\n" +
            $"MASTERY\n" +
            $"Set to turnin after x6 crafts, will net you ~30k mastery points every 6 minutes",
            new() { Food = "All I Pebre HQ", Pots = "Cunning Craftsman's Tisane", Solver = "Macro / Raphael", StellarHand = "x2", Mastery = "Turnin after x6 crafts (~30k points every 6 minutes)", Short = "Probably the best one that's always up, once you unlock it" },
            1396, 1424, 1452, 1480, 1508, 1536, 1564, 1592);

        MissionNotes = notesDictonary;
    }

    private static void AddMissions(Dictionary<uint, CustomNotes> dict, float spm, string note, CustomNotes info, params uint[] missionIds)
    {
        info.SPM = spm;
        info.NoteInfo = note;
        foreach (var id in missionIds)
        {
            dict[id] = info;
        }
    }

    /// <summary>Filled by CosmicMissionLists.BuildFromSheet() during startup — not a hand-edited list anymore.</summary>
    public static IEnumerable<uint> QuickLevelList => CosmicMissionLists.QuickLevelList;

    /// <summary>Filled by CosmicMissionLists.BuildFromSheet() during startup — not a hand-edited list anymore.</summary>
    public static IEnumerable<uint> Unlock_MissionList => CosmicMissionLists.UnlockMissionList;

    public class LevelInfo
    {
        public uint Level { get; set; } = 10;
        public List<uint> MissionId { get; set; } = new();
    }
}
