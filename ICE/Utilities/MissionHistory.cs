using ICE.Scheduler;
using ICE.Scheduler.Handlers;
using ICE.Scheduler.Tasks;
using ICE.Utilities.Cosmic_Helper;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using MissionRank = FFXIVClientStructs.FFXIV.Client.Game.WKS.WKSMissionModule.MissionRank;

namespace ICE.Utilities
{
    /// <summary>How a mission ended. These are saved by name</summary>
    internal enum AttemptResult { NotTurnedIn, Bronze, Silver, Gold, Master, RedAlert, Unknown }

    /// <param name="When">When it ended, in UTC</param>
    /// <param name="Seconds">Null if we didn't see it start (the plugin got loaded in the middle of it)</param>
    /// <param name="Score">Null if it doesn't have one</param>
    /// <param name="Reason">Why ICE had to end it early</param>
    internal sealed record Attempt(uint MissionId, DateTime When, double? Seconds, uint? Score, AttemptResult Result, bool ByHand, string Reason);

    /// <summary>
    /// The last missions that you did, and how they went. Has its own file so the config doesn't get huge. <br></br>
    /// This only watches which mission you're on, so it doesn't matter how it got started or ended. The times for score per minute are separate from this (TurninRecords)
    /// </summary>
    internal static class MissionHistory
    {
        public const int MaxPerMission = 100;

        // Longer than this without seeing anything = you were on a different planet, or disconnected
        private static readonly TimeSpan LongestGap = TimeSpan.FromSeconds(10);
        private static readonly TimeSpan SaveDelay = TimeSpan.FromSeconds(5);

        private static readonly Dictionary<uint, List<Attempt>> attempts = new();

        /// <summary>Goes up whenever something changed</summary>
        public static int Version { get; private set; }

        public static IEnumerable<Attempt> All => attempts.Values.SelectMany(x => x);

        /// <summary>Oldest one first</summary>
        public static IReadOnlyList<Attempt> For(uint missionId) => attempts.TryGetValue(missionId, out var list) ? list : [];

        public static void Clear()
        {
            attempts.Clear();
            Changed();
        }

        private static void Add(Attempt attempt)
        {
            if (!attempts.TryGetValue(attempt.MissionId, out var list))
                attempts[attempt.MissionId] = list = [];
            list.Add(attempt);
            if (list.Count > MaxPerMission)
                list.RemoveRange(0, list.Count - MaxPerMission);
        }

        private static void Changed()
        {
            Version++;
            saveAt ??= DateTime.UtcNow + SaveDelay;
        }

        #region Watching

        private sealed class Running
        {
            public uint MissionId;
            public DateTime Start, LastSeen;
            public bool SawStart;
            public uint Score;
            public MissionRank Rank;
            public IceState State;
            public bool Reroll;
            public string Reason = string.Empty;
        }

        private static Running? running;
        private static DateTime lastWithout; // The last time we saw you without a mission

        /// <summary>Every tick while you're on one of the planets</summary>
        public static void Watch()
        {
            var now = DateTime.UtcNow;
            var missionId = CosmicHelper.CurrentLunarMission;

            if (running != null && running.MissionId != missionId)
            {
                Finish(running, now - running.LastSeen > LongestGap);
                running = null;
                lastWithout = now;
            }

            if (missionId == 0)
            {
                lastWithout = now;
                return;
            }

            running ??= new() { MissionId = missionId, Start = now, SawStart = now - lastWithout < LongestGap };
            running.LastSeen = now;
            running.State = SchedulerMain.State;
            running.Reroll = running.State == IceState.AbandonMission && Task_AbandonMission.ForceAbandon;

            // They get cleared when it ends, and that could be a bit before the mission itself is gone. The one from the last mission can still be there right at the start though
            var justStarted = now - running.Start < TimeSpan.FromSeconds(2);
            var score = CosmicHandler.GetScore();
            if (score != 0 || justStarted)
                running.Score = score;
            var rank = Task_CheckScore.CurrentRank();
            if (rank != MissionRank.None || justStarted)
                running.Rank = rank;
        }

        /// <summary>Why it's about to end early</summary>
        public static void Ending(string why)
        {
            if (running != null)
                running.Reason = why;
        }

        private static void Finish(Running run, bool lost)
        {
            if (run.Reroll || !CosmicInfo.Missions.TryGetValue(run.MissionId, out var info))
                return;

            var byHand = run.State is IceState.Idle or IceState.ManualMode;
            uint? score = HasScore(info) && run.Score > 0 ? run.Score : null;
            var result = lost ? AttemptResult.NotTurnedIn : ResultOf(run, info, byHand);

            // Picked it up and dropped it again, so that's you rerolling
            if (byHand && !lost && result == AttemptResult.NotTurnedIn && run.Score == 0)
                return;

            var reason = lost ? "You left the planet or got disconnected" : run.State == IceState.AbandonMission ? run.Reason : string.Empty;
            Add(new(run.MissionId, run.LastSeen, run.SawStart ? Math.Round((run.LastSeen - run.Start).TotalSeconds, 1) : null, score, result, byHand, reason));
            Changed();
        }

        private static AttemptResult ResultOf(Running run, CosmicInfo.MissionEntry info, bool byHand)
        {
            // These don't have a rank
            if (info.IsCritical)
            {
                if (run.State == IceState.TurninMission)
                    return AttemptResult.RedAlert;
                if (!byHand)
                    return AttemptResult.NotTurnedIn;
                if (!HasScore(info))
                    return AttemptResult.Unknown;
                return run.Score > 0 && run.Score >= info.ScoreInfo.Bronze ? AttemptResult.RedAlert : AttemptResult.NotTurnedIn;
            }

            return (int)run.Rank switch
            {
                6 => AttemptResult.Master, // Same as Task_TurninMission
                (int)MissionRank.Gold => AttemptResult.Gold,
                (int)MissionRank.Silver => AttemptResult.Silver,
                (int)MissionRank.Bronze => AttemptResult.Bronze,
                _ => AttemptResult.NotTurnedIn,
            };
        }

        /// <summary>Time attack goes by the time that's left, and gathering red alerts only want the items</summary>
        public static bool HasScore(CosmicInfo.MissionEntry info)
            => !info.Attributes.HasFlag(MissionAttributes.Score_TimeRemaining) && (!info.IsCritical || info.Attributes.HasFlag(MissionAttributes.Craft));

        #endregion

        #region File

        private const string FileHeader = "# mission,ended,seconds,score,result,by hand,reason";

        private static readonly object fileLock = new();
        private static string? file;
        private static DateTime? saveAt;
        private static int saveNumber, lastWritten;

        /// <summary>Only while the plugin is still loading, since this doesn't run on the game thread</summary>
        public static void Load(string folder)
        {
            attempts.Clear();
            running = null;
            lastWithout = default;
            saveAt = null;

            var path = Path.Combine(folder, "MissionHistory.csv");
            try
            {
                if (File.Exists(path))
                {
                    var broken = 0;
                    foreach (var line in File.ReadLines(path))
                    {
                        if (line.Length == 0 || line[0] == '#')
                            continue;
                        if (Read(line) is { } attempt)
                            Add(attempt);
                        else
                            broken++;
                    }

                    // Keeps everything that it can still read, and the old file in case you want to look at it
                    if (broken > 0)
                    {
                        File.Copy(path, $"{path}.broken", true);
                        IceLogging.Error($"{broken} lines in the mission history couldn't be read, there's a copy of the file at {path}.broken", "Mission History");
                    }
                }
                file = path;
            }
            catch (Exception e)
            {
                // No file = it doesn't save, so whatever is in there doesn't get overwritten
                file = null;
                IceLogging.Error($"Couldn't load the mission history, so it's not going to get saved this time: {e.Message}", "Mission History");
            }
            Version++;
        }

        private static Attempt? Read(string line)
        {
            var parts = line.Split(',', 7);
            if (parts.Length != 7
                || !uint.TryParse(parts[0], out var mission)
                || !long.TryParse(parts[1], out var ended) || ended is < 0 or > 253402300799
                || !Enum.TryParse<AttemptResult>(parts[4], out var result) || !Enum.IsDefined(result))
                return null;

            double? seconds = null;
            if (parts[2].Length > 0)
            {
                if (!double.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out var time) || !(time >= 0 && time < TimeSpan.MaxValue.TotalSeconds))
                    return null;
                seconds = time;
            }

            uint? score = null;
            if (parts[3].Length > 0)
            {
                if (!uint.TryParse(parts[3], out var number))
                    return null;
                score = number;
            }
            return new(mission, DateTimeOffset.FromUnixTimeSeconds(ended).UtcDateTime, seconds, score, result, parts[5] == "1", parts[6]);
        }

        private static string ToLine(Attempt x) => FormattableString.Invariant(
            $"{x.MissionId},{new DateTimeOffset(x.When).ToUnixTimeSeconds()},{x.Seconds},{x.Score},{x.Result},{(x.ByHand ? 1 : 0)},{x.Reason.ReplaceLineEndings(" ")}");

        /// <summary>Every tick, so it doesn't write the file for every single thing</summary>
        public static void SaveIfNeeded()
        {
            if (saveAt is not { } due || DateTime.UtcNow < due)
                return;

            var (all, number) = NextSave();
            _ = Task.Run(() => Write(all, number));
        }

        /// <summary>For when the plugin is closing, so this one waits for it</summary>
        public static void SaveNow()
        {
            if (saveAt == null)
                return;

            var (all, number) = NextSave();
            Write(all, number);
        }

        private static (Attempt[] All, int Number) NextSave()
        {
            saveAt = null;
            return (All.ToArray(), ++saveNumber);
        }

        private static void Write(Attempt[] all, int number)
        {
            lock (fileLock)
            {
                // A newer one already got in before this
                if (file == null || number < lastWritten)
                    return;
                lastWritten = number;

                try
                {
                    var text = new StringBuilder(FileHeader).Append('\n');
                    foreach (var attempt in all)
                        text.Append(ToLine(attempt)).Append('\n');
                    File.WriteAllText($"{file}.new", text.ToString());
                    File.Move($"{file}.new", file, true);
                }
                catch (Exception e)
                {
                    IceLogging.Error($"Couldn't save the mission history: {e.Message}", "Mission History");
                }
            }
        }

        #endregion
    }
}
