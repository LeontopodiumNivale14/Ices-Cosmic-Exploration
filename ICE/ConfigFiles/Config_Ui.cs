
using System.Collections.Generic;

namespace ICE.ConfigFiles;

public partial class Config
{
    public WindowSelection SelectedTab { get; set; } = WindowSelection.MissionSetup;
    public Dictionary<string, bool> Mission_Tabs { get; set; } = new();

    // ChillCore ui options (IIceUiConfig)
    public bool UseIceTheme { get; set; } = true;
    public bool Compact_Ui { get; set; } = false;
    public bool Compact_Icons { get; set; } = false;
    public bool Animations_Enabled { get; set; } = true;
    public bool Animations_Slide { get; set; } = true;

    // Tool XP on the Mission Setup page
    public bool ShowToolXp { get; set; } = true;
}
