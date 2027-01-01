using System.Collections.Generic;

namespace ICE.ConfigFiles;

public partial class Config
{
    public bool ShowOverlay { get; set; } = false;
    public bool ShowStatusWindow { get; set; } = true; // Same as if it's open, closing it turns this off
    public bool ShowSeconds { get; set; } = false;
    public bool ShowCurrentScore { get; set; } = true;
    public bool ShowTotalScore { get; set; } = true;
    public bool ShowMasteryScore { get; set; } = true;
    public bool ShowExpBars { get; set; } = true;
    public bool ShowExpBars_HideWhenMaxed { get; set; } = false;
    public bool Overlay_AutoResize { get; set; } = true;
    public bool Overlay_FilterByJob { get; set; } = false;
    public bool Overlay_FilterByCurrentJob { get; set; } = false;
    public HashSet<uint> Overlay_FilterJobs { get; set; } = new();
    public bool Overlay_HighlightTokenWeather { get; set; } = true;
    public bool Overlay_UseCogsIcon { get; set; } = false;
    public bool Overlay_RelicXpExpanded { get; set; } = false;
    public bool Overlay_WeatherSelected { get; set; } = true;
}
