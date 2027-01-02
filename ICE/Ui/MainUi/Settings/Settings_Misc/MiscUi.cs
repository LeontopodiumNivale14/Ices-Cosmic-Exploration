using ChillCore.Gui.Settings;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using ICE.Sounds;
using static ICE.ConfigFiles.Config;

namespace ICE.Ui.MainUi.Settings.Settings_Misc;

public static partial class SettingsUi
{
    private static SettingsPage Notifications() => new(General, "Notifications",
        new("When it stops",
            Toggle("Play a sound", () => C.PlaySoundAlert, v => C.PlaySoundAlert = v, "", "alert", "stop when"),
            Slider("Volume", () => C.SoundVolume * 100f, v => C.SoundVolume = v / 100f, 0f, 100f, "%.0f%%", "", "sound").Under(() => C.PlaySoundAlert),
            SettingEntry.Button("Try it out", "Play", () => _ = SoundPlayer.PlaySoundAsync(), "", "test", "sound", "alert").Under(() => C.PlaySoundAlert)),
        new("Notification Master",
            Warning("You don't have Notification Master, so these don't do anything yet", () => !P.NotificationIPC.Installed),
            Toggle("Flash the taskbar icon", () => C.Notification_FlashTaskbar, v => C.Notification_FlashTaskbar = v, "", "stopped"),
            Toggle("Send a toast message when stopped", () => C.Notification_Toast, v => C.Notification_Toast = v),
            Toggle("Bring the game to the front", () => C.Notification_Foreground, v => C.Notification_Foreground = v, "", "foreground", "stopped")));

    private static SettingsPage Missions() => new(Running, "Missions",
        new("Starting",
            Toggle("Start when you enter a cosmic zone", () => C.StartUponEnterMoon, v => C.StartUponEnterMoon = v,
                "Same as pressing start yourself, if you're on a crafter or gatherer. Only the first time that you enter, so it's useful if something else logs you in", "auto", "moon", "planet")),
        new("After a mission",
            Toggle("Remove missions once they're gold", () => C.RemoveAfterGold, v => C.RemoveAfterGold = v, "", "completion"),
            Toggle("Keep A rank and below", () => C.KeepARanks, v => C.KeepARanks = v, "", "gold").Under(() => C.RemoveAfterGold),
            Toggle("Close the reward popups", () => C.HideRewardWindow, v => C.HideRewardWindow = v, "", "hide", "window", "auto"),
            Toggle("Remove the Star Contributor glow", () => C.RemoveStellarStatus, v => C.RemoveStellarStatus = v,
                "The one you get for being a top contributor. It comes back when you re-enter the zone", "stellar status", "buff", "auto")),
        new("Records",
            Number("Times to keep for the averages", () => C.TimeHistoryLimit, v => C.TimeHistoryLimit = v, "Anything below 0 keeps all of them", "history", "logs", "limit")));

    private static SettingsPage AfterARun() => new(Running, "After a Run",
        new SettingsGroup("Commands",
            SettingEntry.Custom("Commands to run", DrawPostMissionCommands, "", "post mission", "script", "delay", "snd", "macro")));

    private static SettingsPage DevFavorites() => new(Other, "Dev Favorites",
        new SettingsGroup("Just for fun",
            Toggle("Crazy Taxi arrow", () => C.CrazyTaxiArrow, v => C.CrazyTaxiArrow = v, "Shows up while it's walking you somewhere", "navmesh"),
            Toggle("Increase gathering & crafting speed", () => C.PlaceboCheckbox, v => C.PlaceboCheckbox = v,
                "This does absolutely nothing. But I know there's going to be people who enable this and don't read, so it's a tehe. Thanks for using my plugin though, it means a lot <3", "placebo")));

    private static void DrawPostMissionCommands()
    {
        // Without this it goes past the edge of the page
        using (ImRaii.TextWrapPos(0f))
            IceGui.Text("Commands that you want to run once a run is done. This is kind of my way of letting you script a couple other things that aren't in the plugin itself. " +
                "If you want something more complex, just make an SND script at that point. And have this run that script after lol.");

        if (ImGui.Button("Add New Command"))
        {
            C.PostMissionCommands.Add(new MissionCommand
            {
                command = "",
                Delay = 0,
            });
            C.Save();
        }

        if (!ImGui.BeginTable("Mission Commands", 3, ImGuiTableFlags.SizingFixedFit | ImGuiTableFlags.Borders))
            return;

        ImGui.TableSetupColumn("Command");
        ImGui.TableSetupColumn("Delay");
        ImGui.TableSetupColumn("Remove");
        ImGui.TableHeadersRow();

        MissionCommand? toRemove = null;
        var entryCounter = 0;

        foreach (var entry in C.PostMissionCommands)
        {
            ImGui.TableNextRow();
            ImGui.TableSetColumnIndex(0);
            ImGui.SetNextItemWidth(200);

            ImGui.PushID($"{entryCounter}_MissionCommand");

            var command = entry.command;
            if (ImGui.InputText("##Command", ref command))
            {
                entry.command = command;
                C.SaveDebounced();
            }

            ImGui.TableNextColumn();
            ImGui.SetNextItemWidth(100);
            var delay = entry.Delay;
            if (ImGui.InputInt("###Delay", ref delay))
            {
                entry.Delay = delay;
                C.SaveDebounced();
            }

            ImGui.TableNextColumn();
            if (IceGui.IconButton(FontAwesomeIcon.Trash, $"remove{entryCounter}"))
                toRemove = entry;

            ImGui.PopID();
            entryCounter++;
        }

        if (toRemove != null)
        {
            C.PostMissionCommands.Remove(toRemove);
            C.Save();
        }

        ImGui.EndTable();
    }
}
