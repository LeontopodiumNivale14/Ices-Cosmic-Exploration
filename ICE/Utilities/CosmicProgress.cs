using FFXIVClientStructs.FFXIV.Client.Game.WKS;
using ICE.Utilities.Cosmic_Helper;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;

namespace ICE.Utilities
{
    /// <summary>What we last saw for one character</summary>
    internal sealed class CharacterProgress
    {
        /// <summary>In UTC</summary>
        public DateTime When { get; set; }
        public HashSet<uint> Golded { get; set; } = new();
        /// <summary>Done, but not gold</summary>
        public HashSet<uint> Completed { get; set; } = new();
        public Dictionary<uint, CosmicHelper.ClassInfo> Classes { get; set; } = new();
    }

    /// <summary>
    /// The game only tells us about missions/tools/scores while you're on one of the planets. So this remembers the last thing it said for each character,
    /// that way you can still look at it from anywhere else. <br></br>
    /// Has its own file so the config doesn't get huge. While you're on a planet it's always the real thing
    /// </summary>
    internal static class CosmicProgress
    {
        private static Dictionary<ulong, CharacterProgress> characters = new();
        private static ulong owner;

        /// <summary>The character that you're on. Null = we've never seen them on a planet</summary>
        public static CharacterProgress? Current => characters.GetValueOrDefault(owner);

        /// <summary>False = you're looking at what was saved</summary>
        public static bool IsLive { get; private set; }

        /// <summary>Every tick, doesn't matter where you are</summary>
        public static void Tick()
        {
            if (!Player.Available || Player.CID == 0)
                return;

            var character = (ulong)Player.CID;
            if (character != owner)
            {
                owner = character;
                IsLive = false;
                ShowSaved();
            }

            if (!IceThrottler.Throttle("Remember cosmic progress", 1000))
                return;

            if (CanRead())
            {
                Remember();
            }
            else if (IsLive && !PlayerHelper.IsInCosmicZone()) // Loading screens and cutscenes on the planet don't count as leaving
            {
                // Just left. The game could've cleared its own stuff already, so go back to what we know
                IsLive = false;
                ShowSaved();
                Save();
            }
        }

        private static unsafe bool CanRead()
        {
            if (!PlayerHelper.IsInCosmicZone() || !PlayerHelper.IsScreenReady())
                return false;

            var manager = WKSManager.Instance();
            return manager != null && manager->ResearchModule != null && manager->ResearchModule->IsLoaded;
        }

        private static void Remember()
        {
            CosmicHelper.Update_MissionCompletion();

            var now = new CharacterProgress { When = DateTime.UtcNow, Classes = CosmicHelper.Cosmic_ClassInfo() };
            foreach (var (missionId, mission) in CosmicInfo.Missions)
            {
                if (mission.CompletionStatus == CosmicHelper.Status.Gold)
                    now.Golded.Add(missionId);
                else if (mission.CompletionStatus == CosmicHelper.Status.Completed)
                    now.Completed.Add(missionId);
            }

            var before = Current;
            // You can't lose all of them, so the game just isn't done loading yet
            if (before != null && now.Golded.Count + now.Completed.Count == 0 && before.Golded.Count + before.Completed.Count > 0)
            {
                ShowSaved();
                return;
            }

            var changed = before == null || !Same(before, now);
            characters[owner] = now;
            IsLive = true;
            if (changed)
                saveAt ??= DateTime.UtcNow + SaveDelay;
        }

        private static bool Same(CharacterProgress a, CharacterProgress b)
            => a.Golded.SetEquals(b.Golded) && a.Completed.SetEquals(b.Completed)
            && a.Classes.Count == b.Classes.Count
            && a.Classes.All(x => b.Classes.TryGetValue(x.Key, out var other) && Same(x.Value, other));

        private static bool Same(CosmicHelper.ClassInfo a, CosmicHelper.ClassInfo b)
            => a.Score == b.Score && a.Mastery == b.Mastery && a.Stage_Current == b.Stage_Current && a.Stage_Next == b.Stage_Next
            && a.CurrentExp.Count == b.CurrentExp.Count
            && a.CurrentExp.All(x => b.CurrentExp.TryGetValue(x.Key, out var other)
                && x.Value.Current == other.Current && x.Value.Needed == other.Needed && x.Value.Max == other.Max);

        // Puts it back on the missions themselves, so every page has it
        private static void ShowSaved()
        {
            var saved = Current;
            foreach (var (missionId, mission) in CosmicInfo.Missions)
            {
                mission.CompletionStatus = saved == null ? CosmicHelper.Status.None
                    : saved.Golded.Contains(missionId) ? CosmicHelper.Status.Gold
                    : saved.Completed.Contains(missionId) ? CosmicHelper.Status.Completed
                    : CosmicHelper.Status.None;
            }
        }

        #region File

        // Score and tool xp change with every mission, no need to write it every single time
        private static readonly TimeSpan SaveDelay = TimeSpan.FromSeconds(30);

        private static readonly object fileLock = new();
        private static string? file;
        private static DateTime? saveAt;
        private static int saveNumber, lastWritten;

        /// <summary>Only while the plugin is still loading, since this doesn't run on the game thread</summary>
        public static void Load(string folder)
        {
            characters = new();
            owner = 0;
            IsLive = false;
            saveAt = null;

            var path = Path.Combine(folder, "CosmicProgress.json");
            try
            {
                if (File.Exists(path))
                    characters = JsonSerializer.Deserialize<Dictionary<ulong, CharacterProgress>>(File.ReadAllText(path)) ?? new();
                file = path;
            }
            catch (JsonException e)
            {
                // It fills itself back up the next time you're on a planet, but keep the old one just in case
                characters = new();
                GenericHelpers.Safe(() => File.Copy(path, $"{path}.broken", true));
                file = path;
                IceLogging.Error($"Couldn't read the saved progress, there's a copy of it at {path}.broken: {e.Message}", "Cosmic Progress");
            }
            catch (Exception e)
            {
                // No file = it doesn't save, so whatever is in there doesn't get overwritten
                characters = new();
                file = null;
                IceLogging.Error($"Couldn't load the saved progress, so it's not going to get saved this time: {e.Message}", "Cosmic Progress");
            }
        }

        /// <summary>Every tick, so it doesn't write the file for every single thing</summary>
        public static void SaveIfNeeded()
        {
            if (saveAt is { } due && DateTime.UtcNow >= due)
                Save();
        }

        private static void Save()
        {
            var (text, number) = NextSave();
            _ = Task.Run(() => Write(text, number));
        }

        /// <summary>For when the plugin is closing, so this one waits for it</summary>
        public static void SaveNow()
        {
            if (saveAt == null && !IsLive)
                return;

            var (text, number) = NextSave();
            Write(text, number);
        }

        // Has to be turned into text on the game thread, since it can change while it's getting written
        private static (string Text, int Number) NextSave()
        {
            saveAt = null;
            return (JsonSerializer.Serialize(characters), ++saveNumber);
        }

        private static void Write(string text, int number)
        {
            lock (fileLock)
            {
                // A newer one already got in before this
                if (file == null || number < lastWritten)
                    return;
                lastWritten = number;

                try
                {
                    File.WriteAllText($"{file}.new", text);
                    File.Move($"{file}.new", file, true);
                }
                catch (Exception e)
                {
                    IceLogging.Error($"Couldn't save the progress: {e.Message}", "Cosmic Progress");
                }
            }
        }

        #endregion
    }
}
