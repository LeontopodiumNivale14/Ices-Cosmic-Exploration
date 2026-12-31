using ChillCore.Gui.Panels;
using ICE.IPC;

namespace ICE.Ui.MainUi.HelpFolder
{
    internal class helpSelect_Required
    {
        private const string PunishRepo = "https://love.puni.sh/ment.json";
        private const string LimianaRepo = "https://raw.githubusercontent.com/NightmareXIV/MyDalamudPlugins/main/pluginmaster.json";

        private static readonly PluginDependency[] Dependencies =
        [
            new("Artisan", "Artisan", PunishRepo, "Crafting. Needed for any of the crafter missions",
                Setup: "If you'd rather use Craft Pivot then that works as well, just pick it as your crafting plugin in Character Settings"),
            new("MappingTheRealm", MappingTheRealmIPC.Name, MappingTheRealmIPC.Repo,
                "Moving around. Needed for botanist/miner/fisher, and for automating the hub activities",
                Setup: "If you'd rather use vnavmesh then that works as well, you just need at least one of them"),
            new("AutoHook", "AutoHook", PunishRepo, "Fishing. Only needed for the fisher missions",
                Setup: "If you'd rather use WahTools then that works as well. If you have both, then pick which one in Character Settings"),

            new("WahTools", WahToolsIPC.Name, WahToolsIPC.Repo, "Fishing, if you'd rather use it than AutoHook", Optional: true),
            new("vnavmesh", NavmeshIPC.Name, NavmeshIPC.Repo, "Backup for moving around, for when MappingTheRealm isn't available", Optional: true),
            new("Stylist", "Stylist", LimianaRepo,
                "Highly recommended for leveling up characters. It'll auto equip gear from your armory/inventory while running Leveling Grind Mode", Optional: true),
        ];

        public static void Draw()
        {
            ImGui.TextWrapped("These are the plugins that this one works with. If you're missing the ones for what you want to do, it will not function properly");
            ImGui.Spacing();

            IntegrationsPanel.Draw(Dependencies);
        }
    }
}
