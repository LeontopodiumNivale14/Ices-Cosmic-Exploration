
using System.Collections.Generic;

namespace ICE.ConfigFiles;

public partial class Config
{
    public WindowSelection SelectedTab { get; set; } = WindowSelection.Welcome; // Only for new users, everyone else opens on the last one they had
    public SpendingTab SpendingTab { get; set; } = SpendingTab.Cosmocredits;
    public string SettingsPage { get; set; } = ""; // Name of the last one that was open
    public Dictionary<string, bool> Mission_Tabs { get; set; } = new();

    // How wide the list is on All Missions + My Missions (before ui scaling). 0 = you haven't changed it
    public float MissionList_Width { get; set; } = 0;

    // ChillCore ui options (IIceUiConfig)
    public bool UseIceTheme { get; set; } = true;
    public bool Compact_Ui { get; set; } = false;
    public bool Compact_Icons { get; set; } = false;
    public bool Animations_Enabled { get; set; } = true;
    public bool Animations_Slide { get; set; } = true;

    // Was for the tool xp on the old Mission Setup page, nothing uses it right now
    public bool ShowToolXp { get; set; } = true;
}
