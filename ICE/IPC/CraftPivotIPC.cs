using ChillCore.IPC;
using System.Text.Json;

namespace ICE.IPC
{
    /// <summary>
    /// Calls for Craft Pivot (v1). It crafts whatever is selected in the crafting log, and uses the food/medicine that's saved on its side. <br></br>
    /// There isn't a way to hand it settings yet, so what ICE does about that is all in <see cref="CraftPivotHandler"/>
    /// </summary>
    public class CraftPivotIPC
    {
        public const string Name = "Craft Pivot";
        private const string InternalName = "CraftPivot";
        private const int SupportedVersion = 1;

        public CraftPivotIPC() => IceIPC.Init(this, "CraftPivot.V1", SafeWrapper.AnyException);

        [IceIPC] public readonly Func<int> ApiVersion = null!;
        [IceIPC("GetState")] public readonly Func<string?> GetStateJson = null!;
        [IceIPC] public readonly Func<uint, int, bool> StartCrafting = null!;
        [IceIPC] public readonly Func<uint, int, bool> StartAuto = null!;
        [IceIPC] public readonly Func<bool> Stop = null!;

        /// <summary>In the plugin list at all, so this counts if it's turned off too</summary>
        public bool Installed
        {
            get { CheckPluginList(); return installed; }
        }

        /// <summary>Installed + turned on</summary>
        public bool Enabled
        {
            get { CheckPluginList(); return enabled; }
        }

        private bool installed;
        private bool enabled;
        private long nextListCheck;

        // The ui asks for this every frame, so once a second is plenty
        private void CheckPluginList()
        {
            if (Environment.TickCount64 < nextListCheck)
                return;

            nextListCheck = Environment.TickCount64 + 1000;
            var found = Svc.PluginInterface.InstalledPlugins.Where(x => x.InternalName == InternalName).ToList();
            installed = found.Count > 0;
            enabled = found.Any(x => x.IsLoaded);
        }

        /// <summary>It's loaded, and it's a version that we know how to talk to</summary>
        public bool Available => ApiVersion() == SupportedVersion;

        private State? lastState;
        private long lastRead = long.MinValue;

        /// <summary>
        /// What it's up to right now, null if it's not there. <br></br>
        /// This gets checked every frame while crafting, so it only asks again every 100ms
        /// </summary>
        public State? GetState(bool force = false)
        {
            var now = Environment.TickCount64;
            if (!force && lastRead != long.MinValue && now - lastRead < 100)
                return lastState;

            lastRead = now;
            lastState = Read();
            return lastState;
        }

        private State? Read()
        {
            if (!Available || GetStateJson() is not { Length: > 0 } json)
                return null;

            try
            {
                return JsonSerializer.Deserialize<State>(json);
            }
            catch (JsonException e)
            {
                if (IceThrottler.Throttle("Craft Pivot: Bad state", 10_000))
                    IceLogging.Error($"Couldn't read the state from Craft Pivot: {e.Message}\n{json}", "[Craft Pivot]");
                return null;
            }
        }

        // Only the parts that we use. Anything that it doesn't know at the time can be null
        public class State
        {
            public uint? RecipeId { get; set; }
            public bool? Crafting { get; set; }
            public bool? Transitioning { get; set; }
            public int? Step { get; set; }
            public bool? Solving { get; set; }
            public bool? Auto { get; set; }
            public bool? Waiting { get; set; }
            public string? Message { get; set; }
            public BatchInfo? Batch { get; set; }
            public Result? LastResult { get; set; }
        }

        public class BatchInfo
        {
            public uint? RecipeId { get; set; }
            public int? Done { get; set; }
            public int? Total { get; set; }
            public bool? UseAuto { get; set; }
        }

        public class Result
        {
            public long? Sequence { get; set; }
            public bool? Success { get; set; }
        }
    }
}
