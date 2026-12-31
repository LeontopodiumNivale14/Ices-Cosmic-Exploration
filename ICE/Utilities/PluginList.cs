using System.Collections.Generic;

namespace ICE.Utilities
{
    /// <summary>What's in Dalamud's plugin list. The ui asks for this every frame, so it only looks once a second</summary>
    internal static class PluginList
    {
        private static readonly Dictionary<string, bool> plugins = []; // Internal name -> is it turned on
        private static long nextCheck;

        /// <summary>This counts if it's turned off too</summary>
        public static bool Installed(string internalName)
        {
            Check();
            return plugins.ContainsKey(internalName);
        }

        public static bool Enabled(string internalName)
        {
            Check();
            return plugins.GetValueOrDefault(internalName);
        }

        private static void Check()
        {
            if (Environment.TickCount64 < nextCheck)
                return;

            nextCheck = Environment.TickCount64 + 1000;
            plugins.Clear();
            // You can have the same one twice (dev version), so it's on if either of them are
            foreach (var plugin in Svc.PluginInterface.InstalledPlugins)
                plugins[plugin.InternalName] = plugins.GetValueOrDefault(plugin.InternalName) || plugin.IsLoaded;
        }
    }
}
