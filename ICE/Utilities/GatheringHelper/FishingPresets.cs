using ICE.Utilities.Cosmic_Helper;
using ICE.Utility_Ex;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace ICE.Utilities.GatheringHelper;

public class FishingPresetFile
{
    /// <summary>When the file was saved, in UTC. The one on GitHub only gets used if it isn't older than the one inside of the plugin</summary>
    public DateTime Updated { get; set; }
    public List<FishingPresetEntry> Presets { get; set; } = new();
}

public class FishingPresetEntry
{
    public uint Id { get; set; }
    /// <summary>Only here so the file is readable, nothing uses it</summary>
    public string Name { get; set; } = string.Empty;
    public string Preset { get; set; } = string.Empty;
}

/// <summary>
/// The autohook preset of every fishing mission. They're all in Resources/FishingPresets.json, which is used twice: <br></br>
/// - It's built into the plugin, so there's always something that works <br></br>
/// - ICE downloads it from the main branch on GitHub every so often, so changing it there updates everyone without a release
/// </summary>
public static class FishingPresets
{
    private const string FileName = "FishingPresets.json";
    private const string RepoFile = "LeontopodiumNivale14/Ices-Cosmic-Exploration/{0}Main-Branch/ICE/Resources/" + FileName;
    private static readonly string DownloadUrl = "https://raw.githubusercontent.com/" + string.Format(RepoFile, "");
    public static readonly string EditUrl = "https://github.com/" + string.Format(RepoFile, "edit/");

    private static readonly TimeSpan CheckEvery = TimeSpan.FromHours(4);
    private static readonly TimeSpan RetryAfter = TimeSpan.FromMinutes(30);

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping, // Otherwise every + in a preset turns into \u002B
    };

    private static readonly CancellationTokenSource Closing = new();
    private static readonly HttpClient Http = new(new HttpClientHandler { AutomaticDecompression = DecompressionMethods.All }) { Timeout = TimeSpan.FromSeconds(30) };

    private static Dictionary<uint, string> builtIn = new();
    private static Dictionary<uint, string> current = new();
    private static DateTime newestOwn; // Of the file inside of the plugin, or the one you saved from the editor if that's newer
    private static string savedPath = string.Empty;
    private static string? lastETag;
    private static DateTime nextCheck = DateTime.MinValue;

    public static IReadOnlyDictionary<uint, string> All => current;
    public static bool Has(uint missionId) => current.ContainsKey(missionId);

    public static bool IsChecking { get; private set; }
    public static string Status { get; private set; } = "Using the presets that came with the plugin";

    // ── Loading ──────────────────────────────────────────────────────────────

    /// <summary>Runs off the game thread, before the missions are built</summary>
    public static void Load(string configFolder)
    {
        savedPath = Path.Combine(configFolder, FileName);

        try
        {
            using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream($"ICE.Resources.{FileName}")!;
            using var reader = new StreamReader(stream);
            var file = Read(reader.ReadToEnd());
            builtIn = ToDictionary(file);
            newestOwn = file.Updated;
        }
        catch (Exception ex)
        {
            IceLogging.Error($"Couldn't load the built in fishing presets: {ex}");
        }

        current = new(builtIn);

        // What we downloaded last time, so being offline doesn't put you back on the old ones
        try
        {
            if (!File.Exists(savedPath))
                return;

            var file = Read(File.ReadAllText(savedPath));
            if (file.Updated < newestOwn)
                return;

            current = ToDictionary(file);
            Status = $"Using the presets from {Date(file)}";
        }
        catch (Exception ex)
        {
            IceLogging.Warning($"Couldn't load the downloaded fishing presets, using the built in ones: {ex.Message}");
        }
    }

    private static FishingPresetFile Read(string json)
    {
        var file = JsonSerializer.Deserialize<FishingPresetFile>(json, JsonOptions);
        if (file?.Presets is not { Count: > 0 })
            throw new InvalidDataException("There's no presets in it");

        file.Updated = file.Updated.ToUniversalTime();
        return file;
    }

    /// <summary>The file is the whole list, so a mission that isn't in it has no preset. A preset that's broken uses the built in one instead</summary>
    private static Dictionary<uint, string> ToDictionary(FishingPresetFile file)
    {
        var presets = new Dictionary<uint, string>();
        foreach (var entry in file.Presets)
        {
            var preset = entry.Preset?.Trim() ?? string.Empty;
            if (IsValid(preset, out var problem))
            {
                presets[entry.Id] = preset;
                continue;
            }

            IceLogging.Warning($"Fishing preset for [{entry.Id}] {entry.Name} can't be used: {problem}");
            if (builtIn.TryGetValue(entry.Id, out var backup))
                presets.TryAdd(entry.Id, backup);
        }

        return presets;
    }

    /// <summary>Unpacks it the same way autohook does, that catches one that didn't get copied all the way</summary>
    public static bool IsValid(string preset, out string problem)
    {
        problem = string.Empty;
        var split = preset.IndexOf('_');
        if (!preset.StartsWith("AH") || split < 0)
        {
            problem = "it's not an autohook preset (those start with AH)";
            return false;
        }
        if (preset.StartsWith("AHSF"))
        {
            problem = "it's a spearfishing preset";
            return false;
        }

        try
        {
            var data = Convert.FromBase64String(preset[(split + 1)..]);
            using var packed = new MemoryStream(data);
            bool isGzip = data is [0x1f, 0x8b, ..];
            using Stream unpacked = isGzip ? new GZipStream(packed, CompressionMode.Decompress) : new BrotliStream(packed, CompressionMode.Decompress);
            using var json = JsonDocument.Parse(unpacked);
            return true;
        }
        catch (Exception)
        {
            problem = "it's broken, part of it could be missing";
            return false;
        }
    }

    // ── Updating ─────────────────────────────────────────────────────────────

    public static void Tick()
    {
        if (C.AutoUpdateFishingPresets && DateTime.UtcNow >= nextCheck)
            CheckNow();
    }

    public static void CheckNow()
    {
        if (IsChecking)
            return;

        IsChecking = true;
        nextCheck = DateTime.UtcNow + CheckEvery;
        _ = Task.Run(Check);
    }

    private static async Task Check()
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, DownloadUrl);
            if (lastETag != null)
                request.Headers.TryAddWithoutValidation("If-None-Match", lastETag);

            using var response = await Http.SendAsync(request, Closing.Token).ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.NotModified)
            {
                Status = $"Up to date (checked at {DateTime.Now:HH:mm})";
                return;
            }
            if (response.StatusCode == HttpStatusCode.NotFound)
                throw new FileNotFoundException("the file isn't on GitHub");
            response.EnsureSuccessStatusCode();

            var json = await response.Content.ReadAsStringAsync(Closing.Token).ConfigureAwait(false);
            var file = Read(json);
            var presets = ToDictionary(file);
            var eTag = response.Headers.ETag?.ToString();

            // The missions and the config are only changed on the game thread
            await Svc.Framework.RunOnFrameworkThread(() => UseDownloaded(file, presets, json, eTag)).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (Closing.IsCancellationRequested) { }
        catch (Exception ex)
        {
            nextCheck = DateTime.UtcNow + RetryAfter;
            Status = $"Couldn't update them ({DateTime.Now:HH:mm}): {ex.Message}";
            IceLogging.Warning($"Couldn't update the fishing presets: {ex.Message}");
        }
        finally
        {
            IsChecking = false;
        }
    }

    private static void UseDownloaded(FishingPresetFile file, Dictionary<uint, string> presets, string json, string? eTag)
    {
        if (Closing.IsCancellationRequested)
            return;

        if (HasChanges)
        {
            Status = "Not updated, there's changes in the preset editor that aren't saved";
            return;
        }
        if (file.Updated < newestOwn)
        {
            Status = $"The ones on GitHub are older ({Date(file)}), so they're not used";
            return;
        }

        var changed = presets.Keys.Union(current.Keys)
            .Count(id => presets.GetValueOrDefault(id) != current.GetValueOrDefault(id));

        lastETag = eTag;
        current = presets;
        ApplyToMissions();
        Status = changed == 0
            ? $"Up to date (checked at {DateTime.Now:HH:mm})"
            : $"Updated {changed} {(changed == 1 ? "preset" : "presets")} at {DateTime.Now:HH:mm}";
        IceLogging.Info($"Fishing presets from {Date(file)}, {changed} changed");

        // Off the game thread, it's a few hundred KB
        _ = Task.Run(() =>
        {
            try
            {
                var temp = savedPath + ".tmp";
                File.WriteAllText(temp, json);
                File.Move(temp, savedPath, true);
            }
            catch (Exception ex)
            {
                IceLogging.Warning($"Couldn't save the downloaded fishing presets: {ex.Message}");
            }
        });
    }

    private static void ApplyToMissions()
    {
        foreach (var missionId in CosmicInfo.Missions.Keys)
            ApplyToMission(missionId);
    }

    private static void ApplyToMission(uint missionId)
    {
        if (!CosmicInfo.Missions.TryGetValue(missionId, out var mission) || mission.FishInfo == null)
            return;

        mission.FishInfo.AHPresets = For(missionId);

        // Same as on load: if you didn't pick one of your own, it uses ours as soon as there is one
        if (mission.FishPresets.Count > 0 && C.MissionConfig.TryGetValue(missionId, out var config)
            && !config.Use_BuildinPreset && config.AutoHookPresetName == string.Empty)
        {
            config.Use_BuildinPreset = true;
            C.SaveDebounced();
        }
    }

    public static List<string> For(uint missionId) => current.TryGetValue(missionId, out var preset) ? [preset] : [];

    private static string Date(FishingPresetFile file) => $"{file.Updated.ToLocalTime():MMM d, HH:mm}";

    public static void Dispose() => Closing.Cancel();

    // ── Editing (debug window) ───────────────────────────────────────────────

    /// <summary>Missions you've changed and haven't saved yet. Nothing gets downloaded over them</summary>
    public static readonly HashSet<uint> Changed = new();
    public static bool HasChanges => Changed.Count > 0;

    /// <param name="preset">Null = no preset</param>
    public static void Set(uint missionId, string? preset)
    {
        if (preset == null)
            current.Remove(missionId);
        else
            current[missionId] = preset;

        Changed.Add(missionId);
        ApplyToMission(missionId);
    }

    /// <summary>Everything as the json that goes in the repo</summary>
    public static string Export(DateTime updated)
    {
        var file = new FishingPresetFile
        {
            // Without the milliseconds
            Updated = new DateTime(updated.Year, updated.Month, updated.Day, updated.Hour, updated.Minute, updated.Second, DateTimeKind.Utc),
            Presets = current.OrderBy(x => x.Key).Select(x => new FishingPresetEntry
            {
                Id = x.Key,
                Name = CosmicInfo.Missions.TryGetValue(x.Key, out var mission) ? mission.Name : string.Empty,
                Preset = x.Value,
            }).ToList(),
        };
        return JsonSerializer.Serialize(file, JsonOptions);
    }

    public static void SaveTo(string path)
    {
        var now = DateTime.UtcNow;
        File.WriteAllText(path, Export(now));
        MarkSaved(now);
    }

    /// <summary>Also keeps the older ones on GitHub from replacing what you just saved, until you've put it up there</summary>
    public static void MarkSaved(DateTime updated)
    {
        newestOwn = new DateTime(updated.Ticks - updated.Ticks % TimeSpan.TicksPerSecond, DateTimeKind.Utc);
        lastETag = null;
        Changed.Clear();
    }

    /// <summary>Back to the file, drops everything that isn't saved</summary>
    public static void Discard(string path)
    {
        if (File.Exists(path))
            current = ToDictionary(Read(File.ReadAllText(path)));
        else
            Load(Path.GetDirectoryName(savedPath)!);

        Changed.Clear();
        ApplyToMissions();
    }
}
